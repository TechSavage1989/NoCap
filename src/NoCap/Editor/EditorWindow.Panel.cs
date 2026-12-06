using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using NoCap.Ui;

namespace NoCap.Editor
{
    /// <summary>The contextual properties panel (colour, fill, line, font, shadow, shape, stamps, arrange, quick styles) and the Image, Effects and Send to menus.</summary>
    internal sealed partial class EditorWindow
    {
        private static readonly string[] Fonts = { "Segoe UI", "Arial", "Calibri", "Cambria", "Consolas", "Georgia", "Tahoma", "Trebuchet MS", "Verdana", "Comic Sans MS" };
        private static readonly double[] Strokes = { 1, 2, 3, 4, 6, 8, 12, 16 };
        private static readonly double[] FontSizes = { 12, 14, 16, 18, 20, 24, 28, 32, 40, 48, 64 };
        private static readonly (string Name, string Hex)[] FillPalette =
        {
            ("White", "#FFFFFF"), ("Light yellow", "#FFF59D"), ("Light blue", "#E3F2FD"), ("Light green", "#E8F5E9"),
            ("Light red", "#FFEBEE"), ("Slate", "#263238"), ("Black", "#212121"), ("Translucent black", "#99000000"),
        };

        private const int MaxRecentColours = 10;

        private UIElement BuildPropertiesPanel()
        {
            var host = _panelHost = new Border { Width = PanelWidth, BorderThickness = new Thickness(1, 0, 0, 0) };
            host.SetResourceReference(Border.BackgroundProperty, "Nc.Panel");
            host.SetResourceReference(Border.BorderBrushProperty, "Nc.Line");
            DockPanel.SetDock(host, Dock.Right);
            _props.Margin = new Thickness(12, 10, 12, 16);
            host.Child = new ScrollViewer { Content = _props, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            return host;
        }

        // ---------- what the panel edits ----------

        /// <summary>The kinds shown: the selected items', or the current tool's.</summary>
        private List<Tool> PanelKinds => _selection.Count > 0 ? _selection.Select(a => a.Kind).Distinct().ToList() : new List<Tool> { _tool };

        private Annotation First => _selection.FirstOrDefault();

        private static bool HasColour(Tool k) => k != Tool.Blur && k != Tool.Pixelate && k != Tool.Spotlight && k != Tool.Crop && k != Tool.CutOut && k != Tool.Stamp && k != Tool.Area;
        private static bool HasStroke(Tool k) => k == Tool.Arrow || k == Tool.Line || k == Tool.Rectangle || k == Tool.Ellipse || k == Tool.Pen || k == Tool.Callout
                                                  || k == Tool.Magnify || k == Tool.Step || k == Tool.Text || k == Tool.Blur || k == Tool.Pixelate;
        private static bool HasFont(Tool k) => k == Tool.Text || k == Tool.Callout;
        private static bool HasShadow(Tool k) => new Annotation { Kind = k }.SupportsShadow && k != Tool.Select && k != Tool.Eyedropper && k != Tool.CutOut && k != Tool.Area;

        private static string ToolName(Tool t)
        {
            switch (t)
            {
                case Tool.Select: return "Select";
                case Tool.Pen: return "Freehand pen";
                case Tool.Highlight: return "Highlight";
                case Tool.Step: return "Numbered step";
                case Tool.Pixelate: return "Pixelate";
                case Tool.Spotlight: return "Spotlight";
                case Tool.Magnify: return "Magnifier";
                case Tool.Eyedropper: return "Colour picker";
                case Tool.CutOut: return "Cut out";
                case Tool.Area: return "Select area";
                default: return t.ToString();
            }
        }

        private static string StrokeLabel(Tool k) =>
            k == Tool.Blur ? "Strength" : k == Tool.Pixelate ? "Block size" : k == Tool.Step ? "Size" : k == Tool.Text || k == Tool.Callout ? "Outline / auto text size" : "Line width";

        /// <summary>Changes the selected items (one undo step) and the tool default.</summary>
        private void ApplyToSelection(Func<Annotation, bool> applies, Action<Annotation> change)
        {
            var targets = _selection.Where(applies).ToList();
            if (targets.Count == 0) return;
            Commit(() => { foreach (var a in targets) change(a); });
        }

        // ---------- panel ----------

        private void RefreshProperties()
        {
            if (_props == null || _doc == null) return;
            _props.Children.Clear();
            var kinds = PanelKinds;
            var first = First;

            string heading = _selection.Count > 1 ? _selection.Count + " items selected" : _selection.Count == 1 ? (first.IsPiece ? "Moved piece" : ToolName(first.Kind)) : ToolName(_tool);
            var h = new TextBlock { Text = heading, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 2) };
            h.SetResourceReference(TextBlock.ForegroundProperty, "Nc.Text");
            _props.Children.Add(h);
            if (_tool == Tool.Select && _selection.Count == 0) Hint("Click an item to select it, Ctrl or Shift+click to add more, or drag around several. Double-click text to edit it.");
            else if (_tool == Tool.Eyedropper) Hint("Click the image to use that colour, or pick from anywhere on the screen.");
            else if (_tool == Tool.Magnify && _selection.Count == 0) Hint("Drag out from the middle of the area to enlarge (Alt: corner to corner, Shift: round). Move the loupe, and drag its round handle or corners to change the area.");
            else if (_tool == Tool.Callout && _selection.Count == 0) Hint("Drag the bubble, type, then select it to drag the tail.");
            else if (_tool == Tool.Spotlight && _selection.Count == 0) Hint("Drag out from the middle of what matters (Alt: corner to corner, Shift: round); everything else is dimmed.");

            bool selectOnly = _tool == Tool.Select && _selection.Count == 0;
            var presetKind = PresetKind;
            if (presetKind != null) PresetsSection(presetKind.Value);
            if (selectOnly || kinds.Any(HasColour)) ColourSection(first);
            if (kinds.Any(UsesFill)) FillSection(first);
            if (kinds.Any(HasStroke)) StrokeSection(first, kinds.First(HasStroke));
            if (kinds.Any(HasFont)) FontSection(first);
            if (kinds.Any(HasShadow)) ShadowSection(first);
            if (kinds.Contains(Tool.Callout)) ShapeSection(first, Tool.Callout);
            else if (kinds.Contains(Tool.Spotlight) || kinds.Contains(Tool.Magnify)) ShapeSection(first, kinds.Contains(Tool.Magnify) ? Tool.Magnify : Tool.Spotlight);
            if (kinds.Contains(Tool.Magnify)) { ModeSection(first); ZoomSection(first); }
            if (presetKind != null) AmountSection(first, presetKind.Value);
            if (kinds.Any(IsEffectArea)) BorderSection();
            if (kinds.Contains(Tool.Stamp) && !(_selection.Count > 0 && _selection.All(a => a.IsPiece))) StampSection(first);
            if (_tool == Tool.Area && _selection.Count == 0) AreaSection();
            if (_tool == Tool.CutOut) CutOutSection();
            if (_tool == Tool.Crop) CropSection();
            if (_selection.Count > 0) ArrangeSection();
            // quick styles restyle a mix of kinds at once; a single kind uses its presets above
            if (kinds.Count > 1 && !kinds.All(k => k == Tool.Crop || k == Tool.CutOut || k == Tool.Eyedropper || k == Tool.Area)) StylesSection();
            InsertSection();
        }

        private void Hint(string text)
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 2, 0, 4) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Nc.TextMuted");
            _props.Children.Add(t);
        }

        private Panel Section(string title)
        {
            var t = new TextBlock { Text = title, FontSize = 12, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 14, 0, 6) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Nc.TextMuted");
            _props.Children.Add(t);
            var wrap = new WrapPanel();
            _props.Children.Add(wrap);
            return wrap;
        }

        private ToggleButton Swatch(Color c, string name, bool selected, Action click, bool none = false)
        {
            var chip = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x88, 0x80, 0x80, 0x80)) };
            if (none)
            {
                chip.Background = Brushes.Transparent;
                chip.Child = new System.Windows.Shapes.Line { X1 = 3, Y1 = 15, X2 = 15, Y2 = 3, Stroke = new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35)), StrokeThickness = 1.5 };
            }
            else chip.Background = new SolidColorBrush(c);
            var b = new ToggleButton { Style = (Style)Application.Current.Resources["Nc.Tool"], Content = chip, Padding = new Thickness(3), MinWidth = 28, MinHeight = 28, Margin = new Thickness(0, 0, 2, 2), ToolTip = name, IsChecked = selected };
            AutomationName(b, name);
            b.Click += (s, e) => click();
            return b;
        }

        private Button SmallButton(string text, string icon, string tip, Action click)
        {
            var b = new Button { Content = icon != null ? (object)Icons.WithText(icon, text) : text, ToolTip = tip, Margin = new Thickness(0, 0, 6, 6), MinHeight = 28, Padding = new Thickness(8, 0, 8, 0) };
            AutomationName(b, tip ?? text);
            b.Click += (s, e) => click();
            return b;
        }

        private Button SquareButton(string icon, string tip, Action click)
        {
            var b = new Button { Content = Icons.Make(icon), ToolTip = tip, MinWidth = 32, MinHeight = 30, Padding = new Thickness(4, 0, 4, 0), Margin = new Thickness(0, 0, 4, 4) };
            AutomationName(b, tip);
            b.Click += (s, e) => click();
            return b;
        }

        private void ColourSection(Annotation first)
        {
            var current = first != null && HasColour(first.Kind) ? first.Colour : _colour;
            var p = Section("Colour");
            foreach (var (name, hex) in Palette)
            {
                var c = ImageOps.ParseColour(hex, Colors.Red);
                p.Children.Add(Swatch(c, name, c == current, () => SetColour(c)));
            }
            var recent = (_settings.EditorRecentColors ?? new List<string>()).Select(x => ImageOps.ParseColour(x, Colors.Transparent))
                .Where(c => c.A > 0 && !Palette.Any(pp => ImageOps.ParseColour(pp.Hex, Colors.Red) == c)).Take(MaxRecentColours).ToList();
            if (recent.Count > 0)
            {
                var r = Section("Recent colours");
                foreach (var c in recent) r.Children.Add(Swatch(c, "Recent colour " + ImageOps.Hex(c), c == current, () => SetColour(c)));
            }
            foreach (var c in (_settings.EditorSavedColours ?? new List<string>()).Select(x => ImageOps.ParseColour(x, Colors.Transparent)).Where(c => c.A > 0).Take(12))
                p.Children.Add(Swatch(c, "Saved colour " + ImageOps.Hex(c), c == current, () => SetColour(c)));
            Button more = null;
            more = new Button { Content = Icons.Make(EditorIcons.Plus), ToolTip = "More colours: colour square, opacity, hex and RGB, saved colours", Padding = new Thickness(3), MinWidth = 28, MinHeight = 28, Margin = new Thickness(0, 0, 2, 2) };
            AutomationName(more, "More colours");
            more.Click += (s, e) => OpenColourPicker(more, current);
            p.Children.Add(more);
            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 0) };
            var screen = new Button { Content = Icons.Make(EditorIcons.Screen), ToolTip = "Pick a colour from anywhere on the screen", MinWidth = 32, Margin = new Thickness(4, 0, 0, 0) };
            AutomationName(screen, "Pick a colour from the screen");
            screen.Click += (s, e) => PickFromScreen();
            var dropper = new ToggleButton { Style = (Style)Application.Current.Resources["Nc.Tool"], Content = Icons.Make(EditorIcons.Eyedropper), ToolTip = "Pick a colour from the image (I)", IsChecked = _tool == Tool.Eyedropper, Margin = new Thickness(4, 0, 0, 0) };
            AutomationName(dropper, "Pick a colour from the image");
            dropper.Click += (s, e) => SelectTool(Tool.Eyedropper);
            DockPanel.SetDock(screen, Dock.Right); DockPanel.SetDock(dropper, Dock.Right);
            row.Children.Add(screen); row.Children.Add(dropper);
            var hexBox = new TextBox { Text = ImageOps.Hex(current), ToolTip = "Colour as #RRGGBB", VerticalContentAlignment = VerticalAlignment.Center, FontFamily = (FontFamily)Application.Current.Resources["CodeFont"] };
            AutomationName(hexBox, "Colour code");
            void ApplyHex()
            {
                var c = ImageOps.ParseColour(hexBox.Text, Colors.Transparent);
                if (c.A > 0 && c != current) SetColour(c);
            }
            hexBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) { ApplyHex(); e.Handled = true; } };
            hexBox.LostKeyboardFocus += (s, e) => ApplyHex();
            row.Children.Add(hexBox);
            _props.Children.Add(row);
        }

        private Dictionary<Annotation, Color> _colourPreview;

        /// <summary>The full colour picker: changes show on the selection live, and only a finished pick becomes an undo step.</summary>
        internal void OpenColourPicker(FrameworkElement anchor, Color current)
        {
            if (_settings.EditorSavedColours == null) _settings.EditorSavedColours = new List<string>();
            ColourPickerPopup.Show(anchor, current, _settings.EditorSavedColours, () => _saveSettings?.Invoke(),
                c =>
                {
                    if (_colourPreview == null) _colourPreview = _selection.Where(a => HasColour(a.Kind)).ToDictionary(a => a, a => a.Colour);
                    foreach (var a in _colourPreview.Keys) a.Colour = c;
                    Redraw();
                },
                c => { EndColourPreview(); SetColour(c, refresh: false); },
                () => { EndColourPreview(); Redraw(); RefreshProperties(); });
        }

        private void EndColourPreview()
        {
            if (_colourPreview == null) return;
            foreach (var kv in _colourPreview) kv.Key.Colour = kv.Value;
            _colourPreview = null;
        }

        /// <summary>Sets the current colour (and the selected items' colour) and remembers it in the recent row.</summary>
        public void SetColour(Color c) => SetColour(c, true);

        private void SetColour(Color c, bool refresh)
        {
            _colour = c;
            _settings.EditorColor = ImageOps.Hex(c);
            var list = _settings.EditorRecentColors ?? new List<string>();
            list.RemoveAll(x => string.Equals(x, ImageOps.Hex(c), StringComparison.OrdinalIgnoreCase));
            list.Insert(0, ImageOps.Hex(c));
            if (list.Count > MaxRecentColours) list.RemoveRange(MaxRecentColours, list.Count - MaxRecentColours);
            _settings.EditorRecentColors = list;
            SaveToolStyle();
            ApplyToSelection(a => HasColour(a.Kind), a => a.Colour = c);
            if (refresh) RefreshProperties(); else Redraw();
        }

        private void FillSection(Annotation first)
        {
            var current = first != null && UsesFill(first.Kind) ? first.Fill : _fill;
            var p = Section("Fill");
            p.Children.Add(Swatch(Colors.Transparent, "No fill", current.A == 0, () => SetFill(Colors.Transparent), none: true));
            foreach (var (name, hex) in FillPalette)
            {
                var c = ImageOps.ParseColour(hex, Colors.White);
                p.Children.Add(Swatch(c, name, c == current, () => SetFill(c)));
            }
            if (_colour.A > 0 && !FillPalette.Any(f => ImageOps.ParseColour(f.Hex, Colors.White) == _colour))
                p.Children.Add(Swatch(_colour, "Current colour", _colour == current, () => SetFill(_colour)));
        }

        public void SetFill(Color c)
        {
            _fill = c;
            _settings.EditorFill = c.A == 0 ? "" : ImageOps.Hex(c);
            SaveToolStyle();
            ApplyToSelection(a => UsesFill(a.Kind), a => a.Fill = c);
            RefreshProperties();
        }

        private void StrokeSection(Annotation first, Tool kind)
        {
            var current = first != null && HasStroke(first.Kind) ? first.Stroke : _stroke;
            var p = Section(StrokeLabel(first?.Kind ?? kind));
            var combo = new ComboBox { Width = 120 };
            foreach (var w in Strokes) combo.Items.Add(new ComboBoxItem { Content = w + " px", Tag = w });
            combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().OrderBy(i => Math.Abs((double)i.Tag - current)).First();
            AutomationName(combo, StrokeLabel(first?.Kind ?? kind));
            combo.SelectionChanged += (s, e) => SetStroke((double)((ComboBoxItem)combo.SelectedItem).Tag);
            p.Children.Add(combo);
        }

        public void SetStroke(double w)
        {
            _stroke = w;
            _settings.EditorStroke = w;
            SaveToolStyle();
            ApplyToSelection(a => HasStroke(a.Kind), a => a.Stroke = w);
            RefreshPresetHighlight();
        }

        private void FontSection(Annotation first)
        {
            var currentFont = first != null && HasFont(first.Kind) ? (string.IsNullOrWhiteSpace(first.Font) ? "Segoe UI" : first.Font) : _font;
            var currentSize = first != null && HasFont(first.Kind) ? first.FontPx : _fontPx;
            var p = Section("Font");
            var family = new ComboBox { Width = 140, Margin = new Thickness(0, 0, 6, 0) };
            foreach (var f in Fonts.Concat(new[] { currentFont }).Distinct()) family.Items.Add(new ComboBoxItem { Content = f, FontFamily = new FontFamily(f), Tag = f });
            family.SelectedItem = family.Items.Cast<ComboBoxItem>().First(i => (string)i.Tag == currentFont);
            AutomationName(family, "Font");
            family.SelectionChanged += (s, e) => SetFont((string)((ComboBoxItem)family.SelectedItem).Tag, null);
            var size = new ComboBox { Width = 62 };
            size.Items.Add(new ComboBoxItem { Content = "Auto", Tag = 0.0, ToolTip = "Follows the line width" });
            foreach (var f in FontSizes) size.Items.Add(new ComboBoxItem { Content = f.ToString(CultureInfo.CurrentCulture), Tag = f });
            size.SelectedItem = size.Items.Cast<ComboBoxItem>().OrderBy(i => Math.Abs((double)i.Tag - currentSize)).First();
            AutomationName(size, "Font size");
            size.SelectionChanged += (s, e) => SetFont(null, (double)((ComboBoxItem)size.SelectedItem).Tag);
            p.Children.Add(family); p.Children.Add(size);
        }

        public void SetFont(string family, double? size)
        {
            if (family != null) { _font = family; _settings.EditorFont = family; }
            if (size != null) { _fontPx = size.Value; _settings.EditorFontSize = size.Value; }
            SaveToolStyle();
            RefreshPresetHighlight();
            ApplyToSelection(a => HasFont(a.Kind), a => { if (family != null) a.Font = family; if (size != null) a.FontPx = size.Value; });
        }

        /// <summary>The editor-only dashed border round effect areas (one setting for all of them, off by default).</summary>
        private void BorderSection()
        {
            var c = new CheckBox { Content = "Show border in the editor", IsChecked = _settings.EditorEffectOutlines, Margin = new Thickness(0, 12, 0, 0),
                ToolTip = "A dashed line round blur, pixelate, spotlight and highlight areas so you can see them. Never saved or copied." };
            AutomationName(c, "Show border in the editor");
            c.Click += (s, e) => SetEffectBorders(c.IsChecked == true);
            _props.Children.Add(c);
        }

        /// <summary>True when the tool panel shows a check box with this text (for tests).</summary>
        internal bool HasPanelCheck(string text) => _props != null && _props.Children.OfType<CheckBox>().Any(c => c.Content as string == text);

        public void SetEffectBorders(bool on)
        {
            _settings.EditorEffectOutlines = on;
            _saveSettings?.Invoke();
            DrawSelection();
        }

        private void ShadowSection(Annotation first)
        {
            var current = first != null && first.SupportsShadow ? first.Shadow : _shadow;
            var c = new CheckBox { Content = "Drop shadow", IsChecked = current, Margin = new Thickness(0, 12, 0, 0) };
            AutomationName(c, "Drop shadow");
            c.Click += (s, e) => SetShadow(c.IsChecked == true);
            _props.Children.Add(c);
        }

        public void SetShadow(bool on)
        {
            _shadow = on;
            _settings.EditorShadow = on;
            SaveToolStyle();
            ApplyToSelection(a => a.SupportsShadow, a => a.Shadow = on);
            RefreshPresetHighlight();
        }

        private void ShapeSection(Annotation first, Tool kind)
        {
            var current = first != null && (first.Kind == Tool.Callout || first.Kind == Tool.Spotlight || first.Kind == Tool.Magnify) ? first.Shape : kind == Tool.Callout ? _calloutShape : _focusShape;
            var p = Section("Shape");
            foreach (var o in ShapesFor(kind))
            {
                var b = new ToggleButton { Style = (Style)Application.Current.Resources["Nc.Tool"], Content = Icons.WithText(ShapeIcon(o, kind), ShapeLabel(o, kind)), IsChecked = o == current, Margin = new Thickness(0, 0, 4, 4) };
                AutomationName(b, o + " shape");
                var shape = o;
                b.Click += (s, e) => SetShape(kind, shape);
                p.Children.Add(b);
            }
        }

        private void ZoomSection(Annotation first)
        {
            var current = first != null && first.Kind == Tool.Magnify ? first.Zoom : _magnifyZoom;
            var p = Section("Zoom");
            foreach (var z in new[] { 1.5, 2, 3, 4 })
            {
                var b = new ToggleButton { Style = (Style)Application.Current.Resources["Nc.Tool"], Content = z.ToString(CultureInfo.CurrentCulture) + "×", IsChecked = Math.Abs(z - current) < 0.05, Margin = new Thickness(0, 0, 4, 4) };
                AutomationName(b, "Zoom " + z);
                var zoom = z;
                b.Click += (s, e) => SetMagnifyZoom(zoom);
                p.Children.Add(b);
            }
        }

        private void StampSection(Annotation first)
        {
            string currentId = first != null && first.Kind == Tool.Stamp ? first.StampId : _stampId;
            var p = Section("Stamps");
            foreach (var (id, name) in Stamps.BuiltIn) p.Children.Add(StampButton(id, name, null, id == currentId));
            var user = Stamps.UserStamps();
            if (user.Count > 0)
            {
                var u = Section("Your stamps");
                foreach (var s in user) u.Children.Add(StampButton(s.Id, s.Name, s.Data, s.Id == currentId));
            }
            var more = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            more.Children.Add(SmallButton("Your stamps folder", Icons.Folder, "Put PNG files in this folder to use them as stamps", OpenStampsFolder));
            _props.Children.Add(more);
        }

        private ToggleButton StampButton(string id, string name, byte[] data, bool selected)
        {
            var img = new Image { Source = Stamps.Get(id, data), Width = 26, Height = 26, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            var b = new ToggleButton { Style = (Style)Application.Current.Resources["Nc.Tool"], Content = img, Padding = new Thickness(3), Margin = new Thickness(0, 0, 2, 2), ToolTip = name, IsChecked = selected };
            AutomationName(b, name + " stamp");
            b.Click += (s, e) =>
            {
                _stampId = id; _stampData = data;
                ApplyToSelection(a => a.Kind == Tool.Stamp, a => { a.StampId = id; a.StampData = data; });
                if (_tool != Tool.Stamp && _selection.Count == 0) SelectTool(Tool.Stamp); else RefreshProperties();
            };
            return b;
        }

        private void OpenStampsFolder()
        {
            try
            {
                Directory.CreateDirectory(Stamps.Folder);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + Stamps.Folder + "\"") { UseShellExecute = true });
            }
            catch (Exception ex) { NcDialog.Error(this, "Couldn't open the stamps folder", Stamps.Folder, ex); }
        }

        private void CutOutSection()
        {
            var p = Section("Strip to remove");
            foreach (var horizontal in new[] { true, false })
            {
                var b = new ToggleButton { Style = (Style)Application.Current.Resources["Nc.Tool"], Content = horizontal ? "Across" : "Down", ToolTip = horizontal ? "Remove a horizontal band (drag up or down)" : "Remove a vertical band (drag left or right)", IsChecked = _cutHorizontal == horizontal, Margin = new Thickness(0, 0, 4, 4) };
                AutomationName(b, (string)b.ToolTip);
                bool h = horizontal;
                b.Click += (s, e) => { _cutHorizontal = h; RefreshProperties(); };
                p.Children.Add(b);
            }
            var current = Seam;
            var seam = Section("Seam");
            foreach (SeamStyle st in Enum.GetValues(typeof(SeamStyle)))
            {
                var b = new ToggleButton { Style = (Style)Application.Current.Resources["Nc.Tool"], Content = st.ToString(), IsChecked = current.Style == st, Margin = new Thickness(0, 0, 4, 4) };
                AutomationName(b, st + " seam");
                var style = st;
                b.Click += (s, e) => SetSeam(o => o.EditorSeamStyle = style.ToString());
                seam.Children.Add(b);
            }
            if (current.Style != SeamStyle.Straight)
            {
                SeamCombo(Section("Edge depth"), "Edge depth", new[] { 3, 5, 7, 10, 14, 20, 30, 40 }, current.Depth, v => v + " px", v => SetSeam(o => o.EditorSeamDepth = v));
                var sizes = current.Style == SeamStyle.Wave ? new[] { 16, 24, 36, 54, 80, 120, 200 } : new[] { 12, 24, 36, 54, 80, 120 };
                SeamCombo(Section(current.Style == SeamStyle.Wave ? "Wave length" : "Tear size"), current.Style == SeamStyle.Wave ? "Wave length" : "Tear size",
                    sizes, current.Size, v => v + " px", v => SetSeam(o => o.EditorSeamSize = v));
            }
            var line = new CheckBox { Content = "Draw a line along the join", IsChecked = current.Line, Margin = new Thickness(0, 12, 0, 0) };
            AutomationName(line, "Draw a line along the join");
            line.Click += (s, e) => SetSeam(o => o.EditorSeamLine = line.IsChecked == true);
            _props.Children.Add(line);
            if (current.Line)
            {
                var colours = Section("Line colour");
                colours.Children.Add(Swatch(SeamOptions.ShadeLine, "Shade (darkens the join)", current.LineColour == SeamOptions.ShadeLine, () => SetSeam(o => o.EditorSeamLineColour = ImageOps.Hex(SeamOptions.ShadeLine))));
                foreach (var (name, hex) in Palette)
                {
                    var c = ImageOps.ParseColour(hex, Colors.Black);
                    colours.Children.Add(Swatch(c, name + " line", c == current.LineColour, () => SetSeam(o => o.EditorSeamLineColour = ImageOps.Hex(c))));
                }
                SeamCombo(Section("Line width"), "Seam line width", new[] { 1, 2, 3, 4, 6, 8 }, current.LineWidth, v => v + " px", v => SetSeam(o => o.EditorSeamLineWidth = v));
            }
            Hint("Drag across the part to remove. The two sides are joined.");
        }

        private void SeamCombo(Panel host, string name, int[] values, int current, Func<int, string> label, Action<int> set)
        {
            var combo = new ComboBox { Width = 120 };
            foreach (var v in values) combo.Items.Add(new ComboBoxItem { Content = label(v), Tag = v });
            combo.SelectedItem = combo.Items.Cast<ComboBoxItem>().OrderBy(i => Math.Abs((int)i.Tag - current)).First();
            AutomationName(combo, name);
            combo.SelectionChanged += (s, e) => { if (combo.SelectedItem is ComboBoxItem i) set((int)i.Tag); };
            host.Children.Add(combo);
        }

        /// <summary>Changes a cut out seam setting, saves it, and shows the matching controls.</summary>
        internal void SetSeam(Action<AppSettings> change)
        {
            change(_settings);
            _saveSettings?.Invoke();
            Dispatcher.BeginInvoke(new Action(RefreshProperties));
        }

        private void CropSection()
        {
            var p = Section("Crop");
            p.Children.Add(SmallButton("Trim plain borders", null, "Remove plain borders around the image", () => AutoCrop()));
            Hint("Drag the area to keep.");
        }

        private void ArrangeSection()
        {
            var p = Section("Arrange");
            p.Children.Add(SquareButton(EditorIcons.Duplicate, "Duplicate (Ctrl+D)", DuplicateSelection));
            p.Children.Add(SquareButton(EditorIcons.Delete, "Delete (Del)", DeleteSelection));
            p.Children.Add(SquareButton(EditorIcons.Front, "Bring to front", BringToFront));
            p.Children.Add(SquareButton(EditorIcons.Back, "Send to back", SendToBack));
            if (_selection.Count >= 2)
            {
                var a = Section("Align");
                a.Children.Add(SquareButton(EditorIcons.AlignLeft, "Align left edges", () => Align(AlignMode.Left)));
                a.Children.Add(SquareButton(EditorIcons.AlignCentre, "Align centres", () => Align(AlignMode.Centre)));
                a.Children.Add(SquareButton(EditorIcons.AlignRight, "Align right edges", () => Align(AlignMode.Right)));
                a.Children.Add(SquareButton(EditorIcons.AlignTop, "Align top edges", () => Align(AlignMode.Top)));
                a.Children.Add(SquareButton(EditorIcons.AlignMiddle, "Align middles", () => Align(AlignMode.Middle)));
                a.Children.Add(SquareButton(EditorIcons.AlignBottom, "Align bottom edges", () => Align(AlignMode.Bottom)));
                if (_selection.Count >= 3)
                {
                    a.Children.Add(SquareButton(EditorIcons.DistributeH, "Space evenly across", () => Distribute(true)));
                    a.Children.Add(SquareButton(EditorIcons.DistributeV, "Space evenly down", () => Distribute(false)));
                }
            }
            Hint("Arrow keys nudge by 1 px, Shift+arrow by 10.");
        }

        // ---------- quick styles ----------

        public IEnumerable<QuickStyle> AllStyles => QuickStyle.BuiltInStyles.Concat(_settings.EditorStyles ?? new List<QuickStyle>());

        /// <summary>The look of the single selected item, or the tool defaults.</summary>
        public QuickStyle CurrentStyle(string name)
        {
            var a = _selection.Count == 1 ? _selection[0] : null;
            return a != null
                ? new QuickStyle { Name = name, Colour = ImageOps.Hex(a.Colour), Stroke = a.Stroke, Fill = a.HasFill ? ImageOps.Hex(a.Fill) : "", Font = a.Font ?? "", FontSize = a.FontPx, Shadow = a.Shadow }
                : new QuickStyle { Name = name, Colour = ImageOps.Hex(_colour), Stroke = _stroke, Fill = _fill.A > 0 ? ImageOps.Hex(_fill) : "", Font = _font, FontSize = _fontPx, Shadow = _shadow };
        }

        /// <summary>Saves the current look under a name (replacing one with the same name) in settings.</summary>
        public QuickStyle SaveQuickStyle(string name)
        {
            name = (name ?? "").Trim();
            if (name.Length == 0) return null;
            var style = CurrentStyle(name);
            var list = _settings.EditorStyles ?? new List<QuickStyle>();
            list.RemoveAll(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            list.Add(style);
            _settings.EditorStyles = list;
            _saveSettings?.Invoke();
            RefreshProperties();
            return style;
        }

        public void RemoveQuickStyle(string name)
        {
            _settings.EditorStyles?.RemoveAll(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            _saveSettings?.Invoke();
            RefreshProperties();
        }

        /// <summary>Applies a style to the selected items (one undo step), and makes it the default for new items.</summary>
        public void ApplyQuickStyle(QuickStyle s)
        {
            if (s == null) return;
            var colour = ImageOps.ParseColour(s.Colour, _colour);
            var fill = ImageOps.ParseColour(s.Fill, Colors.Transparent);
            _colour = colour; _settings.EditorColor = ImageOps.Hex(colour);
            if (s.Stroke > 0) { _stroke = s.Stroke; _settings.EditorStroke = s.Stroke; }
            _fill = fill; _settings.EditorFill = fill.A > 0 ? ImageOps.Hex(fill) : "";
            _font = string.IsNullOrWhiteSpace(s.Font) ? "Segoe UI" : s.Font; _settings.EditorFont = _font;
            _fontPx = Math.Max(0, s.FontSize); _settings.EditorFontSize = _fontPx;
            _shadow = s.Shadow; _settings.EditorShadow = s.Shadow;
            ApplyToSelection(a => true, a =>
            {
                if (HasColour(a.Kind)) a.Colour = colour;
                if (HasStroke(a.Kind) && s.Stroke > 0 && a.Kind != Tool.Blur && a.Kind != Tool.Pixelate) a.Stroke = s.Stroke;
                if (UsesFill(a.Kind)) a.Fill = fill;
                if (HasFont(a.Kind)) { a.Font = s.Font ?? ""; a.FontPx = Math.Max(0, s.FontSize); }
                if (a.SupportsShadow) a.Shadow = s.Shadow;
            });
            RefreshProperties();
        }

        private void StylesSection()
        {
            var p = Section("Quick styles");
            foreach (var s in AllStyles)
            {
                var style = s;
                var colour = ImageOps.ParseColour(s.Colour, Colors.Red);
                var fill = ImageOps.ParseColour(s.Fill, Colors.Transparent);
                var sample = new Border
                {
                    Width = 30, Height = 20, CornerRadius = new CornerRadius(4), BorderThickness = new Thickness(Math.Max(1, Math.Min(4, s.Stroke / 1.5))),
                    BorderBrush = new SolidColorBrush(colour), Background = fill.A > 0 ? new SolidColorBrush(fill) : Brushes.Transparent,
                    Child = new TextBlock { Text = "Aa", FontSize = 10, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(colour), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
                };
                if (s.Shadow) sample.Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 4, ShadowDepth = 1.5, Opacity = 0.45 };
                var b = new Button { Content = sample, Padding = new Thickness(4), Margin = new Thickness(0, 0, 4, 4), MinWidth = 0, ToolTip = s.Name + (s.BuiltIn ? "" : "\nRight-click to remove"), Template = PopupMenu.FlatTemplate() };
                AutomationName(b, "Quick style " + s.Name);
                b.Click += (o, e) => ApplyQuickStyle(style);
                if (!s.BuiltIn) b.MouseRightButtonUp += (o, e) => { RemoveQuickStyle(style.Name); e.Handled = true; };
                p.Children.Add(b);
            }
            var save = new WrapPanel();
            save.Children.Add(SmallButton("Save current style", EditorIcons.Styles, "Save the current colour, line, fill, font and shadow as a quick style", PromptSaveStyle));
            _props.Children.Add(save);
        }

        private void PromptSaveStyle()
        {
            var d = new OptionsDialog(this, "Save quick style", "Save", "Saves the colour, line width, fill, font and shadow" + (_selection.Count == 1 ? " of the selected item." : " you're using now."));
            var name = d.AddText("Name", "My style " + ((_settings.EditorStyles?.Count ?? 0) + 1));
            d.Validate = () => !string.IsNullOrWhiteSpace(name.Text);
            if (d.ShowDialog() == true) { SaveQuickStyle(name.Text); Flash("Style saved"); }
        }

        // ---------- insert ----------

        private void InsertSection()
        {
            var p = Section("Insert");
            p.Children.Add(SmallButton("Capture info", EditorIcons.Clock, "Insert a text block with the date, time, app and window title", () => InsertCaptureInfo()));
        }

        /// <summary>The capture-info text: date and time, app, window title and address when known.</summary>
        public string CaptureInfoText()
        {
            var i = Info;
            var lines = new List<string>();
            DateTime when = i?.Time ?? DateTime.Now;
            if (i == null)
            {
                var p = _doc.SavedPath ?? _doc.ProjectPath;
                if (p != null && File.Exists(p)) when = File.GetLastWriteTime(p);
            }
            lines.Add(when.ToString("f", CultureInfo.CurrentCulture));
            if (!string.IsNullOrWhiteSpace(i?.AppName)) lines.Add(i.AppName);
            if (!string.IsNullOrWhiteSpace(i?.WindowTitle)) lines.Add(i.WindowTitle);
            else if (i == null && !string.IsNullOrWhiteSpace(_doc.Title)) lines.Add(_doc.Title);
            if (!string.IsNullOrWhiteSpace(i?.Url)) lines.Add(i.Url);
            return string.Join("\n", lines);
        }

        /// <summary>Adds the capture-info text block at the bottom left (styled with the current colours; movable and editable).</summary>
        public Annotation InsertCaptureInfo()
        {
            var a = new Annotation
            {
                Kind = Tool.Text, Text = CaptureInfoText(), Colour = _fill.A > 0 ? _colour : Colors.White, Stroke = _stroke,
                Fill = _fill.A > 0 ? _fill : Color.FromArgb(0xD9, 0x26, 0x32, 0x38), Font = _font, FontPx = _fontPx > 0 ? _fontPx : 13, Shadow = _shadow,
            };
            var b = a.Bounds;
            a.A = new Point(12, Math.Max(0, _doc.Image.PixelHeight - b.Height - 12));
            a.B = a.A;
            AddAnnotation(a);
            if (_tool != Tool.Select) SelectTool(Tool.Select);
            SetSelection(new[] { a });
            return a;
        }

        // ---------- colour from screen ----------

        private void PickFromScreen()
        {
            var c = ScreenColorPicker.Pick(this);
            if (c != null) { SetColour(c.Value); Flash("Colour " + ImageOps.Hex(c.Value)); }
        }

        // ---------- menus ----------

        private void ShowImageMenu(UIElement anchor)
        {
            var m = new PopupMenu(anchor);
            m.Item("Resize image…", PromptResize, null);
            m.Separator();
            m.Item("Rotate left", () => Rotate(false));
            m.Item("Rotate right", () => Rotate(true));
            m.Item("Flip horizontal", () => Flip(true));
            m.Item("Flip vertical", () => Flip(false));
            m.Separator();
            m.Item("Trim plain borders", () => AutoCrop());
            m.Item("Crop", () => SelectTool(Tool.Crop), Icons.Crop, "C");
            m.Item("Cut out a strip", () => SelectTool(Tool.CutOut), EditorIcons.CutOut, "U");
            m.Show();
        }

        private void ShowEffectsMenu(UIElement anchor)
        {
            var m = new PopupMenu(anchor);
            m.Item("Border…", PromptBorder);
            m.Item("Drop shadow…", PromptShadow);
            m.Item("Torn edges…", PromptTorn);
            m.Show();
        }

        private void PromptResize()
        {
            int w0 = _doc.Image.PixelWidth, h0 = _doc.Image.PixelHeight;
            var d = new OptionsDialog(this, "Resize image", "Resize", "Now " + w0 + " × " + h0 + " px. Markup is scaled with the image.");
            var mode = d.AddChoice("Resize by", new[] { "Percentage", "Pixels" }, 0, 140);
            var percent = d.AddText("Percentage", "50", 80, "%");
            var width = d.AddText("Width", w0.ToString(CultureInfo.InvariantCulture), 80, "px");
            var height = d.AddText("Height", h0.ToString(CultureInfo.InvariantCulture), 80, "px");
            var keep = d.AddCheck("Keep the aspect ratio", true);
            bool syncing = false;
            void Sync(TextBox from)
            {
                if (syncing) return;
                syncing = true;
                if (from == percent && double.TryParse(percent.Text.Trim().TrimEnd('%'), out var pc) && pc > 0)
                {
                    width.Text = Math.Max(1, (int)Math.Round(w0 * pc / 100)).ToString(CultureInfo.InvariantCulture);
                    height.Text = Math.Max(1, (int)Math.Round(h0 * pc / 100)).ToString(CultureInfo.InvariantCulture);
                }
                else if (keep.IsChecked == true && from == width && int.TryParse(width.Text.Trim(), out var w) && w > 0)
                    height.Text = Math.Max(1, (int)Math.Round((double)w * h0 / w0)).ToString(CultureInfo.InvariantCulture);
                else if (keep.IsChecked == true && from == height && int.TryParse(height.Text.Trim(), out var hh) && hh > 0)
                    width.Text = Math.Max(1, (int)Math.Round((double)hh * w0 / h0)).ToString(CultureInfo.InvariantCulture);
                syncing = false;
            }
            percent.TextChanged += (s, e) => Sync(percent);
            width.TextChanged += (s, e) => Sync(width);
            height.TextChanged += (s, e) => Sync(height);
            void ShowMode()
            {
                bool pct = mode.SelectedIndex == 0;
                ((FrameworkElement)((FrameworkElement)percent.Parent).Parent).Visibility = pct ? Visibility.Visible : Visibility.Collapsed;
                width.IsEnabled = height.IsEnabled = keep.IsEnabled = !pct;
            }
            mode.SelectionChanged += (s, e) => ShowMode();
            ShowMode();
            Sync(percent);
            int nw = 0, nh = 0;
            d.Validate = () => OptionsDialog.TryInt(width, 1, 20000, out nw) && OptionsDialog.TryInt(height, 1, 20000, out nh);
            if (d.ShowDialog() == true) ResizeImage(nw, nh);
        }

        private void PromptBorder()
        {
            var d = new OptionsDialog(this, "Border", "Add border", "A solid border around the whole image.");
            var width = d.AddText("Width", "8", 80, "px");
            var colour = d.AddText("Colour", ImageOps.Hex(_colour), 120);
            int w = 0; Color c = _colour;
            d.Validate = () =>
            {
                c = ImageOps.ParseColour(colour.Text, Colors.Transparent);
                if (c.A == 0) { colour.Focus(); colour.SelectAll(); return false; }
                return OptionsDialog.TryInt(width, 1, 400, out w);
            };
            if (d.ShowDialog() == true) ApplyBorder(c, w);
        }

        private void PromptShadow()
        {
            var d = new OptionsDialog(this, "Drop shadow", "Add shadow", "A soft shadow below and to the right. The image gets a transparent margin (PNG keeps it).");
            var offset = d.AddText("Offset", "8", 80, "px");
            var blur = d.AddText("Softness", "14", 80, "px");
            var strength = d.AddChoice("Strength", new[] { "Light", "Medium", "Strong" }, 1, 120);
            int o = 0, b = 0;
            d.Validate = () => OptionsDialog.TryInt(offset, 0, 200, out o) && OptionsDialog.TryInt(blur, 0, 200, out b);
            if (d.ShowDialog() == true) ApplyShadow(o, b, strength.SelectedIndex == 0 ? 0.3 : strength.SelectedIndex == 1 ? 0.5 : 0.75);
        }

        private void PromptTorn()
        {
            var d = new OptionsDialog(this, "Torn edges", "Tear", "Makes the chosen edges look torn. Torn parts are transparent (PNG keeps them).");
            var top = d.AddCheck("Top", false);
            var bottom = d.AddCheck("Bottom", true);
            var left = d.AddCheck("Left", false);
            var right = d.AddCheck("Right", false);
            if (d.ShowDialog() != true) return;
            var sides = (top.IsChecked == true ? Sides.Top : 0) | (bottom.IsChecked == true ? Sides.Bottom : 0) | (left.IsChecked == true ? Sides.Left : 0) | (right.IsChecked == true ? Sides.Right : 0);
            ApplyTornEdges(sides);
        }

        private void ShowSendTo(UIElement anchor)
        {
            var m = new PopupMenu(anchor);
            var actions = NoCap.Library.CaptureFiles.SendToActions(); // the same list the recent strip and library menus show
            if (actions.Count == 0) m.Note("Nothing to send to yet.");
            foreach (var group in actions.GroupBy(a => a.Group ?? ""))
            {
                if (group.Key.Length > 0) m.Header(group.Key);
                foreach (var a in group)
                {
                    var action = a;
                    System.Windows.Media.ImageSource image = null;
                    try { image = a.Image?.Invoke(); } catch (Exception ex) { Log.Warn("Send to icon for '" + a.Label + "' failed: " + ex.Message); }
                    m.Item(a.Label, () => RunSendTo(action), IconData(a.Glyph), image: image);
                }
            }
            m.Show();
        }

        private static string IconData(string glyph)
        {
            if (string.IsNullOrEmpty(glyph)) return null;
            var f = typeof(Icons).GetField(glyph) ?? typeof(EditorIcons).GetField(glyph);
            return f?.GetValue(null) as string;
        }

        private void RunSendTo(SendToAction a)
        {
            try { a.Run(BuildContext()); }
            catch (Exception ex) { Log.Error("Send to " + a.Label + " failed", ex); NcDialog.Error(this, "Couldn't send to " + a.Label, "The image is still here; nothing was lost.", ex); }
        }
    }
}
