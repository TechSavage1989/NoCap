using System;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NoCap.Ui
{
    internal static class AppIcons
    {
        private static ImageSource _icon;
        public static ImageSource WindowIcon
        {
            get
            {
                if (_icon != null) return _icon;
                try
                {
                    var bmp = new BitmapImage();
                    bmp.BeginInit();
                    bmp.UriSource = new Uri("pack://application:,,,/NoCap;component/Assets/NoCap.ico");
                    bmp.CacheOption = BitmapCacheOption.OnLoad;
                    bmp.EndInit();
                    bmp.Freeze();
                    _icon = bmp;
                }
                catch (Exception ex) { Log.Warn("Window icon unavailable: " + ex.Message); }
                return _icon;
            }
        }
    }

    /// <summary>Clipboard writes retry because another app may briefly hold the clipboard open.</summary>
    internal static class ClipboardHelper
    {
        public static bool TrySetText(string text) => Retry(() => Clipboard.SetDataObject(text ?? "", true));
        public static bool TrySetImage(BitmapSource image) => Retry(() => Clipboard.SetImage(image));

        private static bool Retry(Action action)
        {
            for (int i = 0; i < 8; i++)
            {
                try { action(); return true; }
                catch (Exception ex) when (ex is System.Runtime.InteropServices.COMException || ex is System.Runtime.InteropServices.ExternalException)
                {
                    Thread.Sleep(60 + i * 40);
                }
            }
            Log.Warn("Clipboard stayed busy after retries");
            return false;
        }
    }

    internal static class WindowPlacementHelper
    {
        /// <summary>Restores a saved size and position, clamped so the window is always on a visible monitor.</summary>
        public static bool Restore(Window w, AppSettings settings, string name)
        {
            var p = settings.GetWindow(name);
            if (p == null || p.Width < 200 || p.Height < 150) return false;
            var work = SystemParameters.VirtualScreenWidth > 0
                ? new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight)
                : SystemParameters.WorkArea;
            var bounds = new Rect(p.Left, p.Top, p.Width, p.Height);
            bool visible = false;
            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                var wa = screen.WorkingArea;
                var r = new Rect(wa.X, wa.Y, wa.Width, wa.Height);
                r.Intersect(new Rect(bounds.Left * Dpi.Scale, bounds.Top * Dpi.Scale, 200, 60));
                if (!r.IsEmpty && r.Width > 60) { visible = true; break; }
            }
            w.Width = Math.Min(p.Width, work.Width);
            w.Height = Math.Min(p.Height, work.Height);
            if (visible)
            {
                w.WindowStartupLocation = WindowStartupLocation.Manual;
                w.Left = p.Left; w.Top = p.Top;
            }
            if (p.Maximized) w.WindowState = WindowState.Maximized;
            return true;
        }

        public static void Save(Window w, AppSettings settings, string name)
        {
            var r = w.WindowState == WindowState.Normal ? new Rect(w.Left, w.Top, w.ActualWidth, w.ActualHeight) : w.RestoreBounds;
            if (r.IsEmpty || double.IsNaN(r.Left)) return;
            settings.SetWindow(new WindowPlacement { Name = name, Left = r.Left, Top = r.Top, Width = r.Width, Height = r.Height, Maximized = w.WindowState == WindowState.Maximized });
        }
    }

    internal static class Dpi
    {
        /// <summary>Primary-monitor scale (device pixels per DIP). Used where no visual is available yet.</summary>
        public static double Scale
        {
            get
            {
                using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96.0;
            }
        }

        public static double For(Visual v)
        {
            try { return VisualTreeHelper.GetDpi(v).DpiScaleX; } catch { return Scale; }
        }
    }
}
