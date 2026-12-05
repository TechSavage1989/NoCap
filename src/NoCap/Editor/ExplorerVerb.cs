using System;
using Microsoft.Win32;

namespace NoCap.Editor
{
    /// <summary>
    /// The "Edit with NoCap" entry on pictures' right-click menu in File Explorer, for this user only (HKCU). The
    /// installer adds it itself; a portable copy can add or remove it from Settings. It points at this NoCap.exe.
    /// </summary>
    internal static class ExplorerVerb
    {
        public const string KeyPath = @"Software\Classes\SystemFileAssociations\image\shell\NoCap.Edit";
        public const string Label = "Edit with NoCap";

        public static string Command(string exe) => "\"" + exe + "\" --editor \"%1\"";

        /// <summary>True when the entry exists (whichever NoCap.exe it opens).</summary>
        public static bool IsAdded(string keyPath = KeyPath)
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(keyPath + @"\command")) return k?.GetValue("") is string; }
            catch (Exception) { return false; }
        }

        /// <summary>The NoCap.exe the entry opens, or null.</summary>
        public static string Target(string keyPath = KeyPath)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(keyPath + @"\command"))
                {
                    var cmd = k?.GetValue("") as string;
                    if (string.IsNullOrEmpty(cmd) || cmd[0] != '"') return null;
                    int end = cmd.IndexOf('"', 1);
                    return end > 1 ? cmd.Substring(1, end - 1) : null;
                }
            }
            catch (Exception) { return null; }
        }

        public static bool Add(string exe, string keyPath = KeyPath)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(keyPath))
                {
                    k.SetValue("", Label);
                    k.SetValue("Icon", "\"" + exe + "\",0");
                }
                using (var c = Registry.CurrentUser.CreateSubKey(keyPath + @"\command")) c.SetValue("", Command(exe));
                return true;
            }
            catch (Exception ex) { Log.Warn("Couldn't add Edit with NoCap: " + ex.Message); return false; }
        }

        public static bool Remove(string keyPath = KeyPath)
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(keyPath, false); return true; }
            catch (Exception ex) { Log.Warn("Couldn't remove Edit with NoCap: " + ex.Message); return false; }
        }
    }
}
