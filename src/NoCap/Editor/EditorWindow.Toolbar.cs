using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace NoCap.Editor
{
    /// <summary>The toolbar's More menu: groups that don't fit the window's width wait there instead of wrapping onto more rows.</summary>
    internal sealed partial class EditorWindow
    {
        private OverflowPanel _toolbarPanel;
        private Button _moreButton;
        private UIElement _menuAnchorOverride;
        private readonly Dictionary<ButtonBase, string> _menuIcons = new Dictionary<ButtonBase, string>();

        /// <summary>Where a toolbar button's own menu opens: under More while the button itself is hidden there.</summary>
        private UIElement MenuAnchor(UIElement button) => _menuAnchorOverride ?? button;

        /// <summary>The buttons now behind More, in toolbar order (test hook and the menu itself).</summary>
        internal List<ButtonBase> ToolbarOverflow =>
            (_toolbarPanel?.Hidden ?? new List<UIElement>()).SelectMany(Buttons).Where(b => b.Visibility == Visibility.Visible).ToList();

        internal bool ToolbarMoreShown => _toolbarPanel != null && _toolbarPanel.Hidden.Count > 0;
        internal double ToolbarRowHeight => _toolbarPanel?.ActualHeight ?? 0;

        private static IEnumerable<ButtonBase> Buttons(UIElement e)
        {
            if (e is ButtonBase b) { yield return b; yield break; }
            if (e is Panel p) foreach (UIElement c in p.Children) foreach (var x in Buttons(c)) yield return x;
        }

        private void ShowToolbarMore()
        {
            var m = new PopupMenu(_moreButton);
            UIElement lastGroup = null;
            foreach (var group in _toolbarPanel.Hidden)
            {
                foreach (var b in Buttons(group).Where(x => x.Visibility == Visibility.Visible))
                {
                    if (lastGroup != null && lastGroup != group) m.Separator();
                    lastGroup = group;
                    string name = AutomationProperties.GetName(b);
                    if (string.IsNullOrEmpty(name)) name = b.ToolTip as string ?? "";
                    if (b is ToggleButton t && t.IsChecked == true && t.Style == (Style)Application.Current.Resources["Nc.Tool"] && _toolButtons.ContainsValue(t)) name = "✓ " + name;
                    _menuIcons.TryGetValue(b, out var icon);
                    var target = b;
                    m.Item(name, () => InvokeFromMore(target), icon, enabled: b.IsEnabled);
                }
            }
            m.Show();
        }

        /// <summary>Runs a hidden toolbar button as if it were clicked; its own menu (Image, Effects, Send to) opens under More.</summary>
        internal void InvokeFromMore(ButtonBase b)
        {
            _menuAnchorOverride = _moreButton;
            try { b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, b)); }
            finally { _menuAnchorOverride = null; }
        }
    }
}
