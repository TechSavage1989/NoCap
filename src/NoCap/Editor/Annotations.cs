using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace NoCap.Editor
{
    internal enum Tool { Select, Arrow, Line, Rectangle, Ellipse, Highlight, Text, Step, Pixelate, Crop }

    /// <summary>One markup item, stored in image pixel coordinates so export is exact at any zoom.</summary>
    internal sealed class Annotation
    {
        public Tool Kind;
        public Point A, B;            // line/arrow endpoints, or the two corners of a box
        public Color Colour;
        public double Stroke;
        public string Text = "";
        public int Number;

        public Rect Box => new Rect(A, B);

        public Annotation Clone() => (Annotation)MemberwiseClone();

        public void Offset(Vector v) { A += v; B += v; }

        public double FontSize => Math.Max(12, Stroke * 3.5 + 10);
        public double StepDiameter => Math.Max(22, Stroke * 4 + 18);

        public Rect Bounds
        {
            get
            {
                switch (Kind)
                {
                    case Tool.Text:
                        var ft = Measure();
                        return new Rect(A.X, A.Y, Math.Max(ft.Width, 8) + 8, ft.Height + 4);
                    case Tool.Step:
                        double d = StepDiameter;
                        return new Rect(A.X - d / 2, A.Y - d / 2, d, d);
                    default:
                        var r = Box; r.Inflate(Stroke / 2 + 2, Stroke / 2 + 2); return r;
                }
            }
        }

        public FormattedText Measure() =>
#pragma warning disable CS0618 // PixelsPerDip overload is .NET 4.6.2+, kept simple for one DPI-agnostic image space
            new FormattedText(string.IsNullOrEmpty(Text) ? " " : Text, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), FontSize, Brushes.Black);
#pragma warning restore CS0618

        public bool Hit(Point p)
        {
            double tolerance = Math.Max(6, Stroke + 4);
            switch (Kind)
            {
                case Tool.Arrow:
                case Tool.Line:
                    return DistanceToSegment(p, A, B) <= tolerance;
                case Tool.Rectangle:
                case Tool.Ellipse:
                    var outer = Box; outer.Inflate(tolerance, tolerance);
                    var inner = Box; inner.Inflate(-tolerance, -tolerance);
                    return outer.Contains(p) && (inner.IsEmpty || inner.Width <= 0 || !inner.Contains(p));
                default:
                    return Bounds.Contains(p);
            }
        }

        private static double DistanceToSegment(Point p, Point a, Point b)
        {
            var ab = b - a; var ap = p - a;
            double len = ab.LengthSquared;
            double t = len < 0.001 ? 0 : Math.Max(0, Math.Min(1, (ap.X * ab.X + ap.Y * ab.Y) / len));
            return (p - (a + ab * t)).Length;
        }

        /// <summary>Builds the visual for this item. The base image is needed only by pixelate.</summary>
        public UIElement Render(BitmapSource baseImage)
        {
            var brush = new SolidColorBrush(Colour); brush.Freeze();
            switch (Kind)
            {
                case Tool.Line:
                    return Positioned(new Line { X1 = A.X, Y1 = A.Y, X2 = B.X, Y2 = B.Y, Stroke = brush, StrokeThickness = Stroke, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                case Tool.Arrow:
                    return Positioned(new Path { Data = ArrowGeometry(), Stroke = brush, Fill = brush, StrokeThickness = Stroke, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
                case Tool.Rectangle:
                    return Boxed(new Rectangle { Stroke = brush, StrokeThickness = Stroke, RadiusX = 2, RadiusY = 2 });
                case Tool.Ellipse:
                    return Boxed(new Ellipse { Stroke = brush, StrokeThickness = Stroke });
                case Tool.Highlight:
                    var hb = new SolidColorBrush(Color.FromArgb(0x70, Colour.R, Colour.G, Colour.B)); hb.Freeze();
                    return Boxed(new Rectangle { Fill = hb });
                case Tool.Text:
                    var tb = new TextBlock
                    {
                        Text = Text, Foreground = brush, FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.SemiBold, FontSize = FontSize,
                        Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 3, ShadowDepth = 0, Opacity = 0.55, Color = IsLight(Colour) ? Colors.Black : Colors.White },
                    };
                    Canvas.SetLeft(tb, A.X + 4); Canvas.SetTop(tb, A.Y + 2);
                    return tb;
                case Tool.Step:
                    double d = StepDiameter;
                    var g = new Grid { Width = d, Height = d };
                    g.Children.Add(new Ellipse { Fill = brush, Stroke = Brushes.White, StrokeThickness = Math.Max(1.5, d / 14) });
                    g.Children.Add(new TextBlock
                    {
                        Text = Number.ToString(), Foreground = IsLight(Colour) ? Brushes.Black : Brushes.White, FontWeight = FontWeights.Bold,
                        FontSize = d * 0.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, FontFamily = new FontFamily("Segoe UI"),
                    });
                    Canvas.SetLeft(g, A.X - d / 2); Canvas.SetTop(g, A.Y - d / 2);
                    return g;
                case Tool.Pixelate:
                    return Boxed(new Image { Source = Pixelated(baseImage), Stretch = Stretch.Fill, SnapsToDevicePixels = true }, nearest: true);
            }
            return new Canvas();
        }

        private static bool IsLight(Color c) => (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 170;

        private UIElement Positioned(Shape s) { s.SnapsToDevicePixels = false; return s; }

        private UIElement Boxed(FrameworkElement e, bool nearest = false)
        {
            var r = Box;
            e.Width = Math.Max(1, r.Width); e.Height = Math.Max(1, r.Height);
            if (nearest) RenderOptions.SetBitmapScalingMode(e, BitmapScalingMode.NearestNeighbor);
            Canvas.SetLeft(e, r.X); Canvas.SetTop(e, r.Y);
            return e;
        }

        private Geometry ArrowGeometry()
        {
            var dir = B - A;
            double len = dir.Length;
            var geo = new StreamGeometry();
            using (var ctx = geo.Open())
            {
                if (len < 1) { ctx.BeginFigure(A, false, false); ctx.LineTo(B, true, false); }
                else
                {
                    dir.Normalize();
                    double head = Math.Min(len * 0.6, Math.Max(10, Stroke * 3.2));
                    var normal = new Vector(-dir.Y, dir.X);
                    var baseCentre = B - dir * head;
                    ctx.BeginFigure(A, false, false);
                    ctx.LineTo(baseCentre, true, true);
                    ctx.BeginFigure(B, true, true);
                    ctx.LineTo(baseCentre + normal * head * 0.55, true, true);
                    ctx.LineTo(baseCentre - normal * head * 0.55, true, true);
                }
            }
            geo.Freeze();
            return geo;
        }

        private BitmapSource Pixelated(BitmapSource source)
        {
            if (source == null) return null;
            var r = Box;
            int x = (int)Math.Max(0, Math.Floor(r.X)), y = (int)Math.Max(0, Math.Floor(r.Y));
            int w = (int)Math.Min(source.PixelWidth - x, Math.Ceiling(r.Width)), h = (int)Math.Min(source.PixelHeight - y, Math.Ceiling(r.Height));
            if (w < 1 || h < 1) return null;
            double block = Math.Max(6, Stroke * 2.5);
            var crop = new CroppedBitmap(source, new Int32Rect(x, y, w, h));
            var small = new TransformedBitmap(crop, new ScaleTransform(Math.Max(1.0 / w, 1 / block), Math.Max(1.0 / h, 1 / block)));
            small.Freeze();
            return small;
        }
    }
}
