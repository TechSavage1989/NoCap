using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NoCap.Editor;
using NoCap.Ui;

namespace NoCap.Library
{
    /// <summary>
    /// What the library grid and the editor's recent strip do with a capture file: the picture as it looks now (an
    /// open editor tab's unsaved edits included), one DataObject for copy and for drag (a real file plus the picture),
    /// the shared right-click menu, Send to, Add to guide, rename and delete.
    /// </summary>
    internal static class CaptureFiles
    {
        // ---------------- the picture as it looks now ----------------

        /// <summary>True for a picture NoCap edits (an image file or a .nocap project), not a video or GIF.</summary>
        public static bool IsPicture(string path)
        {
            var k = LibraryItem.KindOf(path);
            return k == LibraryKind.Image || k == LibraryKind.Project;
        }

        /// <summary>True when the file is open in an editor tab with changes that aren't saved yet.</summary>
        public static bool IsEdited(string path) => EditorWindow.FindOpenDocument(path)?.Dirty == true;

        /// <summary>
        /// The picture as the user sees it: an open tab with unsaved changes renders those, a project renders its
        /// markup, otherwise the file itself. <paramref name="edited"/> is true when it differs from the file on disk
        /// (always for a project, which isn't a picture other apps can read).
        /// </summary>
        public static BitmapSource CurrentImage(string path, out bool edited)
        {
            var doc = EditorWindow.FindOpenDocument(path);
            if (doc != null && doc.Dirty) { edited = true; return EditorWindow.RenderDocument(doc); }
            if (ProjectFile.IsProject(path))
            {
                edited = true;
                var data = ProjectFile.Load(path);
                return EditorWindow.RenderDocument(new EditorDocument { Image = data.Image, Items = data.Items });
            }
            edited = false;
            return LibraryService.LoadForEditor(path);
        }

        // ---------------- copy and drag ----------------

        /// <summary>Copy, never move: dragging out leaves the capture where it is.</summary>
        public static DragDropEffects DragEffects => DragDropEffects.Copy;

        /// <summary>Where an edited or unsaved picture is written so it can be dropped as a file.</summary>
        public static string DragFolder => Path.Combine(Path.GetTempPath(), "NoCap", "drag");

        /// <summary>
        /// One DataObject for copy and for drag: FileDrop with real files (the saved capture, or the edited version
        /// written as a PNG named after it under %TEMP%\NoCap\drag), and for a single picture also Bitmap,
        /// DeviceIndependentBitmap and "PNG". Chats, mail, Word, Paint and browsers take the picture; Explorer and the
        /// desktop take the file.
        /// </summary>
        public static DataObject BuildData(IList<string> paths)
        {
            var data = new DataObject();
            var files = new List<string>();
            BitmapSource single = null;
            var existing = (paths ?? new string[0]).Where(p => !string.IsNullOrEmpty(p) && File.Exists(p)).ToList();
            CleanDragFolder();
            foreach (var p in existing)
            {
                if (!IsPicture(p)) { files.Add(p); continue; }
                try
                {
                    var image = CurrentImage(p, out bool edited);
                    files.Add(edited ? ExportForDrag(image, Path.GetFileNameWithoutExtension(p)) : p);
                    if (existing.Count == 1) single = image;
                }
                catch (Exception ex)
                {
                    Log.Warn("Drag/copy picture for " + p + ": " + ex.Message);
                    if (!ProjectFile.IsProject(p)) files.Add(p);
                }
            }
            if (files.Count > 0) data.SetData(DataFormats.FileDrop, files.ToArray());
            if (single != null) AddPicture(data, single);
            return data;
        }

        /// <summary>Adds a picture as "PNG" (keeps transparency), Bitmap and DeviceIndependentBitmap (flattened on white).</summary>
        public static void AddPicture(DataObject data, BitmapSource image)
        {
            var png = new MemoryStream();
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(image));
            enc.Save(png);
            png.Position = 0;
            data.SetData("PNG", png, false);
            var flat = Flatten(image);
            data.SetData(DataFormats.Bitmap, flat, true);
            data.SetData(DataFormats.Dib, Dib(flat), false);
        }

        /// <summary>The edited version as a PNG named after the capture (a number is added when that name is taken by another drag).</summary>
        public static string ExportForDrag(BitmapSource image, string name)
        {
            Directory.CreateDirectory(DragFolder);
            string stem = SafeName(name);
            string path = Path.Combine(DragFolder, stem + ".png");
            for (int i = 2; File.Exists(path) && !TryDelete(path); i++) path = Path.Combine(DragFolder, stem + " (" + i + ").png");
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(image));
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read)) enc.Save(fs);
            return path;
        }

        private static string SafeName(string name)
        {
            name = string.IsNullOrWhiteSpace(name) ? "Capture" : name.Trim();
            foreach (var c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Length > 120 ? name.Substring(0, 120) : name;
        }

        private static bool TryDelete(string path)
        {
            try { File.Delete(path); return true; } catch (Exception) { return false; }
        }

        /// <summary>Drag copies older than a day are removed (a drop target may still be reading a recent one).</summary>
        private static void CleanDragFolder()
        {
            try
            {
                if (!Directory.Exists(DragFolder)) return;
                foreach (var f in Directory.GetFiles(DragFolder))
                    if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalHours > 24) TryDelete(f);
            }
            catch (Exception ex) { Log.Warn("Drag folder clean-up: " + ex.Message); }
        }

        private static BitmapSource Flatten(BitmapSource image)
        {
            int w = image.PixelWidth, h = image.PixelHeight;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, w, h));
                dc.DrawImage(image, new Rect(0, 0, w, h));
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var conv = new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);
            conv.Freeze();
            return conv;
        }

        /// <summary>A packed DIB (BITMAPINFOHEADER and bottom-up 32-bit rows), the format Paint and Office read.</summary>
        private static MemoryStream Dib(BitmapSource image)
        {
            int w = image.PixelWidth, h = image.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0).CopyPixels(px, stride, 0);
            var ms = new MemoryStream(40 + px.Length);
            var bw = new BinaryWriter(ms);
            bw.Write(40); bw.Write(w); bw.Write(h); bw.Write((short)1); bw.Write((short)32);
            bw.Write(0); bw.Write(px.Length); bw.Write(2835); bw.Write(2835); bw.Write(0); bw.Write(0);
            for (int y = h - 1; y >= 0; y--) bw.Write(px, y * stride, stride);
            bw.Flush();
            ms.Position = 0;
            return ms;
        }

        /// <summary>Puts the same DataObject a drag uses on the clipboard. False when it stayed busy.</summary>
        public static bool Copy(IList<string> paths)
        {
            var data = BuildData(paths);
            for (int i = 0; i < 8; i++)
            {
                try { Clipboard.SetDataObject(data, true); return true; }
                catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(60 + i * 40); }
            }
            return false;
        }

        /// <summary>Drags the files out (copy, never move). Call once the mouse has moved past the system drag distance.</summary>
        public static void StartDrag(DependencyObject source, IList<string> paths)
        {
            DataObject data;
            try { data = BuildData(paths); }
            catch (Exception ex) { Log.Warn("Drag out failed: " + ex.Message); return; }
            if (!data.GetFormats().Any()) return;
            try { DragDrop.DoDragDrop(source, data, DragEffects); }
            catch (Exception ex) { Log.Warn("Drag out failed: " + ex.Message); }
        }

        // ---------------- send to and guides ----------------

        /// <summary>What Send to destinations get for a file: its picture as it looks now.</summary>
        public static EditorContext ContextFor(string path, Window owner)
        {
            var image = CurrentImage(path, out bool edited);
            return new EditorContext { Image = image, SavedPath = edited ? null : path, Title = Path.GetFileNameWithoutExtension(path), Owner = owner };
        }

        /// <summary>The Send to destinations available now (the editor's list, so both menus always match).</summary>
        public static List<SendToAction> SendToActions() => EditorExtensions.SendTo.Where(a =>
        {
            try { return a.Run != null && (a.IsAvailable == null || a.IsAvailable()); }
            catch (Exception ex) { Log.Warn("Send to '" + a.Label + "' check failed: " + ex.Message); return false; }
        }).ToList();

        /// <summary>The guide builder's "Add as a guide step" (null when guides aren't set up).</summary>
        public static SendToAction GuideAction => EditorExtensions.SendTo.FirstOrDefault(a => a.Label == NoCapApp.GuideSendToLabel && a.Run != null);

        public static void SendTo(SendToAction a, string path, Window owner)
        {
            try { a.Run(ContextFor(path, owner)); }
            catch (Exception ex) { Log.Error("Send to " + a.Label + " failed", ex); NcDialog.Error(owner, "Couldn't send to " + a.Label, path, ex); }
        }

        /// <summary>Adds each picture as the next step of the open (or a new) guide.</summary>
        public static void AddToGuide(IEnumerable<string> paths, Window owner)
        {
            var a = GuideAction;
            if (a == null) return;
            foreach (var p in paths.Where(IsPicture).Where(File.Exists)) SendTo(a, p, owner);
        }

        // ---------------- rename and delete ----------------

        /// <summary>Asks before moving captures to the Recycle Bin (the library's own wording).</summary>
        public static bool ConfirmDelete(Window owner, IList<string> paths)
        {
            if (paths == null || paths.Count == 0) return false;
            var names = paths.Select(Path.GetFileName).ToList();
            string what = names.Count == 1 ? names[0] : names.Count + " captures";
            string list = names.Count == 1 ? null : string.Join("\n", names.Take(12)) + (names.Count > 12 ? "\n… and " + (names.Count - 12) + " more" : "");
            return NcDialog.Ask(owner, "Move " + what + " to the Recycle Bin?", "You can restore " + (names.Count == 1 ? "it" : "them") + " from the Recycle Bin. Tags and favourites for " + (names.Count == 1 ? "it" : "them") + " are removed from the library.", list, "Move to Recycle Bin", "Cancel", true, DialogKind.Confirm) == true;
        }

        /// <summary>Moves the files to the Recycle Bin and forgets them in the library. False (with the reason) when some are still there.</summary>
        public static bool Delete(Window owner, IList<string> paths, LibraryIndex index, out string error)
        {
            var handle = owner != null ? new WindowInteropHelper(owner).Handle : IntPtr.Zero;
            bool ok = LibraryNative.DeleteToRecycleBin(paths, handle, true, out error);
            (index ?? LibraryService.Index).Remove(paths.Where(p => !File.Exists(p)));
            return ok;
        }

        /// <summary>Renames a capture (same rules as the library's name box) and moves open editor tabs with it. Null when it worked, otherwise why not.</summary>
        public static string Rename(string path, string newName, string root, LibraryIndex index, out string newPath)
        {
            newPath = path;
            index = index ?? LibraryService.Index;
            var item = index.Find(path) ?? index.Record(path, null, root);
            if (item == null) return "That file isn't there any more.";
            string err = index.Rename(item, newName);
            if (err != null) return err;
            newPath = item.Path;
            EditorWindow.FileMoved(path, newPath);
            return null;
        }

        // ---------------- the shared right-click menu ----------------

        /// <summary>What the menu acts on, and how this place opens, copies, renames and deletes.</summary>
        internal sealed class MenuTarget
        {
            public IList<string> Paths;
            public Window Owner;
            public Action Open;
            public string OpenLabel = "Open in editor";
            public Action Copy;
            public Action ShowInFolder;
            public Action Rename;      // null: greyed (several selected)
            public Action Delete;
        }

        /// <summary>Open in editor, Copy, Send to, Show in folder, Rename, Add to guide, Delete.</summary>
        public static ContextMenu BuildMenu(MenuTarget t)
        {
            var m = NcMenu.Create("Capture menu");
            var paths = t.Paths ?? new string[0];
            bool any = paths.Count > 0, one = paths.Count == 1;
            bool pictures = any && paths.All(IsPicture);
            NcMenu.Item(m, "open", t.OpenLabel, t.Open, "Enter", null, any && t.Open != null);
            NcMenu.Item(m, "copy", "_Copy", t.Copy, "Ctrl+C", Icons.Copy, any && t.Copy != null);
            var send = NcMenu.Sub(m, "sendto", "Send _to", EditorIcons.Send);
            var actions = one && pictures ? SendToActions() : new List<SendToAction>();
            send.IsEnabled = actions.Count > 0;
            string group = null;
            foreach (var a in actions)
            {
                if (group != null && (a.Group ?? "") != group) NcMenu.Separator(send);
                group = a.Group ?? "";
                var action = a;
                var mi = NcMenu.Item(send, "send:" + a.Label, a.Label, () => SendTo(action, paths[0], t.Owner), null, GlyphData(a.Glyph));
                try
                {
                    var img = a.Image?.Invoke();
                    if (img != null) mi.Icon = new Image { Source = img, Width = 16, Height = 16 };
                }
                catch (Exception ex) { Log.Warn("Send to icon for '" + a.Label + "' failed: " + ex.Message); }
            }
            NcMenu.Item(m, "folder", "Show in _folder", t.ShowInFolder, null, Icons.Folder, one && t.ShowInFolder != null);
            NcMenu.Separator(m);
            NcMenu.Item(m, "rename", "_Rename…", t.Rename, "F2", null, one && t.Rename != null);
            var guide = NcMenu.Item(m, "guide", "Add to _guide", () => AddToGuide(paths, t.Owner), null, Icons.Step, pictures);
            if (GuideAction == null) guide.Visibility = Visibility.Collapsed;
            NcMenu.Separator(m);
            NcMenu.Item(m, "delete", "_Delete", t.Delete, "Del", EditorIcons.Delete, any && t.Delete != null);
            return m;
        }

        internal static string GlyphData(string glyph)
        {
            if (string.IsNullOrEmpty(glyph)) return null;
            var f = typeof(Icons).GetField(glyph) ?? typeof(EditorIcons).GetField(glyph);
            return f?.GetValue(null) as string;
        }
    }
}
