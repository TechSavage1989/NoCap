using System;
using System.Collections.Generic;
using System.Linq;
using NoCap.Capture;

namespace NoCap
{
    /// <summary>
    /// Scrolling capture: the stitcher fed with synthetic windows (pure, no screen). Each window has a fixed header and
    /// footer, a fixed sidebar with a button at its bottom, and a page scrolling beside it whose cards repeat the same
    /// edge and blank rows, the layout that made James's capture of the Hotkeys page repeat the sidebar and rows.
    /// </summary>
    internal static partial class SelfTest
    {
        private const int SfW = 120, SfH = 100, SfHeader = 10, SfFooter = 10, SfSide = 30, SfBar = 4;
        private const int SfView = SfH - SfHeader - SfFooter;   // 80 rows of page visible
        private const int SfPage = 300;
        private const int SfWhite = unchecked((int)0xFFFFFFFF), SfEdge = unchecked((int)0xFFC8D0DC), SfPanel = unchecked((int)0xFF151D29),
            SfLine = unchecked((int)0xFF273348), SfFoot = unchecked((int)0xFF336699), SfButton = unchecked((int)0xFF1765C5);

        /// <summary>Different on every row and along it: "text" that can only be in one place.</summary>
        private static int SfUnique(int x, int y) => unchecked((int)(0xFF000000u | (((uint)(y + 7) * 2654435761u) ^ ((uint)(x + 3) * 40503u)) & 0x00FFFFFFu));

        /// <summary>
        /// A page of cards 25 rows apart: two edge rows, then blank rows with the card's side edges (identical in every
        /// card), and 8 rows of text. With <paramref name="sameText"/> every card's text is the same, so nothing in the
        /// page says where a view belongs.
        /// </summary>
        private static int SfPagePx(int x, int y, bool sameText)
        {
            int r = y % 25;
            if (r < 2) return SfEdge;
            if (x == 3 || x == 80) return SfEdge;
            if (r >= 5 && r < 13 && x >= 10 && x < 70) return SfUnique(x, sameText ? r : y);
            return SfWhite;
        }

        private static int SfSidePx(int x, int y)
        {
            if (x == SfSide - 1) return SfLine;                                         // the sidebar's edge line
            if (y >= 4 && y < 40 && (y % 12) < 8 && x >= 4 && x < 24) return SfUnique(x + 500, y % 12 + 1000 * (y / 12));   // nav labels
            if (y >= 60 && y < 70 && x >= 3 && x < 26) return (y == 60 || y == 69) ? SfLine : SfButton;   // "Open NoCap Editor"
            return SfPanel;
        }

        /// <summary>The whole window with the page scrolled down by <paramref name="offset"/> rows.</summary>
        private static int[] SfWindow(int offset, bool sameText = false, int sideHover = -1, bool caret = false)
        {
            var px = new int[SfW * SfH];
            int pageW = SfW - SfSide - SfBar;
            int thumbTop = (int)Math.Round(offset * (SfView - 20) / (double)(SfPage - SfView));
            for (int y = 0; y < SfH; y++)
                for (int x = 0; x < SfW; x++)
                {
                    int v;
                    if (y < SfHeader) v = SfUnique(x + 2000, y + 9000);
                    else if (y >= SfH - SfFooter) v = SfFoot;
                    else if (x < SfSide) v = (sideHover >= 0 && y - SfHeader >= sideHover && y - SfHeader < sideHover + 8 && x < SfSide - 1) ? SfLine : SfSidePx(x, y - SfHeader);
                    else if (x < SfSide + pageW)
                    {
                        int py = y - SfHeader + offset, pxl = x - SfSide;
                        // a text box's caret: two columns, rows 115-120 of the page, drawn only while it blinks on
                        v = caret && py >= 115 && py < 121 && (pxl == 40 || pxl == 41) ? unchecked((int)0xFF000000) : SfPagePx(pxl, py, sameText);
                    }
                    else v = (y - SfHeader >= thumbTop && y - SfHeader < thumbTop + 20) ? unchecked((int)0xFF808080) : unchecked((int)0xFFEEEEEE);
                    px[y * SfW + x] = v;
                }
            return px;
        }

        private static StitchOptions SfOptions(bool append = false) => new StitchOptions { IgnoreRight = SfBar, AppendWithoutOverlap = append };

        /// <summary>How many times rows [top, top + rows) of <paramref name="strip"/> (columns from..to) occur in the image's same columns.</summary>
        private static int SfCount(int[] image, int width, int height, int[] strip, int stripWidth, int top, int rows, int from, int to)
        {
            int found = 0;
            for (int y = 0; y + rows <= height; y++)
            {
                bool all = true;
                for (int k = 0; k < rows && all; k++)
                    for (int x = from; x < to && all; x++) all = image[(y + k) * width + x] == strip[(top + k) * stripWidth + x];
                if (all) found++;
            }
            return found;
        }

        private static void TestScrollFrames()
        {
            // ---- fixed header, footer and sidebar; the page beside the sidebar scrolls ----
            var offsets = new[] { 0, 30, 60, 90, 120, 150, 180, 210, 220, 220 };
            var frames = offsets.Select(o => SfWindow(o)).ToList();
            var s = new ScrollStitcher(SfW, SfH, SfOptions());
            StitchStep last = null;
            foreach (var f in frames) { last = s.Add(f); if (last.IsEnd) break; }
            var r = s.Finish();
            Check(r.BandLeft == SfSide && r.BandRight == SfW, "scroll frames: only the page beside the sidebar is treated as moving (columns " + r.BandLeft + " to " + r.BandRight + ")");
            Check(r.Header == SfHeader && r.Footer == SfFooter, "scroll frames: fixed header and footer found (" + r.Header + ", " + r.Footer + ")");
            Check(last.IsEnd && r.ReachedEnd && r.Frames == offsets.Length - 1 && r.NoOverlapCount == 0, "scroll frames: every step lined up and the unmoved last frame ended it (" + r.Frames + " frames, " + r.NoOverlapCount + " unmatched)");
            int expectH = SfHeader + SfPage + SfFooter;
            Check(r.Height == expectH, "scroll frames: result is exactly header + page + footer, nothing padded (" + r.Height + " rows, expected " + expectH + ")");
            bool pageOk = r.Height == expectH;
            for (int y = 0; pageOk && y < SfPage; y++)
                for (int x = SfSide; x < SfW - SfBar; x++)
                    if (r.Pixels[(SfHeader + y) * SfW + x] != SfPagePx(x - SfSide, y, false)) { pageOk = false; break; }
            Check(pageOk, "scroll frames: every page row is in place, once");
            Check(SfCount(r.Pixels, r.Width, r.Height, frames[0], SfW, 0, SfHeader, 0, SfW) == 1, "scroll frames: the header appears once, at the top");
            bool footerOk = r.Height == expectH && Enumerable.Range(r.Height - SfFooter, SfFooter).All(y => Enumerable.Range(0, SfW).All(x => r.Pixels[y * SfW + x] == SfFoot));
            Check(footerOk, "scroll frames: the footer appears once, at the bottom");
            int buttons = SfCount(r.Pixels, r.Width, r.Height, frames[0], SfW, SfHeader + 60, 10, 0, SfSide);
            int labels = SfCount(r.Pixels, r.Width, r.Height, frames[0], SfW, SfHeader + 4, 8, 0, SfSide);
            Check(buttons == 1 && labels == 1, "scroll frames: the sidebar's button and labels appear once (" + buttons + ", " + labels + ")");
            bool sideOk = SfCount(r.Pixels, r.Width, r.Height, frames[0], SfW, SfHeader, SfView, 0, SfSide) == 1;
            for (int y = SfHeader + SfView; sideOk && y < r.Height - SfFooter; y++)
                for (int x = 0; x < SfSide; x++)
                    if (r.Pixels[y * SfW + x] != (x == SfSide - 1 ? SfLine : SfPanel)) { sideOk = false; break; }
            Check(sideOk, "scroll frames: the sidebar keeps its own height; below it only its background and edge line carry on");

            // ---- each card's text rows occur once: nothing repeated to fill space ----
            var hashes = new Dictionary<string, int>();
            for (int y = SfHeader; y < r.Height - SfFooter; y++)
            {
                if (!Enumerable.Range(SfSide + 10, 60).Any(x => r.Pixels[y * SfW + x] != SfWhite && r.Pixels[y * SfW + x] != SfEdge)) continue;
                string key = string.Join(",", Enumerable.Range(SfSide, SfW - SfSide - SfBar).Select(x => r.Pixels[y * SfW + x]));
                hashes.TryGetValue(key, out int n); hashes[key] = n + 1;
            }
            Check(hashes.Count > 50 && hashes.Values.All(n => n == 1), "scroll frames: every text row of the page occurs once (" + hashes.Count + " rows)");

            // ---- a box floating over the bottom of the page (a chat's message box) joins the footer; the sidebar still shows once ----
            var boxed = offsets.Select(o =>
            {
                var f = SfWindow(o);
                for (int y = SfH - SfFooter - 12; y < SfH - SfFooter - 2; y++)
                    for (int x = SfSide + 10; x < SfSide + 60; x++) f[y * SfW + x] = (y == SfH - SfFooter - 12) ? SfLine : unchecked((int)0xFFF0F0F0);
                return f;
            }).ToList();
            var rb = ScrollStitcher.Stitch(boxed, SfW, SfH, SfOptions());
            int bButtons = SfCount(rb.Pixels, rb.Width, rb.Height, boxed[0], SfW, SfHeader + 60, 10, 0, SfSide);
            int bLabels = SfCount(rb.Pixels, rb.Width, rb.Height, boxed[0], SfW, SfHeader + 4, 8, 0, SfSide);
            int boxes = SfCount(rb.Pixels, rb.Width, rb.Height, boxed[0], SfW, SfH - SfFooter - 12, 10, SfSide + 10, SfSide + 60);
            Check(rb.NoOverlapCount == 0 && rb.Footer > SfFooter && bButtons == 1 && bLabels == 1 && boxes == 1,
                "scroll frames: a floating box joins the footer and neither it nor the sidebar's button repeats (footer " + rb.Footer + ", buttons " + bButtons + ", boxes " + boxes + ")");

            // ---- the same pages, scrolling right (frames turned on their side) ----
            var sideways = frames.Select(f => ScrollStitcher.Transpose(f, SfW, SfH)).ToList();
            var rh = ScrollStitcher.Stitch(sideways, SfH, SfW, SfOptions(), horizontal: true);
            Check(rh.Width == r.Height && rh.Height == SfW && ScrollStitcher.Transpose(rh.Pixels, rh.Width, rh.Height).SequenceEqual(r.Pixels),
                "scroll frames: scrolling right with a fixed top bar gives the same result turned (" + rh.Width + " x " + rh.Height + ")");

            // ---- a caret blinking in the page while it scrolls: a small spot that differs doesn't stop a well-pinned match ----
            var blink = new ScrollStitcher(SfW, SfH, SfOptions());
            var blinkSteps = new List<StitchStep>();
            for (int k = 0; k < offsets.Length; k++) { var st = blink.Add(SfWindow(offsets[k], caret: k % 2 == 0)); blinkSteps.Add(st); if (st.IsEnd) break; }
            var rbk = blink.Finish();
            int caretSeen = 0;
            for (int y = 0; y < rbk.Height; y++) if (rbk.Pixels[y * SfW + SfSide + 40] == unchecked((int)0xFF000000)) caretSeen++;
            Check(rbk.Height == expectH && rbk.NoOverlapCount == 0 && blinkSteps.All(b => !b.Rejected) && (caretSeen == 0 || caretSeen == 6),
                "scroll frames: a blinking caret doesn't stop the capture or repeat anything (" + rbk.Height + " rows, " + rbk.NoOverlapCount + " unmatched, caret rows " + caretSeen + ")");

            // ---- a hover outline left on one frame near the bottom of the view: not a floating bar, not a reason to stop ----
            var hovered = new ScrollStitcher(SfW, SfH, SfOptions());
            var hoverSteps = new List<StitchStep>();
            for (int k = 0; k < offsets.Length; k++)
            {
                var f = SfWindow(offsets[k]);
                if (k == 3)
                    for (int py = 165; py < 169; py++)
                        for (int x = SfSide + 10; x < SfSide + 70; x++) f[(py - offsets[k] + SfHeader) * SfW + x] = SfButton;
                var st = hovered.Add(f); hoverSteps.Add(st); if (st.IsEnd) break;
            }
            var rhv = hovered.Finish();
            Check(rhv.Height == expectH && rhv.Footer == SfFooter && rhv.Header == SfHeader && hoverSteps.All(b => !b.Rejected),
                "scroll frames: a hover outline on one frame isn't taken for a floating bar and doesn't stop the capture (" + rhv.Height + " rows, header " + rhv.Header + ", footer " + rhv.Footer + ")");

            // ---- text a shade lighter in one frame (part way through a fade): still lined up, nothing repeated ----
            var faded = new ScrollStitcher(SfW, SfH, SfOptions());
            var fadeSteps = new List<StitchStep>();
            for (int k = 0; k < offsets.Length; k++)
            {
                var f = SfWindow(offsets[k]);
                if (k == 4)
                    for (int py = 130; py < 150; py++)
                        for (int x = SfSide; x < SfW - SfBar; x++)
                        {
                            int i = (py - offsets[k] + SfHeader) * SfW + x, v = f[i];
                            if (v != SfWhite) f[i] = unchecked((int)(((uint)v & 0xFF000000u) | (((uint)v & 0x00F0F0F0u) + 0x00060606u)));
                        }
                var st = faded.Add(f); fadeSteps.Add(st); if (st.IsEnd) break;
            }
            var rfd = faded.Finish();
            Check(rfd.Height == expectH && fadeSteps.All(b => !b.Rejected) && rfd.NoOverlapCount == 0,
                "scroll frames: rows a shade off in one frame (a fade part way) still line up (" + rfd.Height + " rows, " + fadeSteps.Count(b => b.Rejected) + " rejected" + string.Concat(fadeSteps.Where(b => b.Rejected).Select(b => "; " + b.Detail)) + ")");

            // ---- a frame with no movement ----
            var still = new ScrollStitcher(SfW, SfH, SfOptions());
            still.Add(frames[0]);
            var same = still.Add(SfWindow(0));
            var rs = still.Finish();
            Check(same.IsEnd && rs.Frames == 1 && rs.Height == SfH && rs.Pixels.SequenceEqual(frames[0]), "scroll frames: an unmoved frame ends the capture and is not appended");

            // ---- the page stopped moving but the sidebar changed (a hover): still the end, nothing appended ----
            var hover = new ScrollStitcher(SfW, SfH, SfOptions());
            hover.Add(frames[0]); hover.Add(frames[1]);
            int before = hover.Length;
            var hs = hover.Add(SfWindow(30, sideHover: 20));
            Check(hs.IsEnd && hover.Length == before && hover.Frames == 2, "scroll frames: a change only in the sidebar counts as no movement (" + hover.Length + " rows)");

            // ---- repeated-looking rows: every card identical, so no view can be placed; rejected, never guessed ----
            var rep = new ScrollStitcher(SfW, SfH, SfOptions());
            rep.Add(SfWindow(0, sameText: true));
            var rstep = rep.Add(SfWindow(30, sameText: true));
            Check(rstep.Rejected && rstep.NoOverlap && rep.Frames == 1 && rep.Length == SfH, "scroll frames: a page of identical cards can't be placed and is rejected, not matched at a wrong offset");
            var repStep2 = rep.Add(SfWindow(10, sameText: true));
            Check(repStep2.Rejected && rep.Frames == 1, "scroll frames: a smaller step of identical cards is still rejected (so the capture stops)");

            // ---- a step too far to line up is rejected; a smaller step from the last good view then fits ----
            var jump = new ScrollStitcher(SfW, SfH, SfOptions());
            jump.Add(SfWindow(0)); jump.Add(SfWindow(30));
            var far = jump.Add(SfWindow(30 + SfView + 5));
            var back = jump.Add(SfWindow(70));
            Check(far.Rejected && !back.Rejected && back.Shift == 40 && jump.Length == SfHeader + 70 + SfView + SfFooter,
                "scroll frames: a frame beyond the overlap is rejected and a smaller step joins cleanly (" + jump.Length + " rows)");

            // ---- the live preview's picture: shrunk to fit, newest rows at the bottom ----
            var tail = s.SampleTail(40, 30, out int tw, out int th);
            Check(tw == 40 && th == 30 && tail.Length == tw * th, "scroll frames: preview picture fits the box (" + tw + " x " + th + ")");
            Check(Enumerable.Range(0, tw).All(x => tail[(th - 1) * tw + x] == SfFoot), "scroll frames: the preview shows the newest part (the footer) at its bottom");
            var small = new ScrollStitcher(SfW, SfH, SfOptions());
            small.Add(frames[0]);
            var one = small.SampleTail(240, 400, out int ow, out int oh);
            Check(ow == SfW && oh == SfH && one.SequenceEqual(frames[0]), "scroll frames: a preview never enlarges; one frame shows as it is");

            TestScrollHoverUnderPointer();
        }

        private const int HvW = 400, HvH = 500, HvItem = 24;

        /// <summary>
        /// A list whose items are 24 rows tall, each with its own text; the item under the pointer (a screen row) gets a
        /// blue hover background, as in File Explorer, Outlook or a web page. -1 = no pointer over the list.
        /// </summary>
        private static int[] HvFrame(int offset, int pointer)
        {
            var px = new int[HvW * HvH];
            for (int y = 0; y < HvH; y++)
            {
                int py = y + offset, item = py / HvItem, r = py % HvItem;
                bool hover = pointer >= 0 && (pointer + offset) / HvItem == item;
                for (int x = 0; x < HvW; x++)
                {
                    int v = hover ? unchecked((int)0xFFCCE8FF) : SfWhite;
                    if (r == HvItem - 1) v = SfEdge;
                    else if (r >= 8 && r < 16 && x >= 20 && x < 120 + item * 37 % 200 && (x + r) % 3 != 0) v = SfUnique(x / 2, py);
                    px[y * HvW + x] = v;
                }
            }
            return px;
        }

        /// <summary>v0.1.17: scrolling yourself, the item under the still pointer is highlighted in both views; one wheel notch used to be "jumped too far".</summary>
        private static void TestScrollHoverUnderPointer()
        {
            StitchOptions O() => new StitchOptions { IgnoreRight = 24, AppendWithoutOverlap = false };
            foreach (int d in new[] { 50, 100, 150 })
            {
                var old = new ScrollStitcher(HvW, HvH, O());
                old.Add(HvFrame(0, 250));
                var without = old.Add(HvFrame(d, 250));
                var s = new ScrollStitcher(HvW, HvH, O());
                s.Add(HvFrame(0, 250), 250);
                var step = s.Add(HvFrame(d, 250), 250);
                Check(without.Rejected && !step.Rejected && step.Shift == d,
                    "scroll hover: a " + d + "-row scroll under a hover highlight lines up once the pointer's rows are left out (shift " + step.Shift + "; without the pointer: " + (without.Rejected ? "rejected" : "shift " + without.Shift) + ")");
                var r = s.Finish();
                bool rowsOk = r.Height == HvH + d;
                var plain = HvFrame(0, -1);
                for (int y = 0; rowsOk && y < 200; y++)          // well above the pointer: the page as it is
                    for (int x = 0; x < HvW - 24; x++)
                        if (r.Pixels[y * HvW + x] != plain[y * HvW + x]) { rowsOk = false; break; }
                var further = HvFrame(d, -1);
                for (int y = 300; rowsOk && y < HvH; y++)        // below it: the scrolled view's rows, in place
                    for (int x = 0; x < HvW - 24; x++)
                        if (r.Pixels[(y + d) * HvW + x] != further[y * HvW + x]) { rowsOk = false; break; }
                Check(rowsOk, "scroll hover: after a " + d + "-row scroll the joined picture is the page in order (" + r.Height + " rows)");
            }
            var h = new ScrollStitcher(HvW, HvH, O());
            h.Add(HvFrame(0, 100), 100);
            Check(h.ChangedOnlyNearPointer(HvFrame(0, 250), 250) && !h.ChangedOnlyNearPointer(HvFrame(48, 250), 250),
                "scroll hover: moving the pointer to another item is a hover, not a scroll; a scroll is a scroll");
            var moved = h.Add(HvFrame(48, 250), 250);
            Check(!moved.Rejected && moved.Shift == 48, "scroll hover: a scroll after the pointer moved still lines up (shift " + moved.Shift + ")");
            var far = new ScrollStitcher(HvW, HvH, O());
            far.Add(HvFrame(0, 250), 250);
            Check(far.Add(HvFrame(1000, 250), 250).Rejected, "scroll hover: a real jump with no overlap is still refused, pointer or not");
        }
    }
}
