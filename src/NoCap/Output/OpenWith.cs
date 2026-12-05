using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NoCap
{
    /// <summary>An external program in the Send to > Open with list (stored in settings).</summary>
    [DataContract]
    public sealed class OpenWithProgram : IExtensibleDataObject
    {
        [DataMember(Order = 1)] public string Name { get; set; }
        [DataMember(Order = 2)] public string Path { get; set; }
        /// <summary>Command-line arguments; {file} is the capture's full path, {folder} its folder, {name} its file name.</summary>
        [DataMember(Order = 3)] public string Arguments { get; set; }
        public ExtensionDataObject ExtensionData { get; set; }
    }
}

namespace NoCap.Output
{
    internal static class OpenWith
    {
        public const string DefaultArguments = "\"{file}\"";

        /// <summary>Fills the template in one pass (so a path that happens to contain "{name}" isn't expanded again); with no {file} placeholder the quoted path is appended.</summary>
        public static string ExpandArguments(string template, string file)
        {
            file = file ?? "";
            string t = string.IsNullOrWhiteSpace(template) ? DefaultArguments : template;
            if (t.IndexOf("{file}", StringComparison.OrdinalIgnoreCase) < 0) t = t.TrimEnd() + " " + DefaultArguments;
            string folder = "", name = "";
            try { folder = System.IO.Path.GetDirectoryName(file) ?? ""; name = System.IO.Path.GetFileName(file); } catch (ArgumentException) { }
            return Placeholder.Replace(t, m =>
            {
                switch (m.Groups[1].Value.ToLowerInvariant())
                {
                    case "file": return file;
                    case "folder": return folder;
                    default: return name;
                }
            }).Trim();
        }

        private static readonly Regex Placeholder = new Regex(@"\{(file|folder|name)\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        public static void Run(OpenWithProgram program, string file)
        {
            if (program == null || string.IsNullOrWhiteSpace(program.Path)) throw new InvalidOperationException("No program is set for this entry.");
            string exe = Environment.ExpandEnvironmentVariables(program.Path.Trim().Trim('"'));
            var psi = new ProcessStartInfo(exe, ExpandArguments(program.Arguments, file)) { UseShellExecute = true };
            try { psi.WorkingDirectory = System.IO.Path.GetDirectoryName(file); } catch (ArgumentException) { }
            Log.Info("Open with " + program.Name + ": " + exe + " " + psi.Arguments);
            using (Process.Start(psi)) { }
        }

        /// <summary>Seeds the list with editors found on this PC the first time (an empty list the user made stays empty).</summary>
        public static void EnsureSeeded(AppSettings s)
        {
            if (s.OpenWithPrograms != null) return;
            s.OpenWithPrograms = new List<OpenWithProgram>();
            try { s.OpenWithPrograms.AddRange(Detect()); }
            catch (Exception ex) { Log.Warn("Looking for image editors failed: " + ex.Message); }
        }

        /// <summary>Adds detected editors that aren't in the list yet; returns how many were added.</summary>
        public static int AddDetected(AppSettings s)
        {
            s.OpenWithPrograms = s.OpenWithPrograms ?? new List<OpenWithProgram>();
            int added = 0;
            foreach (var p in Detect())
            {
                if (s.OpenWithPrograms.Any(x => string.Equals(Normalize(x.Path), Normalize(p.Path), StringComparison.OrdinalIgnoreCase))) continue;
                s.OpenWithPrograms.Add(p);
                added++;
            }
            return added;
        }

        private static string Normalize(string path)
        {
            try { return System.IO.Path.GetFullPath(Environment.ExpandEnvironmentVariables((path ?? "").Trim().Trim('"'))); }
            catch { return path ?? ""; }
        }

        /// <summary>Paint, Paint.NET, Photoshop and GIMP, found through the App Paths registry key and their usual folders.</summary>
        public static List<OpenWithProgram> Detect()
        {
            var found = new List<OpenWithProgram>();
            void Add(string name, string path)
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
                if (found.Any(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase) || f.Name == name)) return;
                found.Add(new OpenWithProgram { Name = name, Path = path, Arguments = DefaultArguments });
            }

            string sys = Environment.GetFolderPath(Environment.SpecialFolder.System);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf64 = Environment.GetEnvironmentVariable("ProgramW6432");

            Add("Paint", AppPath("mspaint.exe"));
            Add("Paint", Path.Combine(sys, "mspaint.exe"));
            Add("Paint", Path.Combine(local, "Microsoft", "WindowsApps", "mspaint.exe")); // Windows 11 Paint app alias
            Add("Paint.NET", AppPath("PaintDotNet.exe"));
            foreach (var root in new[] { pf64, pf }.Where(r => !string.IsNullOrEmpty(r)).Distinct())
                Add("Paint.NET", Path.Combine(root, "paint.net", "PaintDotNet.exe"));
            Add("Adobe Photoshop", AppPath("Photoshop.exe"));
            foreach (var key in AppPathKeys().Where(k => k.StartsWith("gimp", StringComparison.OrdinalIgnoreCase) && k.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)).OrderByDescending(k => k))
                Add("GIMP", AppPath(key));
            foreach (var root in new[] { pf64, pf }.Where(r => !string.IsNullOrEmpty(r)).Distinct())
            {
                foreach (var dir in SafeDirs(root, "GIMP*"))
                {
                    var exe = SafeFiles(Path.Combine(dir, "bin"), "gimp-*.exe").Where(f => !Path.GetFileName(f).StartsWith("gimp-console", StringComparison.OrdinalIgnoreCase)).OrderByDescending(f => f).FirstOrDefault();
                    Add("GIMP", exe);
                }
            }
            return found;
        }

        private const string AppPathsKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths";

        private static IEnumerable<RegistryKey> AppPathRoots()
        {
            var roots = new List<RegistryKey>();
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        var b = RegistryKey.OpenBaseKey(hive, view);
                        var k = b.OpenSubKey(AppPathsKey);
                        if (k != null) roots.Add(k);
                    }
                    catch (Exception ex) { Log.Warn("App Paths unreadable: " + ex.Message); }
                }
            return roots;
        }

        private static IEnumerable<string> AppPathKeys()
        {
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in AppPathRoots())
                using (root) { try { foreach (var n in root.GetSubKeyNames()) names.Add(n); } catch { } }
            return names;
        }

        /// <summary>The program registered under App Paths for an exe name, or null.</summary>
        public static string AppPath(string exeName)
        {
            foreach (var root in AppPathRoots())
            {
                using (root)
                {
                    try
                    {
                        using (var k = root.OpenSubKey(exeName))
                        {
                            var v = k?.GetValue(null) as string;
                            if (string.IsNullOrWhiteSpace(v)) continue;
                            v = Environment.ExpandEnvironmentVariables(v.Trim().Trim('"'));
                            if (File.Exists(v)) return v;
                        }
                    }
                    catch { }
                }
            }
            return null;
        }

        private static IEnumerable<string> SafeDirs(string root, string pattern)
        {
            try { return Directory.Exists(root) ? Directory.GetDirectories(root, pattern) : new string[0]; } catch { return new string[0]; }
        }

        private static IEnumerable<string> SafeFiles(string dir, string pattern)
        {
            try { return Directory.Exists(dir) ? Directory.GetFiles(dir, pattern) : new string[0]; } catch { return new string[0]; }
        }
    }
}
