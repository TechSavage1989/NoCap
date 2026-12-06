using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using NoCap.Themes;
using NoCap.Ui;

namespace NoCap.Editor
{
    /// <summary>Line icons for the editor's own tools (same 16 x 16 grid as Ui/Icons).</summary>
    internal static class EditorIcons
    {
        public const string Pen = "M2.5,13 C4.5,9 6,12.5 8,8.5 C9.5,5.5 11,6 13.5,2.5";
        public const string Callout = "M2.5,2.5 H13.5 V10 H8 L4.5,13.5 V10 H2.5 Z";
        public const string Blur = "M8,2 C10.5,5.5 12.5,8 12.5,10 A4.5,4.5 0 0 1 3.5,10 C3.5,8 5.5,5.5 8,2 Z";
        public const string Spotlight = "M8,5 A3,3 0 1 0 8,11 A3,3 0 1 0 8,5 Z M1.5,1.5 H14.5 V14.5 H1.5 Z";
        public const string Magnify = "M7,2.5 A4.5,4.5 0 1 0 7,11.5 A4.5,4.5 0 1 0 7,2.5 Z M10.3,10.3 L14,14 M5,7 H9 M7,5 V9";
        public const string Stamp = "M6,2.5 H10 V7 L12.5,9.5 H3.5 L6,7 Z M2.5,11.5 H13.5 V13.5 H2.5 Z";
        public const string Eyedropper = "M10.5,2 L14,5.5 L12,7.5 L8.5,4 Z M9.5,6.5 L4,12 L2.5,13.5 L4,14 L9.5,8.5";
        /// <summary>Select area: a dashed square.</summary>
        public const string SelectArea = "M2,4.5 V2 H4.5 M6.75,2 H9.25 M11.5,2 H14 V4.5 M14,6.75 V9.25 M14,11.5 V14 H11.5 M9.25,14 H6.75 M4.5,14 H2 V11.5 M2,9.25 V6.75";
        public const string CutOut = "M2,4.5 H14 M2,11.5 H14 M2,8 L4,6.8 L6,9.2 L8,6.8 L10,9.2 L12,6.8 L14,8";
        public const string ImageOps = "M2.5,3.5 H13.5 V12.5 H2.5 Z M2.5,10.5 L6,7 L9,10 L11,8.5 L13.5,10.5 M10.5,5.5 A0.8,0.8 0 1 0 10.5,7.1";
        public const string Effects = "M8,1.5 L9.6,5.9 L14.3,6.1 L10.6,9 L11.9,13.5 L8,10.9 L4.1,13.5 L5.4,9 L1.7,6.1 L6.4,5.9 Z";
        public const string Send = "M1.5,7.5 L14.5,2 L10.5,14 L8,9 Z M8,9 L14.5,2";
        public const string GrabText = "M2.5,5 V2.5 H5 M11,2.5 H13.5 V5 M13.5,11 V13.5 H11 M5,13.5 H2.5 V11 M5.5,5.5 H10.5 M8,5.5 V10.5";
        public const string Redact = "M2.5,4 H13.5 V7 H2.5 Z M2.5,9.5 H10 V12.5 H2.5 Z";
        public const string Clock = "M8,2.5 A5.5,5.5 0 1 0 8,13.5 A5.5,5.5 0 1 0 8,2.5 Z M8,5 V8.3 L10.5,9.8";
        public const string Close = "M4.5,4.5 L11.5,11.5 M11.5,4.5 L4.5,11.5";
        public const string Plus = "M8,3 V13 M3,8 H13";
        public const string Front = "M2.5,2.5 H9.5 V9.5 H2.5 Z M6.5,6.5 H13.5 V13.5 H6.5";
        public const string Back = "M6.5,6.5 H13.5 V13.5 H6.5 Z M2.5,9.5 V2.5 H9.5";
        public const string Duplicate = "M5.5,5.5 H13.5 V13.5 H5.5 Z M2.5,10.5 V2.5 H10.5 M9.5,7.5 V11.5 M7.5,9.5 H11.5";
        public const string Delete = "M3,4.5 H13 M6,4.5 V2.5 H10 V4.5 M4.5,4.5 L5.3,13.5 H10.7 L11.5,4.5";
        public const string AlignLeft = "M2.5,1.5 V14.5 M4.5,4 H12 M4.5,10 H9";
        public const string AlignCentre = "M8,1.5 V14.5 M4,4.5 H12 M5.5,10.5 H10.5";
        public const string AlignRight = "M13.5,1.5 V14.5 M4,4 H11.5 M7,10 H11.5";
        public const string AlignTop = "M1.5,2.5 H14.5 M4,4.5 V12 M10,4.5 V9";
        public const string AlignMiddle = "M1.5,8 H14.5 M4.5,4 V12 M10.5,5.5 V10.5";
        public const string AlignBottom = "M1.5,13.5 H14.5 M4,4 V11.5 M10,7 V11.5";
        public const string DistributeH = "M2.5,2 V14 M13.5,2 V14 M6.5,5 H9.5 V11 H6.5 Z";
        public const string DistributeV = "M2,2.5 H14 M2,13.5 H14 M5,6.5 V9.5 H11 V6.5 Z";
        public const string Styles = "M2.5,2.5 H7 V7 H2.5 Z M9,2.5 H13.5 V7 H9 Z M2.5,9 H7 V13.5 H2.5 Z M9,9 H13.5 V13.5 H9 Z";
        public const string Screen = "M1.5,2.5 H14.5 V11 H1.5 Z M5.5,14 H10.5 M8,11 V14";
        public const string Chevron = "M4.5,6.5 L8,10 L11.5,6.5";
        /// <summary>The library: four thumbnails in a grid.</summary>
        public const string Library = "M1.5,2.5 H7 V7 H1.5 Z M9,2.5 H14.5 V7 H9 Z M1.5,9 H7 V13.5 H1.5 Z M9,9 H14.5 V13.5 H9 Z";
        public const string FromClipboard = "M6,1.5 H10 V3.5 H6 Z M6,2.5 H3 V14.5 H13 V2.5 H10 M5,12.5 L7.2,9.5 L8.7,11 L10,9.8 L11,12.5 Z";
    }

    /// <summary>A themed drop-down menu (WPF's default ContextMenu ignores the Nc.* brushes).</summary>
    internal sealed class PopupMenu
    {
        private readonly Popup _popup;
        private readonly StackPanel _items = new StackPanel { MinWidth = 200 };

        public PopupMenu(UIElement target)
        {
            var border = new Border
            {
                Child = new ScrollViewer { Content = _items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = 560 },
                Padding = new Thickness(4), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 8, 8),
                Effect = new DropShadowEffect { BlurRadius = 10, ShadowDepth = 2, Opacity = 0.35 },
            };
            border.SetResourceReference(Border.BackgroundProperty, "Nc.Panel");
            border.SetResourceReference(Border.BorderBrushProperty, "Nc.Line");
            TextElement.SetFontFamily(border, (FontFamily)Application.Current.Resources["UiFont"]);
            border.SetResourceReference(TextElement.ForegroundProperty, "Nc.Text");
            _popup = new Popup { Child = border, PlacementTarget = target, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade };
            border.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { _popup.IsOpen = false; (target as UIElement)?.Focus(); e.Handled = true; }
                else if (e.Key == Key.Down || e.Key == Key.Up)
                {
                    var req = new TraversalRequest(e.Key == Key.Down ? FocusNavigationDirection.Next : FocusNavigationDirection.Previous);
                    (Keyboard.FocusedElement as UIElement)?.MoveFocus(req);
                    e.Handled = true;
                }
            };
        }

        public int Count { get; private set; }

        public void Header(string text)
        {
            var t = new TextBlock { Text = text, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Margin = new Thickness(10, _items.Children.Count == 0 ? 4 : 8, 10, 4) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Nc.TextMuted");
            _items.Children.Add(t);
        }

        public void Note(string text)
        {
            var t = new TextBlock { Text = text, Margin = new Thickness(10, 6, 10, 6), TextWrapping = TextWrapping.Wrap, MaxWidth = 260 };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Nc.TextMuted");
            _items.Children.Add(t);
        }

        public void Separator()
        {
            var r = new Rectangle { Height = 1, Margin = new Thickness(6, 4, 6, 4) };
            r.SetResourceReference(Shape.FillProperty, "Nc.Line");
            _items.Children.Add(r);
        }

        public Button Item(string text, Action action, string icon = null, string shortcut = null, bool enabled = true, ImageSource image = null)
        {
            var dock = new DockPanel { LastChildFill = true };
            if (shortcut != null)
            {
                var k = new TextBlock { Text = shortcut, Margin = new Thickness(18, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
                k.SetResourceReference(TextBlock.ForegroundProperty, "Nc.TextMuted");
                DockPanel.SetDock(k, Dock.Right);
                dock.Children.Add(k);
            }
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            var iconHost = new Border { Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0) };
            if (image != null) { var img = new Image { Source = image, Width = 16, Height = 16 }; RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality); iconHost.Child = img; }
            else if (icon != null) iconHost.Child = Icons.Make(icon);
            label.Children.Add(iconHost);
            label.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center });
            dock.Children.Add(label);
            var b = new Button
            {
                Content = dock, HorizontalContentAlignment = HorizontalAlignment.Stretch, IsEnabled = enabled,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(8, 5, 8, 5), MinHeight = 30, Margin = new Thickness(0),
                Template = FlatTemplate(),
            };
            b.SetResourceReference(Control.ForegroundProperty, "Nc.Text");
            AutomationProperties.SetName(b, text);
            b.Click += (s, e) => { _popup.IsOpen = false; action?.Invoke(); };
            _items.Children.Add(b);
            Count++;
            return b;
        }

        public void Add(UIElement custom) => _items.Children.Add(custom);

        public void Close() => _popup.IsOpen = false;

        public void Show()
        {
            _popup.IsOpen = true;
            var first = _items.Children.OfType<Button>().FirstOrDefault(b => b.IsEnabled);
            if (first != null) first.Dispatcher.BeginInvoke(new Action(() => first.Focus()), System.Windows.Threading.DispatcherPriority.Input);
        }

        private static ControlTemplate _flat;

        /// <summary>A borderless button whose hover and focus use the theme's raised colour.</summary>
        internal static ControlTemplate FlatTemplate()
        {
            if (_flat != null) return _flat;
            var t = new ControlTemplate(typeof(Button));
            var bd = new FrameworkElementFactory(typeof(Border), "Bd");
            bd.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            bd.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            bd.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bd.AppendChild(cp);
            t.VisualTree = bd;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Nc.Raised"), "Bd"));
            var focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("Nc.AccentSoft"), "Bd"));
            var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
            disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.45, "Bd"));
            t.Triggers.Add(hover); t.Triggers.Add(focus); t.Triggers.Add(disabled);
            _flat = t;
            return t;
        }
    }

    /// <summary>A small themed form (resize, border, shadow, style name ...). Rows are added by the caller.</summary>
    internal sealed class OptionsDialog : Window
    {
        private readonly StackPanel _rows = new StackPanel();
        private readonly Button _ok;

        public OptionsDialog(Window owner, string title, string okText, string summary = null)
        {
            Title = title;
            Style = (Style)Application.Current.Resources["NcWindow"];
            Icon = AppIcons.WindowIcon;
            Width = 380; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            if (owner != null && owner.IsVisible) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; }
            else WindowStartupLocation = WindowStartupLocation.CenterScreen;

            var root = new StackPanel { Margin = new Thickness(20) };
            root.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.Resources["Nc.Heading"], Margin = new Thickness(0, 0, 0, 8) });
            if (summary != null)
            {
                var s = new TextBlock { Text = summary, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) };
                s.SetResourceReference(TextBlock.ForegroundProperty, "Nc.TextMuted");
                root.Children.Add(s);
            }
            root.Children.Add(_rows);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = new Button { Content = "Cancel", IsCancel = true, Margin = new Thickness(0, 0, 8, 0) };
            cancel.Click += (s, e) => { DialogResult = false; };
            _ok = new Button { Content = okText, IsDefault = true, Style = (Style)Application.Current.Resources["Nc.Primary"] };
            _ok.Click += (s, e) => { if (Validate == null || Validate()) DialogResult = true; };
            buttons.Children.Add(cancel); buttons.Children.Add(_ok);
            root.Children.Add(buttons);
            Content = root;
            SourceInitialized += (s, e) => ThemeManager.ApplyTitleBar(this);
            Loaded += (s, e) =>
            {
                var first = FirstInput(_rows);
                (first ?? (UIElement)_ok).Focus();
                if (first is TextBox tb) tb.SelectAll();
            };
        }

        public Func<bool> Validate { get; set; }

        private static UIElement FirstInput(DependencyObject d)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                if (c is TextBox || c is ComboBox || c is CheckBox) return (UIElement)c;
                var deeper = FirstInput(c);
                if (deeper != null) return deeper;
            }
            return null;
        }

        private T Row<T>(string label, T control, string suffix = null) where T : FrameworkElement
        {
            var grid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var l = new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center };
            l.SetResourceReference(TextBlock.ForegroundProperty, "Nc.Text");
            grid.Children.Add(l);
            var host = new StackPanel { Orientation = Orientation.Horizontal };
            host.Children.Add(control);
            if (suffix != null)
            {
                var s = new TextBlock { Text = suffix, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                s.SetResourceReference(TextBlock.ForegroundProperty, "Nc.TextMuted");
                host.Children.Add(s);
            }
            Grid.SetColumn(host, 1);
            grid.Children.Add(host);
            AutomationProperties.SetName(control, label);
            _rows.Children.Add(grid);
            return control;
        }

        public TextBox AddText(string label, string value, double width = 200, string suffix = null) =>
            Row(label, new TextBox { Text = value ?? "", Width = width, VerticalContentAlignment = VerticalAlignment.Center }, suffix);

        public ComboBox AddChoice(string label, IEnumerable<string> options, int selected, double width = 200)
        {
            var c = new ComboBox { Width = width };
            foreach (var o in options) c.Items.Add(o);
            c.SelectedIndex = Math.Max(0, Math.Min(c.Items.Count - 1, selected));
            return Row(label, c);
        }

        public CheckBox AddCheck(string text, bool value)
        {
            var c = new CheckBox { Content = text, IsChecked = value, Margin = new Thickness(0, 6, 0, 2) };
            AutomationProperties.SetName(c, text);
            _rows.Children.Add(c);
            return c;
        }

        public void AddNote(string text)
        {
            var t = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 6, 0, 0) };
            t.SetResourceReference(TextBlock.ForegroundProperty, "Nc.TextMuted");
            _rows.Children.Add(t);
        }

        public static bool TryInt(TextBox box, int min, int max, out int value)
        {
            value = 0;
            if (!int.TryParse((box.Text ?? "").Trim().TrimEnd('%', 'p', 'x', ' '), out value) || value < min || value > max)
            {
                box.Focus(); box.SelectAll();
                box.SetResourceReference(Control.BorderBrushProperty, "Nc.Danger");
                return false;
            }
            return true;
        }
    }
}
