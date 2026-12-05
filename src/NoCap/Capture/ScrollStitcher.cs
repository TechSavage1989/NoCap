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
    }

    internal sealed class StitchStep
    {
        public int Shift;        // new rows this frame added
        public bool IsEnd;       // the frame is identical to the previous one: nothing moved
        public bool NoOverlap;   // no overlap found; the whole frame body was appended
        public bool Truncated;   // the maximum length was reached
    }

    internal sealed class StitchResult
    {
        public int Width, Height;
        public int[] Pixels;     // BGRA, Width * Height
        public int Header, Footer;
        public List<int> Shifts = new List<int>();
        public int Frames;
        public int NoOverlapCount;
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
            if (_first == null)
            {
                _first = frame; _firstHash = hash; _prev = frame; _prevHash = hash;
                _r.Frames = 1;
                if (_h > _o.MaxLength) { _r.Truncated = true; step.Truncated = true; }
                return step;
            }
            if (Unmoved(hash)) { _r.ReachedEnd = true; step.IsEnd = true; return step; }
            _r.Frames++;

            if (!_layoutKnown) DecideLayout(hash);

            int header = _r.Header, body = _h - _r.Header - _r.Footer;
            int shift = FindShift(_prevHash, hash, header, body, out bool noOverlap);
            if (noOverlap) { _r.NoOverlapCount++; step.NoOverlap = true; }
            int room = _o.MaxLength - _r.Footer - _length;
            int take = Math.Min(shift, Math.Max(0, room));
            if (take < shift) { _r.Truncated = true; step.Truncated = true; }
            if (take > 0) AppendRows(frame, header + body - shift, take);
            _length += take;
            _r.Shifts.Add(shift);
            step.Shift = shift;
            if (!noOverlap) _hint = shift;
            _prev = frame; _prevHash = hash;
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

        private void DecideLayout(ulong[] second)
        {
            int top = 0;
            while (top < _h && _firstHash[top] == second[top]) top++;
            int bottom = 0;
            while (bottom < _h - top && _firstHash[_h - 1 - bottom] == second[_h - 1 - bottom]) bottom++;
            // keep enough body rows to find overlaps; give up the footer first, then the header
            int minBody = Math.Max(_o.MinOverlap * 2, _h / 6);
            if (_h - top - bottom < minBody) bottom = Math.Max(0, _h - top - minBody);
            if (_h - top - bottom < minBody) top = Math.Max(0, _h - bottom - minBody);
            _r.Header = top; _r.Footer = bottom;
            _layoutKnown = true;
            // the first frame contributes its header and body; the footer is added once, from the last frame
            int keep = Math.Min(_h - bottom, Math.Max(0, _o.MaxLength - bottom));
            if (keep < _h - bottom) _r.Truncated = true;
            AppendRows(_first, 0, keep);
            _length = keep;
        }

        /// <summary>How many rows the body moved between two frames. Prefers exact overlaps, the one closest to the last shift.</summary>
        private int FindShift(ulong[] prev, ulong[] cur, int header, int body, out bool noOverlap)
        {
            noOverlap = false;
            int bestExact = -1, bestApprox = -1;
            double bestRatio = 0;
            for (int d = 1; d <= body - _o.MinOverlap; d++)
            {
                int overlap = body - d, mismatches = 0;
                int allowed = (int)Math.Floor(overlap * (1 - _o.MinMatch));
                for (int i = 0; i < overlap; i++)
                {
                    if (prev[header + d + i] != cur[header + i] && ++mismatches > allowed) break;
                }
                if (mismatches > allowed) continue;
                if (mismatches == 0)
                {
                    if (bestExact < 0 || Closer(d, bestExact)) bestExact = d;
                    if (_hint <= 0) break; // no hint: the smallest exact shift (largest overlap) wins
                }
                else
                {
                    double ratio = 1 - (double)mismatches / overlap;
                    if (ratio > bestRatio || (ratio == bestRatio && Closer(d, bestApprox))) { bestRatio = ratio; bestApprox = d; }
                }
            }
            if (bestExact > 0) return bestExact;
            if (bestApprox > 0) return bestApprox;
            noOverlap = true;
            return body;
        }

        private bool Closer(int d, int than) => _hint > 0 ? Math.Abs(d - _hint) < Math.Abs(than - _hint) : d < than;

        private void AppendRows(int[] frame, int fromRow, int rows)
        {
            if (rows <= 0) return;
            var chunk = new int[rows * _w];
            Array.Copy(frame, fromRow * _w, chunk, 0, chunk.Length);
            _chunks.Add(chunk);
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
