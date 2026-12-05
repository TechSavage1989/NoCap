using System;
using System.Drawing;
using System.Windows.Forms;

namespace NoCap
{
    /// <summary>Notification-area icon: the always-available way to capture, open settings and quit.</summary>
    internal sealed class TrayIcon : IDisposable
    {
        private readonly NotifyIcon _icon;
        private readonly NoCapApp _app;
        private readonly ToolStripMenuItem _region, _last, _full, _window;

        /// <summary>Test hooks: the tray menu and its Open editor item.</summary>
        internal ContextMenuStrip TrayMenu { get; }
        internal ToolStripMenuItem EditorItem { get; }

        public TrayIcon(NoCapApp app)
        {
            _app = app;
            var menu = new ContextMenuStrip { ShowImageMargin = true }; // room for the Open editor icon
            TrayMenu = menu;
            _region = Item("Capture region", () => app.Capture(CaptureAction.Region));
            _last = Item("Capture last region", () => app.Capture(CaptureAction.LastRegion));
            _full = Item("Capture full screen", () => app.Capture(CaptureAction.FullScreen));
            _window = Item("Capture active window", () => app.Capture(CaptureAction.ActiveWindow));
            var delayed = new ToolStripMenuItem("Capture region after a delay");
            foreach (var secs in new[] { 3, 5, 10 })
                delayed.DropDownItems.Add(Item(secs + " seconds", () => app.Capture(CaptureAction.Region, secs)));
            menu.Items.AddRange(new ToolStripItem[]
            {
                _region, _last, _full, _window, delayed, new ToolStripSeparator(),
                Item("Open captures folder", app.OpenCaptureFolder),
                Item("Settings", () => app.ShowSettings()),
                Item("Check for updates", () => app.ShowSettings("updates", checkNow: true)),
                new ToolStripSeparator(),
                Item("Exit NoCap", app.Quit),
            });
            // ---- capture modes area: fixed, multi-area, scrolling, open image, presets ----
            NoCap.Capture.CaptureModesTray.Install(menu, app, menu.Items.IndexOf(delayed) + 1);
            // ---- end capture modes ----
            menu.Opening += (s, e) => RefreshShortcuts();
            // --- recording (feat/recording): start/stop items after the capture items ---
            int recAt = menu.Items.IndexOf(delayed) + 1;
            var recVideo = Item("Record video", () => app.Capture(CaptureAction.RecordVideo));
            var recGif = Item("Record GIF", () => app.Capture(CaptureAction.RecordGif));
            var recStop = Item("Stop recording", app.StopRecording);
            menu.Items.Insert(recAt, recStop);
            menu.Items.Insert(recAt, recGif);
            menu.Items.Insert(recAt, recVideo);
            menu.Opening += (s, e) =>
            {
                recVideo.Visible = recGif.Visible = !app.IsRecording;
                recStop.Visible = app.IsRecording;
                recVideo.ShortcutKeyDisplayString = Display(app.Settings.GetHotkey(CaptureAction.RecordVideo));
                recGif.ShortcutKeyDisplayString = Display(app.Settings.GetHotkey(CaptureAction.RecordGif));
            };
            // --- end recording ---

            // ---- library and text recognition (library area) ----
            var grabText = Item("Grab text from a region", () => app.Capture(CaptureAction.GrabText));
            var library = Item("Library", () => app.Capture(CaptureAction.OpenLibrary));
            var editor = Item("Open editor", app.OpenEditorWindow);
            var editorIcon = Ui.AppIcons.EditorTrayIcon(16);
            if (editorIcon != null) { editor.Image = editorIcon.ToBitmap(); editorIcon.Dispose(); }
            editor.ImageScaling = ToolStripItemImageScaling.SizeToFit;
            editor.Font = new Font(menu.Font, System.Drawing.FontStyle.Bold); // stands out from the capture items
            EditorItem = editor;
            menu.Items.Insert(menu.Items.IndexOf(delayed) + 1, grabText);
            menu.Items.Insert(menu.Items.IndexOf(grabText) + 2, library); // first item after the capture section
            menu.Items.Insert(menu.Items.IndexOf(library) + 1, editor);
            menu.Opening += (s, e) =>
            {
                grabText.Visible = app.ActionHandlers.ContainsKey(CaptureAction.GrabText);
                grabText.ShortcutKeyDisplayString = Display(app.Settings.GetHotkey(CaptureAction.GrabText));
                library.ShortcutKeyDisplayString = Display(app.Settings.GetHotkey(CaptureAction.OpenLibrary));
            };
            // ---- end library ----

            _icon = new NotifyIcon
            {
                Icon = LoadIcon(),
                Text = "NoCap " + AppPaths.CurrentVersionText,
                ContextMenuStrip = menu,
                Visible = true,
            };
            _icon.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) app.Capture(CaptureAction.Region); };
            NoCap.Ui.AppIcons.Changed += OnIconChanged;
            _icon.BalloonTipClicked += (s, e) => app.OpenCaptureFolder();
        }

        private static ToolStripMenuItem Item(string text, Action action)
        {
            var i = new ToolStripMenuItem(text);
            i.Click += (s, e) => action();
            return i;
        }

        private void RefreshShortcuts()
        {
            var s = _app.Settings;
            _region.ShortcutKeyDisplayString = Display(s.GetHotkey(CaptureAction.Region));
            _last.ShortcutKeyDisplayString = Display(s.GetHotkey(CaptureAction.LastRegion));
            _full.ShortcutKeyDisplayString = Display(s.GetHotkey(CaptureAction.FullScreen));
            _window.ShortcutKeyDisplayString = Display(s.GetHotkey(CaptureAction.ActiveWindow));
        }

        private static string Display(string gesture) => HotkeyGesture.TryParse(gesture, out var g) && !g.IsEmpty ? g.DisplayText : "";

        private static Icon LoadIcon()
        {
            var size = SystemInformation.SmallIconSize;
            var chosen = NoCap.Ui.AppIcons.TrayIcon(Math.Max(size.Width, size.Height));
            if (chosen != null) return chosen;
            try { return Icon.ExtractAssociatedIcon(AppPaths.ExecutablePath) ?? SystemIcons.Application; }
            catch { return SystemIcons.Application; }
        }

        private void OnIconChanged()
        {
            var old = _icon.Icon;
            _icon.Icon = LoadIcon();
            if (old != null && !ReferenceEquals(old, SystemIcons.Application)) old.Dispose();
        }

        /// <summary>Self-test: the icon the notification area shows now.</summary>
        internal Icon CurrentIcon => _icon.Icon;

        public void Balloon(string title, string text, bool warning) =>
            _icon.ShowBalloonTip(4000, title, text, warning ? ToolTipIcon.Warning : ToolTipIcon.Info);

        public void Dispose() { NoCap.Ui.AppIcons.Changed -= OnIconChanged; _icon.Visible = false; _icon.Dispose(); }
    }
}
