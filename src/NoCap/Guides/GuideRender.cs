using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NoCap.Guides
{
    /// <summary>Draws a step's picture for export: hidden areas blocked out and each click marker with the step's number.</summary>
    internal static class GuideRender
    {
        public static readonly Color Accent = Color.FromRgb(0x17, 0x65, 0xC5);
        public static readonly Color Block = Color.FromRgb(0x19, 0x23, 0x34);

        /// <summary>Marker size for an image: about 1/30 of the shorter side, 14 to 40 px.</summary>
        public static double MarkerRadius(int width, int height) => Math.Max(14, Math.Min(40, Math.Min(width, height) / 30.0));

        public static BitmapSource Render(BitmapSource image, GuideStep step, int number)
        {
            int w = image.PixelWidth, h = image.PixelHeight;
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen())
            {
                dc.DrawImage(image, new Rect(0, 0, w, h));
                DrawMarks(dc, step, number, w, h);
            }
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            rtb.Freeze();
            return rtb;
        }

        public static void DrawMarks(DrawingContext dc, GuideStep step, int number, int w, int h)
        {
            var block = new SolidColorBrush(Block); block.Freeze();
            foreach (var b in step.Hidden)
            {
                var r = Rect.Intersect(new Rect(b.X, b.Y, b.Width, b.Height), new Rect(0, 0, w, h));
                if (!r.IsEmpty) dc.DrawRectangle(block, null, r);
            }
            double radius = MarkerRadius(w, h);
            var accent = new SolidColorBrush(Accent); accent.Freeze();
            var ring = new Pen(accent, Math.Max(2.5, radius / 6)); ring.Freeze();
            var halo = new Pen(Brushes.White, ring.Thickness + 3); halo.Freeze();
            foreach (var m in step.Markers)
            {
                var c = new Point(m.X, m.Y);
                dc.DrawEllipse(null, halo, c, radius, radius);
                dc.DrawEllipse(null, ring, c, radius, radius);
                dc.DrawEllipse(accent, null, c, radius / 5, radius / 5);
                // numbered badge above and right of the ring, kept inside the picture
                double br = radius * 0.62;
                var bc = new Point(Math.Min(w - br - 1, Math.Max(br + 1, c.X + radius * 0.95)), Math.Min(h - br - 1, Math.Max(br + 1, c.Y - radius * 0.95)));
                dc.DrawEllipse(accent, new Pen(Brushes.White, 2), bc, br, br);
                var text = new FormattedText(number.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), br * 1.15, Brushes.White, 1.0);
                dc.DrawText(text, new Point(bc.X - text.Width / 2, bc.Y - text.Height / 2));
            }
        }

        public static byte[] Png(BitmapSource image)
        {
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(image));
            using (var ms = new MemoryStream()) { enc.Save(ms); return ms.ToArray(); }
        }
    }
}
