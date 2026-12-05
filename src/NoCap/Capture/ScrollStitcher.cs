using System;
using System.Collections.Generic;

namespace NoCap.Capture
{
    internal sealed class StitchOptions
    {
        /// <summary>Columns ignored when comparing rows (a scrollbar whose thumb moves between frames).</summary>
        public int IgnoreLeft, IgnoreRight;
        /// <summary>Longest result in rows (pixels along the scroll direction), footer included.</summary>
        public int MaxLength = 20000;
        /// <summary>Share of overlapping rows that must match when no exact overlap exists (a blinking caret, an animation).</summary>
        public double MinMatch = 0.95;
        /// <summary>Fewest overlapping rows that count as an overlap.</summary>
        public int MinOverlap = 6;
        /// <summary>
        /// When no overlap is found, append the whole frame anyway (true, the old behaviour) or reject the frame and leave
        /// the result as it was (false: a live capture scrolls back and tries a smaller step, so nothing is repeated).
        /// </summary>
        public bool AppendWithoutOverlap = true;
    }

    internal sealed class StitchStep
    {
        public int Shift;        // new rows this frame added
        public bool IsEnd;       // the frame is identical to the previous one: nothing moved
        public bool NoOverlap;   // no overlap found; the whole frame body was appended
        public bool Truncated;   // the maximum length was reached
        public bool Rejected;    // no overlap and AppendWithoutOverlap is off: the frame wasn't used
    }

    internal sealed class StitchResult
    {
        public int Width, Height;
        public int[] Pixels;     // BGRA, Width * Height
        public int Header, Footer;
        public List<int> Shifts = new List<int>();
        public int Frames;
        public int NoOverlapCount;
        public int OverlayRows;  // rows of floating bars (a chat's message box) found over the scrolling part and kept once
        public bool ReachedEnd, Truncated;
    }

    /// <summary>
    /// Joins the frames of a scrolling capture into one tall image. Pure: works on BGRA int arrays, no screen or UI.
    /// Rows are compared by 64-bit hashes. The first two frames decide which rows stay fixed (a sticky header at the
    /// top, a footer or status bar at the bottom); those are kept once. Every later frame's body is matched against the
    /// previous body to find how far it moved, and only the new rows are appended. A frame identical to the previous
    /// one means scrolling reached the end.
    /// </summary>
    internal sealed class ScrollStitcher
    {
        private readonly int _w, _h;
        private readonly StitchOptions _o;
        private int[] _first, _prev;
        private ulong[] _firstHash, _prevHash;
        private bool[] _prevPlain;
        private readonly List<int[]> _chunks = new List<int[]>();   // each chunk is whole rows, width _w
        private int _length;    // rows appended so far (footer not included)
        private bool _layoutKnown;
        private int _hint;
        private readonly StitchResult _r = new StitchResult();

        public ScrollStitcher(int width, int height, StitchOptions options = null)
        {
            if (width <= 0 || height <= 0) throw new ArgumentException("Frames need a size.");
            _w = width; _h = height; _o = options ?? new StitchOptions();
            _r.Width = width;
        }

        public int Length => _layoutKnown ? _length + _r.Footer : (_first != null ? _h : 0);
        public int Frames => _r.Frames;
        public bool Finished => _r.ReachedEnd || _r.Truncated;
        /// <summary>Rows that scroll (frame height minus header and footer); known after two different frames.</summary>
        public int BodyHeight => _layoutKnown ? _h - _r.Header - _r.Footer : _h;

        public StitchStep Add(int[] frame)
        {
            if (frame == null || frame.Length != _w * _h) throw new ArgumentException("Every frame must be " + _w + " x " + _h + ".");
            var step = new StitchStep();
            if (Finished) { step.IsEnd = _r.ReachedEnd; step.Truncated = _r.Truncated; return step; }
            var hash = RowHashes(frame);
            var plain = PlainRows(frame);
            if (_first == null)
            {
                _first = frame; _firstHash = hash; _prev = frame; _prevHash = hash; _prevPlain = plain;
                _r.Frames = 1;
                if (_h > _o.MaxLength) { _r.Truncated = true; step.Truncated = true; }
                return step;
            }
            if (Unmoved(hash)) { _r.ReachedEnd = true; step.IsEnd = true; return step; }

            bool firstMove = !_layoutKnown;
            int header = firstMove ? 0 : _r.Header, body = firstMove ? _h : _h - _r.Header - _r.Footer;
            if (firstMove)
            {
                // rows identical in both frames at the top and bottom are a fixed header and footer
                ProposeLayout(hash, out header, out int footer);
                body = _h - header - footer;
            }
            var match = FindShift(_prevHash, _prevPlain, hash, plain, header, body);
            bool noOverlap = match.Shift <= 0;
            if (noOverlap)
            {
                _r.NoOverlapCount++; step.NoOverlap = true;
                if (!_o.AppendWithoutOverlap) { step.Rejected = true; return step; }
                match.Shift = body; match.Lead = match.Trail = 0;
            }
            _r.Frames++;
            if (firstMove) CommitLayout(header, _h - header - body);
            // a bar floating over the scrolling part (a chat's message box, a "new messages" chip) stays put while the
            // content moves under it: count it with the footer or header so it's kept once instead of with every step
            if (match.Trail > 0) GrowFooter(match.Trail);
            if (match.Lead > 0) { _r.Header += match.Lead; _r.OverlayRows += match.Lead; }
            header = _r.Header; body = _h - _r.Header - _r.Footer;
            int shift = Math.Min(match.Shift, body);
            int room = _o.MaxLength - _r.Footer - _length;
            int take = Math.Min(shift, Math.Max(0, room));
            if (take < shift) { _r.Truncated = true; step.Truncated = true; }
            if (take > 0) AppendRows(frame, header + body - shift, take);
            _length += take;
            _r.Shifts.Add(shift);
            step.Shift = shift;
            if (!noOverlap) _hint = shift;
            _prev = frame; _prevHash = hash; _prevPlain = plain;
            return step;
        }

        /// <summary>True when this frame would end the capture (nothing moved since the last frame added). Changes nothing.</summary>
        public bool IsUnmoved(int[] frame) => _prevHash != null && frame != null && frame.Length == _w * _h && Unmoved(RowHashes(frame));

        public StitchResult Finish()
        {
            if (_first == null) throw new InvalidOperationException("No frames were added.");
            if (!_layoutKnown)
            {
                // one frame (or only identical ones): the result is that frame
                int rows = Math.Min(_h, _o.MaxLength);
                _chunks.Clear();
                AppendRows(_first, 0, rows);
                _length = rows;
            }
            else if (_r.Footer > 0) AppendRows(_prev, _h - _r.Footer, _r.Footer);

            int total = 0;
            foreach (var c in _chunks) total += c.Length / _w;
            var px = new int[total * _w];
            int at = 0;
            foreach (var c in _chunks) { Array.Copy(c, 0, px, at, c.Length); at += c.Length; }
            _r.Pixels = px;
            _r.Height = total;
            return _r;
        }

        private void ProposeLayout(ulong[] second, out int top, out int bottom)
        {
            top = 0;
            while (top < _h && _firstHash[top] == second[top]) top++;
            bottom = 0;
            while (bottom < _h - top && _firstHash[_h - 1 - bottom] == second[_h - 1 - bottom]) bottom++;
            // keep enough body rows to find overlaps; give up the footer first, then the header
            int minBody = MinBody;
            if (_h - top - bottom < minBody) bottom = Math.Max(0, _h - top - minBody);
            if (_h - top - bottom < minBody) top = Math.Max(0, _h - bottom - minBody);
        }

        private int MinBody => Math.Max(_o.MinOverlap * 2, _h / 6);

        private void CommitLayout(int top, int bottom)
        {
            _r.Header = top; _r.Footer = bottom;
            _layoutKnown = true;
            // the first frame contributes its header and body; the footer is added once, from the last frame
            int keep = Math.Min(_h - bottom, Math.Max(0, _o.MaxLength - bottom));
            if (keep < _h - bottom) _r.Truncated = true;
            AppendRows(_first, 0, keep);
            _length = keep;
        }

        /// <summary>Moves rows from the bottom of the scrolling part into the footer, taking them back off the result.</summary>
        private void GrowFooter(int rows)
        {
            rows = Math.Min(rows, Math.Max(0, _h - _r.Header - _r.Footer - MinBody));
            if (rows <= 0) return;
            _r.Footer += rows;
            _r.OverlayRows += rows;
            TrimEnd(rows);
        }

        private void TrimEnd(int rows)
        {
            while (rows > 0 && _chunks.Count > 0)
            {
                var last = _chunks[_chunks.Count - 1];
                int n = last.Length / _w;
                if (n <= rows) { _chunks.RemoveAt(_chunks.Count - 1); rows -= n; _length -= n; continue; }
                var cut = new int[(n - rows) * _w];
                Array.Copy(last, cut, cut.Length);
                _chunks[_chunks.Count - 1] = cut;
                _length -= rows;
                rows = 0;
            }
        }

        internal struct Match
        {
            public int Shift;   // rows the content moved; 0 = no overlap found
            public int Lead;    // rows at the top of the scrolling part that didn't move (a floating bar)
            public int Trail;   // rows at the bottom of the scrolling part that didn't move
            public int Evidence;
        }

        /// <summary>
        /// How many rows the body moved between two frames. Plain rows (one colour, like the blank space between chat
        /// messages) prove nothing, so only rows with something on them count: an overlap needs enough of them, and at
        /// least <see cref="StitchOptions.MinMatch"/> of those must agree. A band at the bottom (or top) of the overlap that
        /// disagrees is a bar floating over the content, reported as Trail (or Lead) rather than ruining the match.
        /// Of the shifts that qualify, the one with the most agreeing rows wins; on a tie the one nearest the last shift.
        /// </summary>
        internal Match FindShift(ulong[] prev, bool[] prevPlain, ulong[] cur, bool[] curPlain, int header, int body)
        {
            var best = new Match();
            int bestScore = int.MinValue;
            int minEvidence = Math.Max(_o.MinOverlap, Math.Min(16, body / 8));
            var same = new bool[body];
            var plain = new bool[body];
            for (int d = 1; d <= body - _o.MinOverlap; d++)
            {
                int overlap = body - d;
                for (int i = 0; i < overlap; i++)
                {
                    same[i] = prev[header + d + i] == cur[header + i];
                    plain[i] = same[i] && prevPlain[header + d + i] && curPlain[header + i];
                }
                int trail = Band(same, plain, overlap, fromEnd: true);
                int lead = Band(same, plain, overlap - trail, fromEnd: false);
                if (lead + trail > body / 2) continue;
                int n = 0, m = 0;
                for (int i = lead; i < overlap - trail; i++)
                {
                    if (plain[i]) continue;
                    n++;
                    if (!same[i]) m++;
                }
                if (n < minEvidence || m > n * (1 - _o.MinMatch)) continue;
                int score = n - 10 * m - 2 * (lead + trail);
                if (score > bestScore || (score == bestScore && Closer(d, best.Shift)))
                {
                    bestScore = score;
                    best = new Match { Shift = d, Lead = lead, Trail = trail, Evidence = n };
                }
            }
            return best;
        }

        /// <summary>
        /// Rows at one end of the overlap that disagree: a floating bar, and any rows between it and that end (content
        /// still scrolling under a bar that doesn't reach the edge). The first mismatch must be within an eighth of the
        /// overlap from the end; the band runs on through short agreeing gaps (parts of the bar the same colour in both
        /// frames) and stops where 4 rows with something on them agree in a row. A band of under 3 mismatching rows
        /// (a blinking caret) isn't a band.
        /// </summary>
        private static int Band(bool[] same, bool[] plain, int count, bool fromEnd)
        {
            int slack = Math.Max(2, count / 8);
            int first = -1, last = -1, agreeing = 0, mismatched = 0;
            for (int k = 0; k < count; k++)
            {
                int i = fromEnd ? count - 1 - k : k;
                if (!same[i])
                {
                    if (first < 0) { if (k > slack) break; first = k; }
                    last = k; agreeing = 0; mismatched++;
                    continue;
                }
                if (plain[i] || first < 0) continue;
                if (++agreeing >= 4) break;
            }
            if (first < 0 || mismatched < 3) return 0;
            return last + 1;
        }

        private bool Closer(int d, int than) => than <= 0 || (_hint > 0 ? Math.Abs(d - _hint) < Math.Abs(than - _hint) : d < than);

        private void AppendRows(int[] frame, int fromRow, int rows)
        {
            if (rows <= 0) return;
            var chunk = new int[rows * _w];
            Array.Copy(frame, fromRow * _w, chunk, 0, chunk.Length);
            _chunks.Add(chunk);
        }

        /// <summary>Rows that are one colour across (ignoring the scrollbar edges): blank space carries no position.</summary>
        private bool[] PlainRows(int[] frame)
        {
            int left = _o.IgnoreLeft, right = _w - _o.IgnoreRight;
            if (left < 0 || right <= left) { left = 0; right = _w; }
            var plain = new bool[_h];
            for (int y = 0; y < _h; y++)
            {
                int row = y * _w, c = frame[row + left];
                bool one = true;
                for (int x = left + 1; x < right && one; x++) one = frame[row + x] == c;
                plain[y] = one;
            }
            return plain;
        }

        private ulong[] RowHashes(int[] frame)
        {
            int left = _o.IgnoreLeft, right = _w - _o.IgnoreRight;
            if (left < 0 || right <= left) { left = 0; right = _w; }
            var hashes = new ulong[_h];
            for (int y = 0; y < _h; y++)
            {
                ulong h = 14695981039346656037UL;
                int row = y * _w;
                for (int x = left; x < right; x++)
                {
                    h ^= (uint)frame[row + x];
                    h *= 1099511628211UL;
                }
                hashes[y] = h;
            }
            return hashes;
        }

        /// <summary>
        /// True when nothing scrolled: the frame equals the previous one, or nearly does (a blinking caret, a ticking
        /// clock) and no exact shift explains the difference.
        /// </summary>
        private bool Unmoved(ulong[] cur)
        {
            int same = 0;
            for (int i = 0; i < _h; i++) if (cur[i] == _prevHash[i]) same++;
            if (same == _h) return true;
            if (same < _h * _o.MinMatch) return false;
            int header = _layoutKnown ? _r.Header : 0, body = _layoutKnown ? _h - _r.Header - _r.Footer : _h;
            for (int d = 1; d <= body - _o.MinOverlap; d++)
            {
                bool all = true;
                for (int i = 0; i < body - d && all; i++) all = _prevHash[header + d + i] == cur[header + i];
                if (all) return false;
            }
            return true;
        }

        // ---------------- helpers ----------------

        /// <summary>Stitches a list of frames in one go (what the self-test feeds). Horizontal frames are transposed, stitched and turned back.</summary>
        public static StitchResult Stitch(IList<int[]> frames, int width, int height, StitchOptions options = null, bool horizontal = false)
        {
            if (frames == null || frames.Count == 0) throw new ArgumentException("No frames.");
            var s = horizontal ? new ScrollStitcher(height, width, options) : new ScrollStitcher(width, height, options);
            foreach (var f in frames)
            {
                var step = s.Add(horizontal ? Transpose(f, width, height) : f);
                if (step.IsEnd || step.Truncated) break;
            }
            var r = s.Finish();
            if (horizontal)
            {
                r.Pixels = Transpose(r.Pixels, r.Width, r.Height);
                int w = r.Height; r.Height = r.Width; r.Width = w;
            }
            return r;
        }

        /// <summary>Swaps rows and columns: a w x h image becomes h x w.</summary>
        public static int[] Transpose(int[] px, int width, int height)
        {
            var t = new int[px.Length];
            for (int y = 0; y < height; y++)
            {
                int row = y * width;
                for (int x = 0; x < width; x++) t[x * height + y] = px[row + x];
            }
            return t;
        }
    }
}
