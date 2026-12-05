using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using NoCap.Capture;
using NoCap.Editor;
using DPoint = System.Drawing.Point;
using DRect = System.Drawing.Rectangle;

namespace NoCap
{
    /// <summary>Copy after every change, the resizable sidebar and recent strip, and picking NoCap's own editor in the picker.</summary>
    internal static partial class SelfTest
    {
        private static void EditorAutoCopy(EditorWindow editor, AppSettings settings)
        {
            bool was = settings.EditorAutoCopy;
            try
            {
                settings.EditorAutoCopy = true;
                int before = editor.AutoCopyCount;
                editor.AddAnnotation(new Annotation { Kind = Tool.Rectangle, A = new Point(20, 20), B = new Point(120, 90), Colour = Colors.Red, Stroke = 3 });
                editor.AddAnnotation(new Annotation { Kind = Tool.Ellipse, A = new Point(140, 20), B = new Point(220, 90), Colour = Colors.Blue, Stroke = 3 });
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 3000 && editor.AutoCopyCount == before) { Pump(); Thread.Sleep(20); }
                for (int i = 0; i < 20; i++) { Pump(); Thread.Sleep(20); }
                Check(editor.AutoCopyCount == before + 1, "two quick changes copy the picture once by themselves (" + (editor.AutoCopyCount - before) + ")");
                var final = editor.RenderFinal();
                System.Windows.Media.Imaging.BitmapSource clip = null;
                try { clip = Clipboard.ContainsImage() ? Clipboard.GetImage() : null; } catch (Exception ex) { Skip("clipboard couldn't be read here: " + ex.Message); }
                if (clip != null) Check(clip.PixelWidth == final.PixelWidth && clip.PixelHeight == final.PixelHeight, "the clipboard holds the edited picture (" + clip.PixelWidth + " x " + clip.PixelHeight + ")");

                settings.EditorAutoCopy = false;
                int off = editor.AutoCopyCount;
                editor.Undo();
                for (int i = 0; i < 30; i++) { Pump(); Thread.Sleep(20); }
                Check(editor.AutoCopyCount == off, "with the option off, changes aren't copied");
                editor.Undo();
            }
            finally { settings.EditorAutoCopy = was; }
        }

        private static void EditorResize(EditorWindow editor, AppSettings settings)
        {
            double panel = settings.EditorPanelWidth, recent = settings.EditorRecentHeight;
            bool showRecent = settings.EditorShowRecent;
            try
            {
                editor.SetPanelWidth(320); Pump(); editor.UpdateLayout();
                Check(Math.Abs(editor.PanelActualWidth - 320) < 2 && settings.EditorPanelWidth == 320, "the tool settings sidebar can be made wider (" + editor.PanelActualWidth + " px), and the width is kept");
                editor.SetPanelWidth(5000); Pump();
                Check(settings.EditorPanelWidth <= EditorWindow.MaxPanelWidth, "the sidebar stops at " + EditorWindow.MaxPanelWidth + " px");
                editor.SetPanelWidth(10); Pump();
                Check(settings.EditorPanelWidth == EditorWindow.MinPanelWidth, "the sidebar can't be squeezed below " + EditorWindow.MinPanelWidth + " px");

                settings.EditorShowRecent = true;
                editor.SetRecentHeight(150); Pump(); editor.UpdateLayout();
                Check(Math.Abs(editor.RecentActualHeight - 150) < 2 && settings.EditorRecentHeight == 150, "the recent captures strip can be made taller (" + editor.RecentActualHeight + " px), and the height is kept");
                Check(Math.Abs(editor.RecentThumbHeight - 132) < 1, "its thumbnails grow with it (" + editor.RecentThumbHeight + " px)");
                editor.SetRecentHeight(1); Pump();
                Check(settings.EditorRecentHeight == EditorWindow.MinRecentHeight, "the strip can't be squeezed below " + EditorWindow.MinRecentHeight + " px");
            }
            finally
            {
                editor.SetPanelWidth(panel > 0 ? panel : 236);
                settings.EditorShowRecent = showRecent;
                editor.SetRecentHeight(recent > 0 ? recent : 70);
                Pump();
            }
        }

        /// <summary>Hovering NoCap's own editor in the picker finds its buttons, and a click takes the editor window.</summary>
        private static void TestOverlayOnOwnEditor(AppSettings settings)
        {
            OwnWindowParts.Install();
            var vs = ScreenCapture.VirtualScreen;
            var editor = new EditorWindow(SampleImage(400, 260), null, "Own window", settings, null)
            {
                WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = true, Topmost = true,
            };
            var tool = new Window { Width = 160, Height = 80, WindowStyle = WindowStyle.ToolWindow, ShowInTaskbar = false, Title = "Toast", Left = vs.X + 20, Top = vs.Y + 20, ShowActivated = false };
            try
            {
                editor.Show();
                double dpi = Math.Max(1, Ui.Dpi.Scale);
                editor.Left = vs.X / dpi + 40; editor.Top = vs.Y / dpi + 40; editor.Width = 900; editor.Height = 620;
                tool.Show();
                for (int i = 0; i < 10; i++) { Pump(); Thread.Sleep(30); }
                IntPtr hwnd = new WindowInteropHelper(editor).Handle;
                Check(ScreenCapture.IsCapturableOwnWindow(hwnd, editor.Title) && !ScreenCapture.IsCapturableOwnWindow(new WindowInteropHelper(tool).Handle, tool.Title),
                    "the editor counts as a window to capture; a tool window (like a toast) doesn't");

                var copy = Descendants(editor).OfType<Button>().FirstOrDefault(b => (b.ToolTip as string ?? "").StartsWith("Copy the finished image", StringComparison.Ordinal));
                if (copy == null) { Fail("the editor's Copy button wasn't found"); return; }
                var c = copy.PointToScreen(new Point(copy.ActualWidth / 2, copy.ActualHeight / 2));
                var at = new DPoint((int)c.X, (int)c.Y);

                using (var frozen = ScreenCapture.CaptureVirtualScreen(out var vb))
                using (var picker = new RegionSelector(frozen, vb, true))
                {
                    picker.Show();
                    Pump();
                    DPoint C(DPoint p) => new DPoint(p.X - vb.X, p.Y - vb.Y);
                    picker.TestMove(C(at));
                    var h = picker.Highlighted;
                    string chain = string.Join(" > ", picker.Chain.Select(t => t.IsScreen ? "Screen" : t.IsTopLevel ? "Window" : t.Label));
                    Check(h != null && h.IsOwn && !h.IsTopLevel && h.Bounds.Contains(at) && h.Bounds.Width < 300 && h.Bounds.Height < 80,
                        "hovering the editor's Copy button highlights the button: " + (h?.Label ?? "nothing") + " " + h?.Bounds + " (" + chain + ")");
                    Check(picker.Chain.Any(t => t.IsTopLevel && t.Handle == hwnd) && picker.Chain.Count >= 4, "the editor window and its parts are levels under the pointer: " + chain);
                    for (int i = 0; i < 10 && picker.Highlighted != null && !picker.Highlighted.IsTopLevel; i++) picker.TestWheel(+1);
                    Check(picker.Highlighted != null && picker.Highlighted.IsTopLevel && picker.Highlighted.Handle == hwnd, "wheel up reaches the whole editor window");
                    picker.TestClick(C(at));
                    Check(picker.SelectedWindow == hwnd && !picker.SelectedRegion.IsEmpty, "a click captures the editor (" + picker.SelectedRegion + ")");
                }
            }
            catch (Exception ex) { Fail("own editor in the picker: " + ex); }
            finally { tool.Close(); editor.DiscardAndClose(); Pump(); }
        }
    }
}
