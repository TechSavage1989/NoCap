using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Microsoft.Win32;
using NoCap.Themes;
using NoCap.Ui;

namespace NoCap.Editor
{
    /// <summary>Markup editor. Opens at the capture's real size, or the same aspect ratio fitted to the work area.</summary>
    internal sealed class EditorWindow : Window
    {
        private sealed class State
        {
            public BitmapSource Image;
            public List<Annotation> Items;
        }

        private static readonly (string Name, string Hex)[] Palette =
        {
            ("Red", "#E53935"), ("Orange", "#FB8C00"), ("Yellow", "#FDD835"), ("Green", "#43A047"),
            ("Blue", "#1E88E5"), ("Purple", "#8E24AA"), ("Black", "#212121"), ("White", "#FFFFFF"),
        };

        private readonly AppSettings _settings;
        private readonly Action _saveSettings;
        private BitmapSource _image;
        private List<Annotation> _items = new List<Annotation>();
        private readonly Stack<State> _undo = new Stack<State>();
        private readonly Stack<State> _redo = new Stack<State>();
        private string _savedPath;
        private bool _dirty;

        private Tool _tool = Tool.Arrow;
        private Color _colour;
        private double _stroke;
        private double _zoom = 1;

        // visuals
        private readonly Grid _surface = new Grid();
        private readonly Image _imageView = new Image { Stretch = Stretch.Fill };
        private readonly Canvas _layer = new Canvas { ClipToBounds = true };
        private readonly Canvas _overlay = new Canvas { IsHitTestVisible = false };
        private readonly ScaleTransform _scale = new ScaleTransform();
        private readonly ScrollViewer _scroller = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
        private readonly Dictionary<Tool, ToggleButton> _toolButtons = new Dictionary<Tool, ToggleButton>();
        private readonly List<ToggleButton> _swatches = new List<ToggleButton>();
        private readonly TextBlock _sizeText = new TextBlock();
        private readonly TextBlock _zoomText = new TextBlock();
        private readonly Button _pathButton;
        private readonly TextBlock _statusText = new TextBlock();
        private Button _undoButton, _redoButton;
        private ToggleButton _themeToggle;

        // interaction
        private Annotation _draft;
        private Annotation _selected;
        private Point _dragStart;
        private bool _dragging;
        private Point _moveOrigin;
        private TextBox _textEditor;

        public BitmapSource CurrentImage => _image;
        public IReadOnlyList<Annotation> Items => _items;

        /// <summary>Where the capture came from (null when unknown). Set by the capture pipeline.</summary>
        public NoCap.Capture.CaptureInfo Info { get; }

        public EditorWindow(BitmapSource image, string savedPath, string title, AppSettings settings, Action saveSettings, NoCap.Capture.CaptureInfo info = null)
        {
            Info = info;
            _image = image ?? throw new ArgumentNullException(nameof(image));
            _savedPath = savedPath;
            _settings = settings;
            _saveSettings = saveSettings;
            _colour = ParseColour(settings.EditorColor);
            _stroke = Math.Max(1, settings.EditorStroke);

            Style = (Style)Application.Current.Resources["NcWindow"];
            Title = string.IsNullOrWhiteSpace(title) ? "NoCap editor" : title + " - NoCap";
            Icon = AppIcons.WindowIcon;
            MinWidth = 560; MinHeight = 360;
            ShowActivated = true;

            var root = new DockPanel { LastChildFill = true };
            root.Children.Add(BuildToolbar());
            _pathButton = new Button { Style = (Style)Application.Current.Resources["Nc.Link"], MinHeight = 22, Padding = new Thickness(4, 0, 4, 0), ToolTip = "Click to copy the file path" };
            _pathButton.Click += (s, e) => { if (_savedPath != null) Flash(ClipboardHelper.TrySetText(_savedPath) ? "Path copied" : "Clipboard busy, try again"); };
            root.Children.Add(BuildStatusBar());

            _surface.Children.Add(_imageView);
            _surface.Children.Add(_layer);
            _surface.Children.Add(_overlay);
            _surface.LayoutTransform = _scale;
            _surface.HorizontalAlignment = HorizontalAlignment.Center;
            _surface.VerticalAlignment = VerticalAlignment.Center;
            _surface.Background = Brushes.Transparent;
            _surface.Cursor = Cursors.Cross;
            RenderOptions.SetBitmapScalingMode(_imageView, BitmapScalingMode.HighQuality);
            var canvasHost = new Border { Padding = new Thickness(12), Child = _surface };
            canvasHost.SetResourceReference(Border.BackgroundProperty, "Nc.Canvas");
            _scroller.Content = canvasHost;
            _scroller.SetResourceReference(Control.BackgroundProperty, "Nc.Canvas");
            root.Children.Add(_scroller);
            Content = root;

            _surface.MouseLeftButtonDown += OnDown;
            _surface.MouseMove += OnMove;
            _surface.MouseLeftButtonUp += OnUp;
            _scroller.PreviewMouseWheel += OnWheel;
            PreviewKeyDown += OnKey;
            Closing += OnClosing;
            SourceInitialized += (s, e) => ThemeManager.ApplyTitleBar(this);
            ThemeManager.Changed += OnThemeChanged;
            Closed += (s, e) => ThemeManager.Changed -= OnThemeChanged;

            LoadImage();
            SelectTool(Tool.Arrow);
            SizeToCapture();
            UpdatePathText();
        }

        // ---------- layout ----------

        private UIElement BuildToolbar()
        {
            var bar = new Border { BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(8, 6, 8, 6) };
            bar.SetResourceReference(Border.BackgroundProperty, "Nc.Panel");
            bar.SetResourceReference(Border.BorderBrushProperty, "Nc.Line");
            DockPanel.SetDock(bar, Dock.Top);

            var dock = new DockPanel();
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
            DockPanel.SetDock(right, Dock.Right);

            _themeToggle = new ToggleButton { Style = (Style)Application.Current.Resources["Nc.Tool"], ToolTip = "Switch light or dark theme", Margin = new Thickness(0, 0, 6, 0) };
            _themeToggle.Click += (s, e) => ToggleTheme();
            UpdateThemeToggle();
            right.Children.Add(_themeToggle);

            var copy = new Button { Content = Icons.WithText(Icons.Copy, "Copy"), ToolTip = "Copy the image (Ctrl+C)", Margin = new Thickness(0, 0, 6, 0) };
            copy.Click += (s, e) => CopyToClipboard();
            var saveAs = new Button { Content = Icons.WithText(Icons.Folder, "Save as"), ToolTip = "Save a copy somewhere else (Ctrl+Shift+S)", Margin = new Thickness(0, 0, 6, 0) };
            saveAs.Click += (s, e) => SaveAs();
            var save = new Button { Content = Icons.WithText(Icons.Save, "Save"), Style = (Style)Application.Current.Resources["Nc.Primary"], ToolTip = "Save changes (Ctrl+S)" };
            save.Click += (s, e) => Save();
            right.Children.Add(copy); right.Children.Add(saveAs); right.Children.Add(save);
            dock.Children.Add(right);

            var tools = new WrapPanel { Orientation = Orientation.Horizontal };
            AddTool(tools, Tool.Select, Icons.Select, "Select and move (V)");
            AddTool(tools, Tool.Arrow, Icons.Arrow, "Arrow (A)");
            AddTool(tools, Tool.Line, Icons.Line, "Line (L)");
            AddTool(tools, Tool.Rectangle, Icons.Rectangle, "Rectangle (R)");
            AddTool(tools, Tool.Ellipse, Icons.Ellipse, "Ellipse (E)");
            AddTool(tools, Tool.Highlight, Icons.Highlight, "Highlight (H)");
            AddTool(tools, Tool.Text, Icons.Text, "Text (T)");
            AddTool(tools, Tool.Step, Icons.Step, "Numbered step (N)");
            AddTool(tools, Tool.Pixelate, Icons.Pixelate, "Pixelate to hide details (P)");
            AddTool(tools, Tool.Crop, Icons.Crop, "Crop (C)");
            tools.Children.Add(Separator());

            foreach (var (name, hex) in Palette)
            {
                var c = ParseColour(hex);
                var sw = new ToggleButton
                {
                    Style = (Style)Application.Current.Resources["Nc.Tool"], ToolTip = name, Padding = new Thickness(4), Tag = c,
                    Content = new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(c), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x80, 0x80, 0x80)) },
                };
                AutomationName(sw, name + " colour");
                sw.Click += (s, e) => { _colour = (Color)((FrameworkElement)s).Tag; _settings.EditorColor = hex; RecolourSelection(); UpdateSwatches(); };
                _swatches.Add(sw);
                tools.Children.Add(sw);
            }

            var stroke = new ComboBox { Width = 84, Margin = new Thickness(6, 0, 0, 0), ToolTip = "Line width", VerticalAlignment = VerticalAlignment.Center };
            foreach (var w in new[] { 2, 3, 4, 6, 8, 12 }) stroke.Items.Add(new ComboBoxItem { Content = w + " px", Tag = (double)w });
            stroke.SelectedItem = stroke.Items.Cast<ComboBoxItem>().OrderBy(i => Math.Abs((double)i.Tag - _stroke)).First();
            stroke.SelectionChanged += (s, e) => { _stroke = (double)((ComboBoxItem)stroke.SelectedItem).Tag; _settings.EditorStroke = _stroke; RestrokeSelection(); };
            AutomationName(stroke, "Line width");
            tools.Children.Add(stroke);
            tools.Children.Add(Separator());

            _undoButton = IconButton(Icons.Undo, "Undo (Ctrl+Z)", Undo);
            _redoButton = IconButton(Icons.Redo, "Redo (Ctrl+Y)", Redo);
            tools.Children.Add(_undoButton);
            tools.Children.Add(_redoButton);
            tools.Children.Add(IconButton(Icons.Fit, "Fit to window (Ctrl+0)", () => SetZoom(FitZoom())));
            var actual = new Button { Content = "1:1", ToolTip = "Actual pixels (Ctrl+1)", MinWidth = 40, Margin = new Thickness(2, 0, 2, 0) };
            actual.Click += (s, e) => SetZoom(1);
            tools.Children.Add(actual);
            dock.Children.Add(tools);
            bar.Child = dock;
            UpdateSwatches();
            return bar;
        }

        private UIElement BuildStatusBar()
        {
            var bar = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(10, 3, 10, 3) };
            bar.SetResourceReference(Border.BackgroundProperty, "Nc.Panel");
            bar.SetResourceReference(Border.BorderBrushProperty, "Nc.Line");
            DockPanel.SetDock(bar, Dock.Bottom);
            var dock = new DockPanel();
            foreach (var t in new[] { _sizeText, _zoomText, _statusText })
            {
                t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 16, 0);
                t.SetResourceReference(TextBlock.ForegroundProperty, "Nc.TextMuted");
            }
            _statusText.SetResourceReference(TextBlock.ForegroundProperty, "Nc.Success");
            DockPanel.SetDock(_sizeText, Dock.Left); DockPanel.SetDock(_zoomText, Dock.Left); DockPanel.SetDock(_statusText, Dock.Right);
            dock.Children.Add(_sizeText); dock.Children.Add(_zoomText); dock.Children.Add(_statusText);
            _pathButton.HorizontalAlignment = HorizontalAlignment.Left;
            dock.Children.Add(_pathButton);
            bar.Child = dock;
            return bar;
        }

        private static void AutomationName(DependencyObject d, string name) => System.Windows.Automation.AutomationProperties.SetName(d, name);

        private UIElement Separator()
        {
            var r = new Rectangle { Width = 1, Height = 22, Margin = new Thickness(6, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            r.SetResourceReference(Shape.FillProperty, "Nc.Line");
            return r;
        }

        private void AddTool(Panel host, Tool tool, string icon, string tip)
        {
            var b = new ToggleButton { Style = (Style)Application.Current.Resources["Nc.Tool"], Content = Icons.Make(icon), ToolTip = tip, Margin = new Thickness(0, 0, 2, 0) };
            AutomationName(b, tip);
            b.Click += (s, e) => SelectTool(tool);
            _toolButtons[tool] = b;
            host.Children.Add(b);
        }

        private Button IconButton(string icon, string tip, Action action)
        {
            var b = new Button { Content = Icons.Make(icon), ToolTip = tip, MinWidth = 32, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(2, 0, 2, 0) };
            AutomationName(b, tip);
            b.Click += (s, e) => action();
            return b;
        }

        // ---------- sizing ----------

        private double DpiScale => Dpi.For(this);

        /// <summary>His rule: open at the capture's size; if it can't fit, keep its aspect ratio and fit the work area.</summary>
        private void SizeToCapture()
        {
            var work = SystemParameters.WorkArea;
            double dpi = Dpi.Scale;
            double imgW = _image.PixelWidth / dpi, imgH = _image.PixelHeight / dpi;
            const double chromeW = 16 + 24 + 4, chromeH = 32 + 48 + 28 + 24 + 8; // borders, padding, title bar, toolbar, status bar
            double availW = work.Width - chromeW - 24, availH = work.Height - chromeH - 24;
            double fit = Math.Min(1, Math.Min(availW / imgW, availH / imgH));
            _zoom = fit;
            Width = Math.Max(MinWidth, Math.Min(work.Width, imgW * fit + chromeW));
            Height = Math.Max(MinHeight, Math.Min(work.Height, imgH * fit + chromeH));
            Left = work.Left + (work.Width - Width) / 2;
            Top = work.Top + (work.Height - Height) / 2;
            WindowStartupLocation = WindowStartupLocation.Manual;
            ApplyZoom();
        }

        private double FitZoom()
        {
            double dpi = DpiScale;
            double availW = Math.Max(50, _scroller.ActualWidth - 30), availH = Math.Max(50, _scroller.ActualHeight - 30);
            return Math.Min(1, Math.Min(availW / (_image.PixelWidth / dpi), availH / (_image.PixelHeight / dpi)));
        }

        private void SetZoom(double z) { _zoom = Math.Max(0.05, Math.Min(8, z)); ApplyZoom(); }

        private void ApplyZoom()
        {
            // 1 image pixel = 1 DIP inside the surface; dividing by the DPI scale makes zoom 1 show true pixels.
            double s = _zoom / DpiScale;
            _scale.ScaleX = s; _scale.ScaleY = s;
            _zoomText.Text = Math.Round(_zoom * 100) + "%";
        }

        private void OnWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) return;
            SetZoom(_zoom * (e.Delta > 0 ? 1.15 : 1 / 1.15));
            e.Handled = true;
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi) { base.OnDpiChanged(oldDpi, newDpi); ApplyZoom(); }

        // ---------- model ----------

        private void LoadImage()
        {
            _imageView.Source = _image;
            _imageView.Width = _image.PixelWidth; _imageView.Height = _image.PixelHeight;
            _layer.Width = _overlay.Width = _image.PixelWidth;
            _layer.Height = _overlay.Height = _image.PixelHeight;
            _sizeText.Text = _image.PixelWidth + " × " + _image.PixelHeight + " px";
            Redraw();
        }

        private void Redraw()
        {
            _layer.Children.Clear();
            foreach (var a in _items) _layer.Children.Add(a.Render(_image));
            if (_draft != null) _layer.Children.Add(_draft.Render(_image));
            DrawSelection();
            if (_undoButton != null) { _undoButton.IsEnabled = _undo.Count > 0; _redoButton.IsEnabled = _redo.Count > 0; }
        }

        private void DrawSelection()
        {
            _overlay.Children.Clear();
            Rect? box = null;
            if (_selected != null) box = _selected.Bounds;
            else if (_draft != null && _draft.Kind == Tool.Crop) box = _draft.Box;
            if (box == null) return;
            var r = box.Value;
            var outline = new Rectangle
            {
                Width = Math.Max(1, r.Width), Height = Math.Max(1, r.Height), StrokeThickness = 1.5 / Math.Max(0.1, _scale.ScaleX),
                StrokeDashArray = new DoubleCollection { 4, 3 },
            };
            outline.SetResourceReference(Shape.StrokeProperty, "Nc.AccentText");
            if (_draft != null && _draft.Kind == Tool.Crop)
            {
                // dim everything outside the crop
                var dim = new System.Windows.Shapes.Path { Fill = new SolidColorBrush(Color.FromArgb(0x88, 0, 0, 0)) };
                dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(0, 0, _image.PixelWidth, _image.PixelHeight)), new RectangleGeometry(r));
                _overlay.Children.Add(dim);
            }
            Canvas.SetLeft(outline, r.X); Canvas.SetTop(outline, r.Y);
            _overlay.Children.Add(outline);
        }

        private State Snapshot() => new State { Image = _image, Items = _items.Select(i => i.Clone()).ToList() };

        private void Commit(Action change)
        {
            _undo.Push(Snapshot());
            _redo.Clear();
            change();
            _dirty = true;
            Redraw();
        }

        private void Restore(State s)
        {
            bool sizeChanged = s.Image != _image;
            _image = s.Image; _items = s.Items; _selected = null;
            if (sizeChanged) LoadImage(); else Redraw();
            _dirty = true;
        }

        /// <summary>Closes without the save prompt (self-test).</summary>
        public void DiscardAndClose() { _dirty = false; _textEditor = null; Close(); }

        public void Undo() { if (_undo.Count == 0) return; _redo.Push(Snapshot()); Restore(_undo.Pop()); }
        public void Redo() { if (_redo.Count == 0) return; _undo.Push(Snapshot()); Restore(_redo.Pop()); }

        /// <summary>Adds an item through the normal undo path. Used by the self-test as well as the mouse.</summary>
        public void AddAnnotation(Annotation a) => Commit(() => { if (a.Kind == Tool.Step && a.Number == 0) a.Number = NextStep(); _items.Add(a); });

        private int NextStep() => _items.Where(i => i.Kind == Tool.Step).Select(i => i.Number).DefaultIfEmpty(0).Max() + 1;

        public void Crop(Rect r)
        {
            int x = (int)Math.Max(0, Math.Round(r.X)), y = (int)Math.Max(0, Math.Round(r.Y));
            int w = (int)Math.Min(_image.PixelWidth - x, Math.Round(r.Width)), h = (int)Math.Min(_image.PixelHeight - y, Math.Round(r.Height));
            if (w < 4 || h < 4) return;
            Commit(() =>
            {
                var cropped = new CroppedBitmap(_image, new Int32Rect(x, y, w, h));
                cropped.Freeze();
                foreach (var a in _items) a.Offset(new Vector(-x, -y));
                _image = cropped;
                _selected = null;
                LoadImage();
            });
        }

        // ---------- tools ----------

        private void SelectTool(Tool t)
        {
            CommitText();
            _tool = t;
            foreach (var kv in _toolButtons) kv.Value.IsChecked = kv.Key == t;
            if (t != Tool.Select) { _selected = null; DrawSelection(); }
            _surface.Cursor = t == Tool.Select ? Cursors.Arrow : t == Tool.Text ? Cursors.IBeam : Cursors.Cross;
        }

        private void UpdateSwatches()
        {
            foreach (var s in _swatches) s.IsChecked = (Color)s.Tag == _colour;
        }

        private void RecolourSelection()
        {
            if (_selected == null) return;
            var target = _selected;
            Commit(() => target.Colour = _colour);
        }

        private void RestrokeSelection()
        {
            if (_selected == null) return;
            var target = _selected;
            Commit(() => target.Stroke = _stroke);
        }

        private Point ImagePoint(MouseEventArgs e)
        {
            var p = e.GetPosition(_layer);
            return new Point(Math.Max(0, Math.Min(_image.PixelWidth, p.X)), Math.Max(0, Math.Min(_image.PixelHeight, p.Y)));
        }

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            CommitText();
            var p = ImagePoint(e);
            _dragStart = p;
            switch (_tool)
            {
                case Tool.Select:
                    _selected = _items.LastOrDefault(i => i.Hit(p));
                    if (_selected != null)
                    {
                        _undo.Push(Snapshot()); _redo.Clear();
                        // keep moving the live object: re-find it in the fresh list after the snapshot
                        _moveOrigin = p; _dragging = true; _surface.CaptureMouse();
                    }
                    DrawSelection();
                    break;
                case Tool.Text:
                    BeginText(p);
                    break;
                case Tool.Step:
                    AddAnnotation(new Annotation { Kind = Tool.Step, A = p, B = p, Colour = _colour, Stroke = _stroke });
                    break;
                default:
                    _draft = new Annotation { Kind = _tool, A = p, B = p, Colour = _colour, Stroke = _stroke };
                    _dragging = true; _surface.CaptureMouse();
                    break;
            }
            e.Handled = true;
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            var p = ImagePoint(e);
            if (_tool == Tool.Select && _selected != null)
            {
                _selected.Offset(p - _moveOrigin);
                _moveOrigin = p;
                _dirty = true;
                Redraw();
            }
            else if (_draft != null)
            {
                if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0) p = Constrain(_dragStart, p, _draft.Kind);
                _draft.B = p;
                Redraw();
            }
        }

        private static Point Constrain(Point a, Point b, Tool kind)
        {
            var v = b - a;
            if (kind == Tool.Arrow || kind == Tool.Line)
            {
                double angle = Math.Round(Math.Atan2(v.Y, v.X) / (Math.PI / 4)) * (Math.PI / 4);
                return a + new Vector(Math.Cos(angle), Math.Sin(angle)) * v.Length;
            }
            double side = Math.Max(Math.Abs(v.X), Math.Abs(v.Y));
            return a + new Vector(Math.Sign(v.X) * side, Math.Sign(v.Y) * side);
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            _surface.ReleaseMouseCapture();
            if (_tool == Tool.Select) { Redraw(); return; }
            var d = _draft; _draft = null;
            if (d == null) return;
            if ((d.B - d.A).Length < 3) { Redraw(); return; }
            if (d.Kind == Tool.Crop) { Crop(d.Box); return; }
            if (d.Kind != Tool.Arrow && d.Kind != Tool.Line) { var r = d.Box; d.A = r.TopLeft; d.B = r.BottomRight; }
            AddAnnotation(d);
        }

        private void BeginText(Point p)
        {
            _textEditor = new TextBox
            {
                MinWidth = 120, FontSize = Math.Max(12, _stroke * 3.5 + 10), FontWeight = FontWeights.SemiBold, AcceptsReturn = true,
                Foreground = new SolidColorBrush(_colour), Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x10, 0x18, 0x24)), Tag = p,
            };
            Canvas.SetLeft(_textEditor, p.X); Canvas.SetTop(_textEditor, p.Y);
            _layer.Children.Add(_textEditor);
            _textEditor.LostKeyboardFocus += (s, e) => CommitText();
            _textEditor.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { CommitText(); e.Handled = true; }
                else if (e.Key == Key.Escape) { _layer.Children.Remove(_textEditor); _textEditor = null; e.Handled = true; }
            };
            Dispatcher.BeginInvoke(new Action(() => { _textEditor?.Focus(); Keyboard.Focus(_textEditor); }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private void CommitText()
        {
            var box = _textEditor;
            if (box == null) return;
            _textEditor = null;
            _layer.Children.Remove(box);
            if (!string.IsNullOrWhiteSpace(box.Text))
            {
                var p = (Point)box.Tag;
                AddAnnotation(new Annotation { Kind = Tool.Text, A = p, B = p, Text = box.Text.TrimEnd(), Colour = _colour, Stroke = _stroke });
            }
            else Redraw();
        }

        private void OnKey(object sender, KeyEventArgs e)
        {
            if (_textEditor != null && _textEditor.IsKeyboardFocusWithin) return;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (ctrl && e.Key == Key.Z) { Undo(); e.Handled = true; }
            else if (ctrl && e.Key == Key.Y) { Redo(); e.Handled = true; }
            else if (ctrl && e.Key == Key.C) { CopyToClipboard(); e.Handled = true; }
            else if (ctrl && shift && e.Key == Key.S) { SaveAs(); e.Handled = true; }
            else if (ctrl && e.Key == Key.S) { Save(); e.Handled = true; }
            else if (ctrl && (e.Key == Key.D0 || e.Key == Key.NumPad0)) { SetZoom(FitZoom()); e.Handled = true; }
            else if (ctrl && (e.Key == Key.D1 || e.Key == Key.NumPad1)) { SetZoom(1); e.Handled = true; }
            else if (e.Key == Key.Delete && _selected != null) { var s = _selected; _selected = null; Commit(() => _items.Remove(_items.FirstOrDefault(i => ReferenceEquals(i, s)) ?? s)); e.Handled = true; }
            else if (e.Key == Key.Escape) { if (_selected != null) { _selected = null; DrawSelection(); } else Close(); e.Handled = true; }
            else if (!ctrl)
            {
                var map = new Dictionary<Key, Tool> { [Key.V] = Tool.Select, [Key.A] = Tool.Arrow, [Key.L] = Tool.Line, [Key.R] = Tool.Rectangle, [Key.E] = Tool.Ellipse, [Key.H] = Tool.Highlight, [Key.T] = Tool.Text, [Key.N] = Tool.Step, [Key.P] = Tool.Pixelate, [Key.C] = Tool.Crop };
                if (map.TryGetValue(e.Key, out var t)) { SelectTool(t); e.Handled = true; }
            }
        }

        // ---------- output ----------

        /// <summary>Flattens the image and markup at exact pixel size.</summary>
        public BitmapSource RenderFinal()
        {
            CommitText();
            int w = _image.PixelWidth, h = _image.PixelHeight;
            var g = new Grid { Width = w, Height = h };
            var img = new Image { Source = _image, Width = w, Height = h, Stretch = Stretch.Fill };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
            g.Children.Add(img);
            var c = new Canvas { Width = w, Height = h, ClipToBounds = true };
            foreach (var a in _items) c.Children.Add(a.Render(_image));
            g.Children.Add(c);
            g.Measure(new Size(w, h)); g.Arrange(new Rect(0, 0, w, h)); g.UpdateLayout();
            var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(g);
            rtb.Freeze();
            return rtb;
        }

        private void CopyToClipboard() => Flash(ClipboardHelper.TrySetImage(RenderFinal()) ? "Copied to clipboard" : "Clipboard busy, try again");

        private bool Save()
        {
            if (string.IsNullOrEmpty(_savedPath)) return SaveAs();
            try
            {
                ImageFiles.Write(RenderFinal(), _savedPath, _settings.JpegQuality);
                _dirty = false;
                Flash("Saved");
                return true;
            }
            catch (Exception ex) { NcDialog.Error(this, "Couldn't save the image", "NoCap couldn't write the file. Check the folder exists and isn't read-only.", ex); return false; }
        }

        private bool SaveAs()
        {
            var dlg = new SaveFileDialog
            {
                Title = "Save capture as",
                Filter = "PNG image (*.png)|*.png|JPEG image (*.jpg)|*.jpg|Bitmap (*.bmp)|*.bmp",
                FileName = _savedPath != null ? System.IO.Path.GetFileName(_savedPath) : ImageFiles.DefaultName("png"),
                InitialDirectory = _savedPath != null ? System.IO.Path.GetDirectoryName(_savedPath) : _settings.EffectiveCaptureFolder,
                AddExtension = true,
            };
            if (dlg.ShowDialog(this) != true) return false;
            _savedPath = dlg.FileName;
            UpdatePathText();
            return Save();
        }

        private void UpdatePathText()
        {
            _pathButton.Content = _savedPath ?? "Not saved yet";
            _pathButton.IsEnabled = _savedPath != null;
        }

        private System.Windows.Threading.DispatcherTimer _flashTimer;
        private void Flash(string text)
        {
            _statusText.Text = text;
            _flashTimer?.Stop();
            _flashTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            _flashTimer.Tick += (s, e) => { _statusText.Text = ""; _flashTimer.Stop(); };
            _flashTimer.Start();
        }

        private void OnClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            CommitText();
            if (_dirty)
            {
                var answer = NcDialog.Ask(this, "Save your changes?", "This capture has markup that isn't saved yet.", null, "Save", "Don't save", false, DialogKind.Confirm);
                if (answer == null || (answer == true && !Save())) { e.Cancel = true; return; }
            }
            try { _saveSettings?.Invoke(); } catch (Exception ex) { Log.Warn("Settings save after editor close failed: " + ex.Message); }
        }

        // ---------- theme ----------

        private void ToggleTheme()
        {
            var next = ThemeManager.IsDark ? ThemeManager.Light : ThemeManager.Dark;
            _settings.Theme = next;
            ThemeManager.Apply(next);
            _saveSettings?.Invoke();
        }

        private void OnThemeChanged() { UpdateThemeToggle(); ThemeManager.ApplyTitleBar(this); }

        private void UpdateThemeToggle()
        {
            if (_themeToggle == null) return;
            _themeToggle.Content = Icons.Make(ThemeManager.IsDark ? Icons.Sun : Icons.Moon);
            _themeToggle.ToolTip = ThemeManager.IsDark ? "Switch to light theme" : "Switch to dark theme";
            AutomationName(_themeToggle, (string)_themeToggle.ToolTip);
            _themeToggle.IsChecked = false;
        }

        private static Color ParseColour(string hex)
        {
            try { return (Color)ColorConverter.ConvertFromString(hex); } catch { return Color.FromRgb(0xE5, 0x39, 0x35); }
        }
    }
}
