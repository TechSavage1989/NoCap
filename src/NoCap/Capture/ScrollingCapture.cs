using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Media.Imaging;

namespace NoCap.Capture
{
    /// <summary>
    /// Scrolls a window or element step by step, captures each step and stitches the frames (see <see cref="ScrollStitcher"/>).
    /// Scrolls with UI Automation's ScrollPattern when the element offers it, otherwise with mouse-wheel input at the
    /// area. Stops when nothing moves any more, at the length limit, after too many frames, or on Esc.
    /// </summary>
    internal sealed class ScrollingCapture
    {
        public const int MaxFrames = 400;

        public sealed class Outcome
        {
            public BitmapSource Image;
            public StitchResult Stitch;
            public string StopReason = "";
        }

        public static async Task<Outcome> RunAsync(Rectangle area, IntPtr window, AppSettings s)
        {
            bool horizontal = s.ScrollHorizontal;
            int delay = Math.Max(80, Math.Min(2000, s.ScrollStepDelayMs <= 0 ? 250 : s.ScrollStepDelayMs));
            int maxLength = Math.Max(2000, Math.Min(100000, s.ScrollMaxLength <= 0 ? 20000 : s.ScrollMaxLength));
            var center = new Point(area.X + area.Width / 2, area.Y + area.Height / 2);
            Native.GetCursorPos(out var startCursor);

            // find something that scrolls, off the UI thread (a provider may be slow)
            ScrollPattern pattern = null;
            if (window != IntPtr.Zero)
            {
                var probe = Task.Run(() =>
                {
                    var chain = ElementProbe.Chain(window, center, 1500);
                    return ElementProbe.FindScrollable(chain, horizontal, out _);
                });
                if (await Task.WhenAny(probe, Task.Delay(2500)) == probe && !probe.IsFaulted) pattern = probe.Result;
            }
            if (window != IntPtr.Zero) Native.SetForegroundWindow(window);

            var toast = new CaptureToast(new Size(300, 44));
            bool toastVisible = toast.PlaceOutside(area);
            if (toastVisible) toast.Show();
            var options = new StitchOptions { MaxLength = maxLength };
            int across = horizontal ? area.Height : area.Width;
            // a scrollbar's thumb moves between frames; leave the edges out of the row comparison
            int edge = Math.Min(across / 8, (int)Math.Round(24 * NoCap.Ui.Dpi.Scale));
            options.IgnoreLeft = edge; options.IgnoreRight = edge;
            var stitcher = horizontal ? new ScrollStitcher(area.Height, area.Width, options) : new ScrollStitcher(area.Width, area.Height, options);
            var outcome = new Outcome();
            int notches = 3;
            try
            {
                if (pattern != null)
                {
                    // start at the beginning when the element can tell us where that is
                    await Task.Run(() => TryScrollToStart(pattern, horizontal));
                    await Task.Delay(delay);
                }
                Park(area, startCursor);
                bool patternUnproven = pattern != null;   // until a pattern scroll is seen to move the area
                int[] last = null;
                for (int frame = 0; ; frame++)
                {
                    toast.SetText(null, "Scrolling capture: " + (frame + 1) + " · Esc stops");
                    var px = Grab(area, horizontal);
                    StitchStep step = null;
                    if (patternUnproven && last != null && stitcher.IsUnmoved(px))
                    {
                        // the element's own scrolling didn't move what was picked: use the mouse wheel instead
                        Log.Info("Scrolling capture: scroll pattern didn't move the area, using the mouse wheel");
                        pattern = null; patternUnproven = false;
                    }
                    else
                    {
                        if (last != null) patternUnproven = false;
                        step = stitcher.Add(px);
                        last = px;
                        if (step.IsEnd) { outcome.StopReason = "reached the end"; break; }
                        if (step.Truncated) { outcome.StopReason = "reached the " + maxLength + " pixel limit"; break; }
                    }
                    if (frame + 1 >= MaxFrames) { outcome.StopReason = "took " + MaxFrames + " steps"; break; }
                    if (CaptureNative.EscapePressed()) { outcome.StopReason = "stopped with Esc"; break; }

                    // aim for each step to move about half the visible body, so consecutive frames overlap well
                    if (step != null && step.NoOverlap) notches = Math.Max(1, notches / 2);
                    else if (step != null && step.Shift > 0)
                    {
                        int body = stitcher.BodyHeight;
                        if (step.Shift < body * 0.3) notches = Math.Min(20, notches + 1);
                        else if (step.Shift > body * 0.75 && notches > 1) notches--;
                    }

                    bool scrolled = pattern != null && await Task.Run(() => TryScrollPattern(pattern, horizontal, notches));
                    if (!scrolled)
                    {
                        pattern = null; // fall back to the wheel for the rest
                        patternUnproven = false;
                        Native.GetCursorPos(out var before);
                        CaptureNative.SetCursorPos(center.X, center.Y);
                        await Task.Delay(30);
                        CaptureNative.Wheel(horizontal ? notches : -notches, horizontal);
                        await Task.Delay(40);
                        Park(area, before);
                    }
                    if (await WaitOrEscape(delay)) { outcome.StopReason = "stopped with Esc"; break; }
                }
            }
            finally
            {
                toast.Hide(); toast.Close(); toast.Dispose();
                CaptureNative.SetCursorPos(startCursor.X, startCursor.Y);
            }
            var r = stitcher.Finish();
            if (horizontal)
            {
                r.Pixels = ScrollStitcher.Transpose(r.Pixels, r.Width, r.Height);
                int w = r.Height; r.Height = r.Width; r.Width = w;
            }
            outcome.Stitch = r;
            outcome.Image = CaptureGeometry.ToBgraSource(r.Pixels, r.Width, r.Height);
            Log.Info("Scrolling capture: " + r.Frames + " frames, " + r.Width + "x" + r.Height + ", header " + r.Header + ", footer " + r.Footer + ", " + outcome.StopReason);
            return outcome;
        }

        private static int[] Grab(Rectangle area, bool horizontal)
        {
            using (var bmp = ScreenCapture.CaptureRect(area, false))
            {
                var px = CaptureGeometry.ReadPixels(bmp);
                return horizontal ? ScrollStitcher.Transpose(px, area.Width, area.Height) : px;
            }
        }

        /// <summary>Moves the pointer off the area so hover effects don't change the frames. Keeps it where it was when that's already outside.</summary>
        private static void Park(Rectangle area, Native.POINT preferred)
        {
            var p = new Point(preferred.X, preferred.Y);
            if (!area.Contains(p)) { CaptureNative.SetCursorPos(p.X, p.Y); return; }
            var desk = ScreenCapture.VirtualScreen;
            var spots = new[] { new Point(area.Right + 4, area.Top + 4), new Point(area.Left - 4, area.Top + 4), new Point(area.Left + 4, area.Bottom + 4), new Point(area.Left + 4, area.Top - 4) };
            foreach (var s in spots)
                if (desk.Contains(s)) { CaptureNative.SetCursorPos(s.X, s.Y); return; }
        }

        private static async Task<bool> WaitOrEscape(int ms)
        {
            for (int waited = 0; waited < ms; waited += 50)
            {
                await Task.Delay(Math.Min(50, ms - waited));
                if (CaptureNative.EscapePressed()) return true;
            }
            return false;
        }

        private static void TryScrollToStart(ScrollPattern p, bool horizontal)
        {
            try
            {
                if (horizontal) p.SetScrollPercent(0, ScrollPattern.NoScroll);
                else p.SetScrollPercent(ScrollPattern.NoScroll, 0);
            }
            catch (Exception ex) { Log.Warn("Scrolling capture couldn't go to the start: " + ex.Message); }
        }

        private static bool TryScrollPattern(ScrollPattern p, bool horizontal, int steps)
        {
            try
            {
                for (int i = 0; i < steps; i++)
                {
                    if (horizontal) p.ScrollHorizontal(ScrollAmount.SmallIncrement);
                    else p.ScrollVertical(ScrollAmount.SmallIncrement);
                }
                return true;
            }
            catch (ElementNotAvailableException ex) { Log.Warn("Scroll pattern element went away, using the mouse wheel: " + ex.Message); return false; }
            catch (InvalidOperationException) { return true; }   // already at the end: the next frame will match and stop
            catch (Exception ex)
            {
                Log.Warn("Scroll pattern failed, using the mouse wheel: " + ex.Message);
                return false;
            }
        }
    }
}
