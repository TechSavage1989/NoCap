using System;
using System.Linq;
using System.Windows;

namespace NoCap
{
    // v0.1.8: the editor takes the shape of each capture, also when the capture joins an open editor as a tab.
    internal static partial class SelfTest
    {
        private static void TestEditorFit(AppSettings settings)
        {
            var work = new Rect(0, 0, 2560, 1352);
            var chrome = new Size(285, 230);
            var min = new Size(560, 460);
            var b = Editor.EditorWindow.CaptureWindowBounds(new Size(890, 883), chrome, work, min, null, out double z);
            Check(z == 1 && Math.Abs(b.Width - (890 + 285)) < 0.5 && Math.Abs(b.Height - (883 + 230)) < 0.5,
                "an 890 x 883 capture opens at 100% with the picture area exactly its size (" + b.Width + " x " + b.Height + ")");
            b = Editor.EditorWindow.CaptureWindowBounds(new Size(4000, 1000), chrome, work, min, null, out z);
            double picW = b.Width - chrome.Width, picH = b.Height - chrome.Height;
            Check(z < 1 && Math.Abs(picW / picH - 4.0) < 0.05, "a capture too big for the screen keeps its shape when fitted (" + Math.Round(picW) + " x " + Math.Round(picH) + ")");
            b = Editor.EditorWindow.CaptureWindowBounds(new Size(600, 500), chrome, work, min, new Point(2500, 1300), out z);
            Check(b.Right <= work.Right && b.Bottom <= work.Bottom, "the window stays on the screen when centred near its edge");

            bool tabs = settings.EditorOpenInTabs;
            settings.EditorOpenInTabs = true;
            Editor.EditorWindow wide = null;
            try
            {
                wide = new Editor.EditorWindow(SampleImage(1500, 400), null, "Wide", settings, null) { ShowActivated = false };
                wide.Show();
                for (int i = 0; i < 5; i++) Pump();
                double wideW = wide.Width;
                var square = new Editor.EditorWindow(SampleImage(400, 380), null, "Square", settings, null) { ShowActivated = false };
                Check(Editor.EditorWindow.OpenAsTab(square), "a new capture joins the open editor as a tab");
                for (int i = 0; i < 5; i++) Pump();
                Check(wide.Width < wideW - 100 && wide.Width < 800, "the editor takes the new capture's shape (" + Math.Round(wideW) + " -> " + Math.Round(wide.Width) + " wide)");
                Check(wide.Zoom >= 0.95, "and shows it at or near 100% on this " + Math.Round(SystemParameters.WorkArea.Height) + " px high screen (" + Math.Round(wide.Zoom * 100) + "%)");
            }
            finally
            {
                settings.EditorOpenInTabs = tabs;
                wide?.DiscardAndClose();
            }
        }
    }
}
