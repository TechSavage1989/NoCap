using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NoCap.Editor
{
    /// <summary>A premultiplied BGRA pixel buffer (the format WPF composes in), so blur and resampling handle transparency correctly.</summary>
    internal sealed class Pixels
    {
        public readonly int Width, Height;
        public readonly byte[] Data;

        public Pixels(int width, int height)
        {
            Width = Math.Max(1, width); Height = Math.Max(1, height);
            Data = new byte[Width * Height * 4];
        }

        public static Pixels From(BitmapSource source) => From(source, new Int32Rect(0, 0, source.PixelWidth, source.PixelHeight));

        public static Pixels From(BitmapSource source, Int32Rect area)
        {
            BitmapSource conv = source.Format == PixelFormats.Pbgra32 ? source : new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
            var p = new Pixels(area.Width, area.Height);
            conv.CopyPixels(area, p.Data, p.Width * 4, 0);
            return p;
        }

        public BitmapSource ToBitmap()
        {
            var b = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Pbgra32, null, Data, Width * 4);
            b.Freeze();
            return b;
        }

        public int Index(int x, int y) => (y * Width + x) * 4;

        public Pixels Crop(Int32Rect r)
        {
            var p = new Pixels(r.Width, r.Height);
            for (int y = 0; y < r.Height; y++) Buffer.BlockCopy(Data, Index(r.X, r.Y + y), p.Data, y * p.Width * 4, r.Width * 4);
            return p;
        }

        public Pixels Transpose()
        {
            var t = new Pixels(Height, Width);
            for (int y = 0; y < Height; y++)
                for (int x = 0; x < Width; x++)
                    Buffer.BlockCopy(Data, Index(x, y), t.Data, t.Index(y, x), 4);
            return t;
        }

        /// <summary>Draws src over this buffer at (dx, dy), premultiplied source-over.</summary>
        public void Composite(Pixels src, int dx, int dy)
        {
            for (int y = 0; y < src.Height; y++)
            {
                int ty = y + dy; if (ty < 0 || ty >= Height) continue;
                for (int x = 0; x < src.Width; x++)
                {
                    int tx = x + dx; if (tx < 0 || tx >= Width) continue;
                    int s = src.Index(x, y), d = Index(tx, ty);
                    int sa = src.Data[s + 3];
                    if (sa == 255) { Buffer.BlockCopy(src.Data, s, Data, d, 4); continue; }
                    if (sa == 0) continue;
                    int inv = 255 - sa;
                    for (int c = 0; c < 4; c++) Data[d + c] = (byte)Math.Min(255, src.Data[s + c] + (Data[d + c] * inv + 127) / 255);
                }
            }
        }

        public void FillColour(Color c)
        {
            byte a = c.A, r = (byte)(c.R * a / 255), g = (byte)(c.G * a / 255), b = (byte)(c.B * a / 255);
            for (int i = 0; i < Data.Length; i += 4) { Data[i] = b; Data[i + 1] = g; Data[i + 2] = r; Data[i + 3] = a; }
        }
    }

    internal enum SeamStyle { Straight, Torn, Wave }

    /// <summary>How a cut out joins the two parts: the edge shape, how deep and wide its teeth or waves are, and an optional line along the join.</summary>
    internal sealed class SeamOptions
    {
        public const int MinDepth = 2, MaxDepth = 40, MinSize = 8, MaxSize = 200;
        /// <summary>The line colour that darkens the pixels under it (v0.1.0-0.1.1's join mark).</summary>
        public static readonly Color ShadeLine = Color.FromArgb(0x73, 0, 0, 0);

        public SeamStyle Style = SeamStyle.Straight;
        public int Depth = 7;          // how far a torn or wavy edge reaches either side, px
        public int Size = 36;          // wave length, or roughly four tears, px
        public bool Line;              // draw a line along the join (off: the edges just meet)
        public Color LineColour = ShadeLine;
        public int LineWidth = 1;

        public static SeamOptions Of(SeamStyle style, bool line = false) => new SeamOptions { Style = style, Line = line };
    }

    [Flags]
    internal enum Sides { None = 0, Top = 1, Bottom = 2, Left = 4, Right = 8, All = 15 }

    /// <summary>NoCap's own pixel code for the editor: blur, pixelate, rotate, flip, resize, trim, cut out and effects.</summary>
    internal static class ImageOps
    {
        // ---------- blur and pixelate patches ----------

        /// <summary>The area blurred (three box passes ~ gaussian), sampling the image around it so the edges blend.</summary>
        public static BitmapSource BlurPatch(BitmapSource image, Int32Rect area, double radius)
        {
            int r = Math.Max(1, (int)Math.Round(radius / 2));
            int margin = r * 3;
            int x0 = Math.Max(0, area.X - margin), y0 = Math.Max(0, area.Y - margin);
            int x1 = Math.Min(image.PixelWidth, area.X + area.Width + margin), y1 = Math.Min(image.PixelHeight, area.Y + area.Height + margin);
            var p = Pixels.From(image, new Int32Rect(x0, y0, x1 - x0, y1 - y0));
            for (int pass = 0; pass < 3; pass++) BoxBlur(p, r);
            return p.Crop(new Int32Rect(area.X - x0, area.Y - y0, area.Width, area.Height)).ToBitmap();
        }

        /// <summary>Blocks of the average colour, aligned to the area's corner.</summary>
        public static BitmapSource PixelatePatch(BitmapSource image, Int32Rect area, int block)
        {
            var p = Pixels.From(image, area);
            block = Math.Max(1, block);
            for (int by = 0; by < p.Height; by += block)
                for (int bx = 0; bx < p.Width; bx += block)
                {
                    int w = Math.Min(block, p.Width - bx), h = Math.Min(block, p.Height - by);
                    long b = 0, g = 0, rr = 0, a = 0;
                    for (int y = by; y < by + h; y++)
                        for (int x = bx; x < bx + w; x++) { int i = p.Index(x, y); b += p.Data[i]; g += p.Data[i + 1]; rr += p.Data[i + 2]; a += p.Data[i + 3]; }
                    long n = w * h;
                    byte vb = (byte)(b / n), vg = (byte)(g / n), vr = (byte)(rr / n), va = (byte)(a / n);
                    for (int y = by; y < by + h; y++)
                        for (int x = bx; x < bx + w; x++) { int i = p.Index(x, y); p.Data[i] = vb; p.Data[i + 1] = vg; p.Data[i + 2] = vr; p.Data[i + 3] = va; }
                }
            return p.ToBitmap();
        }

        /// <summary>One horizontal and one vertical running-sum box pass, edges clamped.</summary>
        internal static void BoxBlur(Pixels p, int r)
        {
            int w = p.Width, h = p.Height, div = 2 * r + 1;
            var line = new int[Math.Max(w, h) * 4];
            for (int y = 0; y < h; y++)
            {
                for (int c = 0; c < 4; c++)
                {
                    int sum = 0;
                    for (int i = -r; i <= r; i++) sum += p.Data[p.Index(Clamp(i, w), y) + c];
                    for (int x = 0; x < w; x++)
                    {
                        line[x * 4 + c] = sum / div;
                        sum += p.Data[p.Index(Clamp(x + r + 1, w), y) + c] - p.Data[p.Index(Clamp(x - r, w), y) + c];
                    }
                }
                for (int x = 0; x < w; x++) for (int c = 0; c < 4; c++) p.Data[p.Index(x, y) + c] = (byte)line[x * 4 + c];
            }
            for (int x = 0; x < w; x++)
            {
                for (int c = 0; c < 4; c++)
                {
                    int sum = 0;
                    for (int i = -r; i <= r; i++) sum += p.Data[p.Index(x, Clamp(i, h)) + c];
                    for (int y = 0; y < h; y++)
                    {
                        line[y * 4 + c] = sum / div;
                        sum += p.Data[p.Index(x, Clamp(y + r + 1, h)) + c] - p.Data[p.Index(x, Clamp(y - r, h)) + c];
                    }
                }
                for (int y = 0; y < h; y++) for (int c = 0; c < 4; c++) p.Data[p.Index(x, y) + c] = (byte)line[y * 4 + c];
            }
        }

        private static int Clamp(int v, int n) => v < 0 ? 0 : v >= n ? n - 1 : v;

        // ---------- geometry ----------

        public static BitmapSource Rotate90(BitmapSource image, bool clockwise)
        {
            var s = Pixels.From(image);
            var d = new Pixels(s.Height, s.Width);
            for (int y = 0; y < s.Height; y++)
                for (int x = 0; x < s.Width; x++)
                {
                    int nx = clockwise ? s.Height - 1 - y : y, ny = clockwise ? x : s.Width - 1 - x;
                    Buffer.BlockCopy(s.Data, s.Index(x, y), d.Data, d.Index(nx, ny), 4);
                }
            return d.ToBitmap();
        }

        public static BitmapSource Flip(BitmapSource image, bool horizontal)
        {
            var s = Pixels.From(image);
            var d = new Pixels(s.Width, s.Height);
            for (int y = 0; y < s.Height; y++)
                for (int x = 0; x < s.Width; x++)
                {
                    int nx = horizontal ? s.Width - 1 - x : x, ny = horizontal ? y : s.Height - 1 - y;
                    Buffer.BlockCopy(s.Data, s.Index(x, y), d.Data, d.Index(nx, ny), 4);
                }
            return d.ToBitmap();
        }

        /// <summary>Resamples to exactly width x height with a tent filter that widens when shrinking (no aliasing).</summary>
        public static BitmapSource Resize(BitmapSource image, int width, int height)
        {
            var s = Pixels.From(image);
            if (width == s.Width && height == s.Height) return s.ToBitmap();
            var h = ResampleRows(s, Math.Max(1, width));
            var v = ResampleRows(h.Transpose(), Math.Max(1, height)).Transpose();
            return v.ToBitmap();
        }

        private static Pixels ResampleRows(Pixels s, int newWidth)
        {
            var d = new Pixels(newWidth, s.Height);
            double scale = (double)s.Width / newWidth;
            double support = Math.Max(1, scale);
            var acc = new double[4];
            for (int x = 0; x < newWidth; x++)
            {
                double centre = (x + 0.5) * scale - 0.5;
                int lo = (int)Math.Floor(centre - support) + 1, hi = (int)Math.Ceiling(centre + support) - 1;
                if (hi < lo) hi = lo;
                for (int y = 0; y < s.Height; y++)
                {
                    acc[0] = acc[1] = acc[2] = acc[3] = 0;
                    double total = 0;
                    for (int i = lo; i <= hi; i++)
                    {
                        double wgt = 1 - Math.Abs(i - centre) / support;
                        if (wgt <= 0) continue;
                        int idx = s.Index(Clamp(i, s.Width), y);
                        for (int c = 0; c < 4; c++) acc[c] += s.Data[idx + c] * wgt;
                        total += wgt;
                    }
                    if (total <= 0) { Buffer.BlockCopy(s.Data, s.Index(Clamp((int)Math.Round(centre), s.Width), y), d.Data, d.Index(x, y), 4); continue; }
                    int o = d.Index(x, y);
                    for (int c = 0; c < 4; c++) d.Data[o + c] = (byte)Math.Max(0, Math.Min(255, Math.Round(acc[c] / total)));
                }
            }
            return d;
        }

        /// <summary>The image without uniform borders. Each side is trimmed while its whole row/column matches that side's corner colour.</summary>
        public static Int32Rect AutoCropBounds(BitmapSource image, int tolerance = 10)
        {
            var p = Pixels.From(image);
            int w = p.Width, h = p.Height;
            int tl = p.Index(0, 0), br = p.Index(w - 1, h - 1);
            bool Same(int i, int refIdx)
            {
                for (int c = 0; c < 4; c++) if (Math.Abs(p.Data[i + c] - p.Data[refIdx + c]) > tolerance) return false;
                return true;
            }
            bool RowSame(int y, int x0, int x1, int r) { for (int x = x0; x <= x1; x++) if (!Same(p.Index(x, y), r)) return false; return true; }
            bool ColSame(int x, int y0, int y1, int r) { for (int y = y0; y <= y1; y++) if (!Same(p.Index(x, y), r)) return false; return true; }

            int top = 0, bottom = h - 1, left = 0, right = w - 1;
            while (top < bottom && RowSame(top, 0, w - 1, tl)) top++;
            while (bottom > top && RowSame(bottom, 0, w - 1, br)) bottom--;
            while (left < right && ColSame(left, top, bottom, tl)) left++;
            while (right > left && ColSame(right, top, bottom, br)) right--;
            return new Int32Rect(left, top, right - left + 1, bottom - top + 1);
        }

        /// <summary>Removes rows [start, end) (horizontal band) or columns (vertical band) and joins the two parts along a straight, torn or wavy seam.</summary>
        public static BitmapSource CutOut(BitmapSource image, int start, int end, bool horizontalBand, SeamStyle seam)
            => CutOut(image, start, end, horizontalBand, SeamOptions.Of(seam, line: true));

        public static BitmapSource CutOut(BitmapSource image, int start, int end, bool horizontalBand, SeamOptions seam)
        {
            seam = seam ?? new SeamOptions();
            var src = Pixels.From(image);
            if (!horizontalBand) src = src.Transpose();
            int H = src.Height, W = src.Width;
            start = Math.Max(0, Math.Min(H, start)); end = Math.Max(start, Math.Min(H, end));
            int band = end - start;
            if (band <= 0 || band >= H) return image;
            int outH = H - band;
            int depth = Math.Max(SeamOptions.MinDepth, Math.Min(SeamOptions.MaxDepth, seam.Depth));
            int amp = seam.Style == SeamStyle.Straight ? 0 : Math.Max(0, Math.Min(depth, Math.Min(band / 2, Math.Min(start, H - end))));
            var offsets = SeamProfile(W, amp, seam.Style, 17, seam.Size);
            var d = new Pixels(W, outH);
            for (int y = 0; y < outH; y++)
                for (int x = 0; x < W; x++)
                {
                    int sy = y < start + offsets[x] ? y : y + band;
                    Buffer.BlockCopy(src.Data, src.Index(x, Clamp(sy, H)), d.Data, d.Index(x, y), 4);
                }
            if (seam.Line) DrawSeamLine(d, start, offsets, seam.LineColour, Math.Max(1, Math.Min(8, seam.LineWidth)));
            return (horizontalBand ? d : d.Transpose()).ToBitmap();
        }

        /// <summary>A line of the given colour and width along the join, joined up where a torn or wavy edge steps.</summary>
        private static void DrawSeamLine(Pixels d, int start, int[] offsets, Color colour, int width)
        {
            double a = colour.A / 255.0;
            int W = d.Width, H = d.Height, before = (width - 1) / 2;
            for (int x = 0; x < W; x++)
            {
                int y = start + offsets[x];
                int prev = x > 0 ? start + offsets[x - 1] : y;
                int top = Math.Min(y, prev) - before, bottom = Math.Max(y, prev) - before + width - 1;
                for (int yy = Math.Max(0, top); yy <= Math.Min(H - 1, bottom); yy++)
                {
                    int i = d.Index(x, yy);   // premultiplied BGRA
                    d.Data[i] = (byte)Math.Round(d.Data[i] * (1 - a) + colour.B * a);
                    d.Data[i + 1] = (byte)Math.Round(d.Data[i + 1] * (1 - a) + colour.G * a);
                    d.Data[i + 2] = (byte)Math.Round(d.Data[i + 2] * (1 - a) + colour.R * a);
                    d.Data[i + 3] = (byte)Math.Round(d.Data[i + 3] * (1 - a) + 255 * a);   // premultiplied: "over"
                }
            }
        }

        /// <summary>Per-column offset in [-amp, amp]: zero, a sine wave or a seeded jagged tear. size is the wave length (a tear is about a quarter of it).</summary>
        private static int[] SeamProfile(int length, int amp, SeamStyle style, int seed, int size = 36)
        {
            size = Math.Max(SeamOptions.MinSize, Math.Min(SeamOptions.MaxSize, size));
            var o = new int[length];
            if (amp <= 0 || style == SeamStyle.Straight) return o;
            if (style == SeamStyle.Wave)
            {
                for (int i = 0; i < length; i++) o[i] = (int)Math.Round(amp * Math.Sin(i * 2 * Math.PI / size));
                return o;
            }
            var rnd = new Random(seed);
            int x = 0; double v = 0;
            while (x < length)
            {
                int step = Math.Max(2, size / 9) + rnd.Next(Math.Max(1, size / 4));
                double next = (rnd.NextDouble() * 2 - 1) * amp;
                for (int i = 0; i < step && x + i < length; i++) o[x + i] = (int)Math.Round(v + (next - v) * i / step);
                x += step; v = next;
            }
            return o;
        }

        // ---------- effects ----------

        public static BitmapSource Border(BitmapSource image, Color colour, int width)
        {
            width = Math.Max(0, width);
            var s = Pixels.From(image);
            var d = new Pixels(s.Width + 2 * width, s.Height + 2 * width);
            d.FillColour(colour);
            d.Composite(s, width, width);
            return d.ToBitmap();
        }

        /// <summary>Adds a soft shadow below-right. The result is width + offset + 2*blur wide (and the same for height); the image sits at (blur, blur).</summary>
        public static BitmapSource DropShadow(BitmapSource image, int offset, int blur, double opacity)
        {
            offset = Math.Max(0, offset); blur = Math.Max(0, blur);
            var s = Pixels.From(image);
            var d = new Pixels(s.Width + offset + 2 * blur, s.Height + offset + 2 * blur);
            var shadow = new Pixels(d.Width, d.Height);
            for (int y = 0; y < s.Height; y++)
                for (int x = 0; x < s.Width; x++)
                    shadow.Data[shadow.Index(x + blur + offset, y + blur + offset) + 3] = (byte)(s.Data[s.Index(x, y) + 3] * opacity);
            int r = Math.Max(1, blur / 3);
            if (blur > 0) for (int pass = 0; pass < 3; pass++) BoxBlur(shadow, r);
            d.Composite(shadow, 0, 0); // black: premultiplied colour stays 0
            d.Composite(s, blur, blur);
            return d.ToBitmap();
        }

        /// <summary>Makes the chosen edges look torn: pixels beyond a jagged line become transparent.</summary>
        public static BitmapSource TornEdges(BitmapSource image, Sides sides, int depth = 14)
        {
            var p = Pixels.From(image);
            depth = Math.Max(4, Math.Min(depth, Math.Min(p.Width, p.Height) / 3));
            void Tear(Pixels q, bool far, int seed)
            {
                var prof = SeamProfile(q.Width, depth / 2, SeamStyle.Torn, seed);
                for (int x = 0; x < q.Width; x++)
                {
                    int cut = depth / 2 + 1 + prof[x]; // 1 .. depth+1 rows cleared
                    for (int k = 0; k < cut && k < q.Height; k++)
                    {
                        int y = far ? q.Height - 1 - k : k;
                        int i = q.Index(x, y);
                        q.Data[i] = q.Data[i + 1] = q.Data[i + 2] = q.Data[i + 3] = 0;
                    }
                    // shade the paper edge a little
                    int ey = far ? q.Height - 1 - cut : cut;
                    if (ey >= 0 && ey < q.Height) { int i = q.Index(x, ey); for (int c = 0; c < 3; c++) q.Data[i + c] = (byte)(q.Data[i + c] * 0.8); }
                }
            }
            if ((sides & Sides.Top) != 0) Tear(p, false, 3);
            if ((sides & Sides.Bottom) != 0) Tear(p, true, 5);
            if ((sides & (Sides.Left | Sides.Right)) != 0)
            {
                var t = p.Transpose();
                if ((sides & Sides.Left) != 0) Tear(t, false, 7);
                if ((sides & Sides.Right) != 0) Tear(t, true, 11);
                p = t.Transpose();
            }
            return p.ToBitmap();
        }

        // ---------- helpers ----------

        /// <summary>Un-premultiplied colour of one pixel.</summary>
        public static Color Sample(BitmapSource image, int x, int y)
        {
            x = Clamp(x, image.PixelWidth); y = Clamp(y, image.PixelHeight);
            var conv = image.Format == PixelFormats.Bgra32 ? image : new FormatConvertedBitmap(image, PixelFormats.Bgra32, null, 0);
            var px = new byte[4];
            conv.CopyPixels(new Int32Rect(x, y, 1, 1), px, 4, 0);
            return Color.FromArgb(px[3], px[2], px[1], px[0]);
        }

        /// <summary>Any opened image as 96 DPI so 1 pixel = 1 DIP in the editor.</summary>
        public static BitmapSource Normalize(BitmapSource image)
        {
            if (image == null) return null;
            if (Math.Abs(image.DpiX - 96) < 0.5 && Math.Abs(image.DpiY - 96) < 0.5 && (image.Format == PixelFormats.Bgr32 || image.Format == PixelFormats.Pbgra32 || image.Format == PixelFormats.Bgra32))
            {
                if (!image.IsFrozen && image.CanFreeze) image.Freeze();
                return image;
            }
            return Pixels.From(image).ToBitmap();
        }

        public static Color ParseColour(string hex, Color fallback)
        {
            if (string.IsNullOrWhiteSpace(hex)) return fallback;
            try { return (Color)ColorConverter.ConvertFromString(hex.Trim()); } catch { return fallback; }
        }

        public static string Hex(Color c) => c.A == 255 ? $"#{c.R:X2}{c.G:X2}{c.B:X2}" : $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}";
    }
}
