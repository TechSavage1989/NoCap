using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace NoCap.Library
{
    /// <summary>
    /// The card that rides along with the pointer while captures are dragged out of the recent strip or the library:
    /// the thumbnail on a raised card with the name (or a stack and a count for several), and a pill that says
    /// whether the place under the pointer takes the drop. It is a small top-most window that never activates and
    /// lets every mouse message through (layered, WS_EX_TRANSPARENT and HTTRANSPARENT), and it always sits below and
    /// right of the pointer's hot spot, never under it, so the drop target is found exactly as it was without it.
    /// </summary>
    internal sealed class DragPreview : IDisposable
    {
        public const double MaxThumbWidth = 176, MaxThumbHeight = 116, MinThumbWidth = 120, MinThumbHeight = 64;

        /// <summary>Where the card's top-left corner sits from the pointer's hot spot (device-independent pixels).</summary>
        public static readonly Vector PointerOffset = new Vector(14, 18);

        /// <summary>Room round the card inside the window for the shadow and the count badge. Left and top are small so the window never covers the hot spot.</summary>
        private static readonly Thickness Room = new Thickness(4, 10, 20, 22);

        /// <summary>Self-test: pop the card in even where Windows animations are off (the build machines have them off).</summary>
        internal static bool? Animate;

        public const string CopyText = "Copy", NotHereText = "Drop on a folder or app";

        private const int WS_POPUP = unchecked((int)0x80000000);
        private const int WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
        private const int WM_NCHITTEST = 0x84, WM_MOUSEACTIVATE = 0x21, HTTRANSPARENT = -1, MA_NOACTIVATE = 3;
        private const uint SWP_NOSIZE = 0x1, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);

        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out Native.RECT r);
        [DllImport("user32.dll")] internal static extern bool IsWindow(IntPtr hwnd);

        private readonly HwndSource _source;
        private readonly Border _card;
        private readonly Border _pill;
        private readonly TextBlock _pillText;
        private bool? _accepting;
        private int _x = int.MinValue, _y = int.MinValue;

        public int Count { get; }
        public string Title { get; }
        public IntPtr Handle { get; }
        public bool Shown { get; private set; }
        /// <summary>How many times the card moved with the pointer.</summary>
        public int Moves { get; private set; }
        /// <summary>True once a drop target under the pointer said it takes the drop.</summary>
        public bool EverAccepted { get; private set; }
        /// <summary>False if the card's window was ever over the pointer's hot spot (it must never be).</summary>
        public bool StayedOffPointer { get; private set; } = true;
        /// <summary>Pixels between the hot spot and the card's corner at the last move (how closely it follows).</summary>
        public double LastDistance { get; private set; }
        public Size CardSize => new Size(_card.ActualWidth, _card.ActualHeight);
        public string PillText => _pillText.Text;

        public DragPreview(ImageSource thumb, string name, int count)
        {
            Count = Math.Max(1, count);
            Title = Count == 1 ? name ?? "" : Count + " captures";

            var layers = new Grid { Margin = Room };
            // several: one or two cards fanned out behind the front one
            for (int i = Math.Min(Count, 3) - 1; i >= 1; i--)
            {
                var back = new Border { CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1), RenderTransformOrigin = new Point(0.5, 0.5) };
                var t = new TransformGroup();
                t.Children.Add(new RotateTransform(i == 1 ? 4 : -3.5));
                t.Children.Add(new TranslateTransform(i * 5, i * 3));
                back.RenderTransform = t;
                back.SetResourceReference(Border.BackgroundProperty, "Nc.Raised");
                back.SetResourceReference(Border.BorderBrushProperty, "Nc.Line");
                layers.Children.Add(back);
            }

            Size fit = FitThumb(thumb);
            var picture = new Border { Width = fit.Width, Height = fit.Height, CornerRadius = new CornerRadius(6) };
            picture.SetResourceReference(Border.BackgroundProperty, "Nc.Canvas");
            if (thumb != null)
            {
                var img = new Image { Source = thumb, Stretch = Stretch.Uniform, Clip = new RectangleGeometry(new Rect(0, 0, fit.Width, fit.Height), 6, 6) };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                picture.Child = img;
            }
            else
            {
                // no thumbnail (yet): the file type, large, the way the library shows a file it can't draw
                string ext = (System.IO.Path.GetExtension(name ?? "") ?? "").TrimStart('.').ToUpperInvariant();
                var glyph = new TextBlock { Text = Count > 1 || ext.Length == 0 ? "FILES" : ext, FontSize = 20, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                glyph.SetResourceReference(TextBlock.ForegroundProperty, "Nc.TextMuted");
                picture.Child = glyph;
            }

            var title = new TextBlock { Text = Title, FontSize = 12, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = fit.Width, Margin = new Thickness(2, 7, 2, 0) };
            title.SetResourceReference(TextBlock.ForegroundProperty, "Nc.Text");

            _pillText = new TextBlock { FontSize = 11, FontWeight = FontWeights.SemiBold };
            _pill = new Border { CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(0, 5, 0, 1), HorizontalAlignment = HorizontalAlignment.Left, Child = _pillText };

            var stack = new StackPanel();
            stack.Children.Add(picture);
            stack.Children.Add(title);
            stack.Children.Add(_pill);

            _card = new Border
            {
                CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1.5), Padding = new Thickness(7), Child = stack,
                Effect = new DropShadowEffect { BlurRadius = 18, ShadowDepth = 5, Direction = 290, Opacity = 0.38, Color = Colors.Black },
                RenderTransformOrigin = new Point(0, 0),
            };
            _card.SetResourceReference(Border.BackgroundProperty, "Nc.Panel");
            _card.SetResourceReference(Border.BorderBrushProperty, "Nc.Accent");
            layers.Children.Add(_card);

            if (Count > 1)
            {
                var n = new TextBlock { Text = Count > 99 ? "99+" : Count.ToString(), FontSize = 11, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                n.SetResourceReference(TextBlock.ForegroundProperty, "Nc.OnAccent");
                var badge = new Border { MinWidth = 24, Height = 24, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(2), Padding = new Thickness(5, 0, 5, 0), Child = n, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, -10, -10, 0) };
                badge.SetResourceReference(Border.BackgroundProperty, "Nc.Accent");
                badge.SetResourceReference(Border.BorderBrushProperty, "Nc.Panel");
                layers.Children.Add(badge);
            }

            SetAccepting(false);

            var p = new HwndSourceParameters("NoCap drag preview", 1, 1)
            {
                WindowStyle = WS_POPUP,
                ExtendedWindowStyle = WS_EX_TOPMOST | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE,
                UsesPerPixelOpacity = true,
            };
            p.SetPosition(-32000, -32000);
            _source = new HwndSource(p);
            _source.AddHook(Hook);
            _source.SizeToContent = SizeToContent.WidthAndHeight;
            _source.RootVisual = layers;
            Handle = _source.Handle;
        }

        /// <summary>Builds the card for a drag, or null (logged) when it can't be made: the drag goes ahead without it.</summary>
        public static DragPreview TryCreate(ImageSource thumb, IList<string> paths)
        {
            try { return new DragPreview(thumb, paths.Count > 0 ? System.IO.Path.GetFileName(paths[0]) : "", paths.Count); }
            catch (Exception ex) { Log.Warn("Drag preview: " + ex.Message); return null; }
        }

        /// <summary>The thumbnail's size on the card: the picture's shape, at most 176×116, at least 120 wide.</summary>
        internal static Size FitThumb(ImageSource thumb)
        {
            double w = 0, h = 0;
            if (thumb is BitmapSource b) { w = b.PixelWidth; h = b.PixelHeight; }
            else if (thumb != null) { w = thumb.Width; h = thumb.Height; }
            if (w <= 0 || h <= 0 || double.IsNaN(w) || double.IsNaN(h)) return new Size(MaxThumbWidth, MaxThumbHeight * 0.75);
            double scale = Math.Min(MaxThumbWidth / w, MaxThumbHeight / h);
            return new Size(Math.Round(Math.Max(MinThumbWidth, Math.Min(MaxThumbWidth, w * scale))), Math.Round(Math.Max(MinThumbHeight, Math.Min(MaxThumbHeight, h * scale))));
        }

        private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_NCHITTEST) { handled = true; return new IntPtr(HTTRANSPARENT); }
            if (msg == WM_MOUSEACTIVATE) { handled = true; return new IntPtr(MA_NOACTIVATE); }
            return IntPtr.Zero;
        }

        private void SetAccepting(bool accepting)
        {
            if (_accepting == accepting) return;
            _accepting = accepting;
            if (accepting) EverAccepted = true;
            _pillText.Text = accepting ? "+ " + CopyText : NotHereText;
            _pill.SetResourceReference(Border.BackgroundProperty, accepting ? "Nc.Accent" : "Nc.Raised");
            _pillText.SetResourceReference(TextBlock.ForegroundProperty, accepting ? "Nc.OnAccent" : "Nc.TextMuted");
            _card.Opacity = accepting ? 1 : 0.88;
        }

        /// <summary>Shows the card at the pointer, popping in where Windows animations are on.</summary>
        public void Show()
        {
            Follow(false);
            if (Shown) return;
            Shown = true;
            if (Animate ?? SystemParameters.ClientAreaAnimation)
            {
                var ease = new QuadraticEase { EasingMode = EasingMode.EaseOut };
                var scale = new ScaleTransform(0.9, 0.9);
                _card.RenderTransform = scale;
                var grow = new DoubleAnimation(0.9, 1, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease };
                scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
                scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
                ((UIElement)_source.RootVisual).BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(120)) { EasingFunction = ease });
            }
            SetWindowPos(Handle, HWND_TOPMOST, _x, _y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
        }

        /// <summary>
        /// Moves the card to the pointer (called from the drag's feedback events) and, when <paramref name="accepting"/>
        /// is given, shows whether the place under the pointer takes the drop. Flips to the other side of the pointer
        /// near the edge of a screen.
        /// </summary>
        public void Follow(bool? accepting)
        {
            if (_source == null || _source.IsDisposed) return;
            if (accepting.HasValue) SetAccepting(accepting.Value);
            if (!Native.GetCursorPos(out var pt)) return;
            double s = _source.CompositionTarget?.TransformToDevice.M11 ?? 1;
            GetWindowRect(Handle, out var r);
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            int x = pt.X + (int)Math.Round((PointerOffset.X - Room.Left) * s);
            int y = pt.Y + (int)Math.Round((PointerOffset.Y - Room.Top) * s);
            var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(pt.X, pt.Y)).Bounds;
            bool flipX = x + w > screen.Right, flipY = y + h > screen.Bottom;
            if (flipX) x = pt.X - w - (int)Math.Round(4 * s);
            if (flipY) y = pt.Y - h - (int)Math.Round(4 * s);
            if (pt.X >= x && pt.X < x + w && pt.Y >= y && pt.Y < y + h) StayedOffPointer = false;
            // from the hot spot to the card's nearest corner (its top-left, or the corner it flipped to)
            double dx = flipX ? pt.X - (x + w - Room.Right * s) : x + Room.Left * s - pt.X;
            double dy = flipY ? pt.Y - (y + h - Room.Bottom * s) : y + Room.Top * s - pt.Y;
            LastDistance = Math.Max(Math.Abs(dx), Math.Abs(dy));
            if (x == _x && y == _y) return;
            _x = x; _y = y;
            if (!Shown) return;
            SetWindowPos(Handle, HWND_TOPMOST, x, y, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
            Moves++;
        }

        public void Dispose()
        {
            try { if (_source != null && !_source.IsDisposed) _source.Dispose(); }
            catch (Exception ex) { Log.Warn("Drag preview close: " + ex.Message); }
        }
    }
}
