using System;
using System.Drawing;
using System.Media;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using NoCap.Capture;
using NoCap.Editor;
using NoCap.Ui;

namespace NoCap
{
    internal sealed class CaptureResult
    {
        public BitmapSource Image;
        public Rectangle Region;
        public string Title;
        public string SavedPath;
        public bool Copied;
    }

    /// <summary>Takes a capture, then auto-saves, copies and opens the editor as the settings say.</summary>
    internal sealed class CapturePipeline
    {
        private readonly NoCapApp _app;
        private bool _busy;
        public bool IsBusy => _busy;

        public CapturePipeline(NoCapApp app) { _app = app; }

        /// <summary>Called after a capture is auto-saved (file path, what it came from). The library indexes it.</summary>
        public static Action<string, CaptureInfo> Captured { get; set; }

        public async void Run(CaptureAction action, int delaySeconds = 0)
        {
            if (_busy) return;          // a second hotkey press while the picker is open does nothing
            _busy = true;
            try
            {
                if (delaySeconds > 0) await Task.Delay(delaySeconds * 1000);
                else await Task.Delay(120); // let a menu or the tray balloon disappear first
                var result = Capture(action);
                if (result == null) return;
                Deliver(result);
            }
            catch (Exception ex)
            {
                Log.Error("Capture failed", ex);
                NcDialog.Error(null, "Capture failed", "NoCap couldn't take that screenshot. The details below are also in the log.", ex);
            }
            finally { _busy = false; }
        }

        private CaptureResult Capture(CaptureAction action)
        {
            var s = _app.Settings;
            Bitmap bmp = null; Rectangle region = Rectangle.Empty; string title = "";
            switch (action)
            {
                case CaptureAction.Region:
                {
                    using (var frozen = ScreenCapture.CaptureVirtualScreen(out var vb, s.IncludeCursor))
                    using (var picker = new RegionSelector(frozen, vb, s.ShowMagnifier))
                    {
                        if (picker.ShowDialog() != System.Windows.Forms.DialogResult.OK || picker.SelectedImage == null) return null;
                        bmp = (Bitmap)picker.SelectedImage.Clone();
                        region = picker.SelectedRegion;
                        title = picker.SelectedTitle;
                    }
                    s.LastRegion = new[] { region.X, region.Y, region.Width, region.Height };
                    break;
                }
                case CaptureAction.LastRegion:
                {
                    var lr = s.LastRegion;
                    if (lr == null || lr.Length != 4 || lr[2] < 2 || lr[3] < 2) return Capture(CaptureAction.Region);
                    region = Rectangle.Intersect(new Rectangle(lr[0], lr[1], lr[2], lr[3]), ScreenCapture.VirtualScreen);
                    if (region.Width < 2 || region.Height < 2) return Capture(CaptureAction.Region);
                    bmp = ScreenCapture.CaptureRect(region, s.IncludeCursor);
                    break;
                }
                case CaptureAction.FullScreen:
                    region = s.FullScreenScope == "AllMonitors" ? ScreenCapture.VirtualScreen : ScreenCapture.MonitorUnderCursor();
                    bmp = ScreenCapture.CaptureRect(region, s.IncludeCursor);
                    title = "Full screen";
                    break;
                case CaptureAction.ActiveWindow:
                    region = ScreenCapture.ForegroundWindowBounds(out title);
                    if (region.Width < 2 || region.Height < 2) region = ScreenCapture.MonitorUnderCursor();
                    bmp = ScreenCapture.CaptureRect(region, s.IncludeCursor);
                    break;
            }
            if (bmp == null) return null;
            using (bmp)
            {
                if (s.PlayCaptureSound) try { SystemSounds.Asterisk.Play(); } catch { }
                return new CaptureResult { Image = ImageFiles.ToBitmapSource(bmp), Region = region, Title = title };
            }
        }

        private void Deliver(CaptureResult r)
        {
            var s = _app.Settings;
            if (s.AutoSave)
            {
                try
                {
                    r.SavedPath = ImageFiles.NextCapturePath(s, DateTime.Now);
                    ImageFiles.Write(r.Image, r.SavedPath, s.JpegQuality);
                    Log.Info("Saved capture " + r.Image.PixelWidth + "x" + r.Image.PixelHeight + " to " + r.SavedPath);
                }
                catch (Exception ex)
                {
                    Log.Error("Auto-save failed", ex);
                    r.SavedPath = null;
                    _app.Tray?.Balloon("Couldn't save the capture", "Check the capture folder in Settings. The image is still in the editor and clipboard.", true);
                }
            }
            if (r.SavedPath != null)
            {
                try { Captured?.Invoke(r.SavedPath, new CaptureInfo { Bounds = r.Region, WindowTitle = r.Title ?? "" }); }
                catch (Exception ex) { Log.Warn("Capture hook failed: " + ex.Message); }
            }
            if (s.CopyToClipboard) r.Copied = ClipboardHelper.TrySetImage(r.Image);
            _app.SaveSettingsSoon();

            if (s.OpenEditor) _app.OpenEditor(r);
            else if (r.SavedPath != null) _app.Tray?.Balloon("Capture saved", r.SavedPath + (r.Copied ? "\nAlso copied to the clipboard." : ""), false);
        }
    }
}
