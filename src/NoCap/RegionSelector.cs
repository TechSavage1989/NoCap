using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;
using NoCap.Capture;

namespace NoCap
{
    /// <summary>What the picker selects: a dragged or clicked area, a fixed-size frame, or several areas at once.</summary>
    internal enum PickerMode { Region, Fixed, Multi }

    /// <summary>
    /// Full-screen region picker over a frozen copy of every monitor. Drag to select, click to take the highlighted
    /// element (UI Automation: buttons, panes, a browser's page) or window. The mouse wheel or Tab walks up to the
    /// parent element, Shift+Tab or wheel down back toward the child; Space or W switches to whole windows only. Arrow
    /// keys nudge the pointer by a pixel (Shift: 10), Enter starts or ends a selection, Esc or right-click cancels.
    /// Ctrl+drag (or <see cref="PickerMode.Multi"/>) collects several areas: Enter finishes, Backspace removes the last.
    /// <see cref="PickerMode.Fixed"/> shows a frame of <see cref="FixedSize"/> that follows the pointer; click to take it.
    /// Works in physical pixels, so mixed-DPI monitors line up.
    /// </summary>
    internal sealed class RegionSelector : Form
    {
        private readonly Bitmap _frozen;
        private readonly Bitmap _dimmed;
        private readonly Rectangle _virtual;
        private readonly List<SnapTarget> _targets;
        private readonly bool _magnifier;
        private bool _windowMode;
        private bool _dragging;
        private bool _dragCtrl;
        private Point _dragStart;
        private Point _cursor;
        private Rectangle _lastDirty = Rectangle.Empty;

        // element chain under the pointer: [top-level window, ..., innermost element]; _chainIndex is the highlighted one
        private List<SnapTarget> _chain = new List<SnapTarget>();
        private int _chainIndex = -1;
        private bool _walked;
        private Point _chainPoint = new Point(int.MinValue, int.MinValue);
        private ElementProbeWorker _probe;
        private readonly List<Rectangle> _multi = new List<Rectangle>();   // client coordinates
        private readonly Rectangle[] _monitors;

        private static readonly Color Accent = Color.FromArgb(0x08, 0xB9, 0xF2);
        private static readonly Color LabelBack = Color.FromArgb(235, 0x0d, 0x11, 0x19);
        private static readonly Color LabelText = Color.FromArgb(0xe6, 0xed, 0xf8);

        public Rectangle SelectedRegion { get; private set; } = Rectangle.Empty;   // screen coordinates (multi: the bounding box)
        public Bitmap SelectedImage { get; private set; }
        public string SelectedTitle { get; private set; } = "";
        /// <summary>The top-level window the selection belongs to (for capture info and scrolling), or zero.</summary>
        public IntPtr SelectedWindow { get; private set; }
        /// <summary>Every selected area in screen coordinates (one entry unless several areas were picked).</summary>
        public List<Rectangle> SelectedRegions { get; } = new List<Rectangle>();

        public PickerMode Mode { get; set; } = PickerMode.Region;
        public Size FixedSize { get; set; } = new Size(1280, 720);
        /// <summary>Multi-area result: gaps transparent (true) or white (false).</summary>
        public bool MultiTransparent { get; set; }
        /// <summary>Ctrl+drag in region mode collects several areas.</summary>
        public bool AllowMulti { get; set; } = true;
        /// <summary>Look inside windows with UI Automation (falls back to child windows when that finds nothing).</summary>
        public bool UseAutomation { get; set; } = true;
        /// <summary>Hint shown before anything is highlighted, instead of the default one.</summary>
        public string Prompt { get; set; }

        public RegionSelector(Bitmap frozen, Rectangle virtualBounds, bool showMagnifier, bool startInWindowMode = false)
        {
            _frozen = frozen;
            _virtual = virtualBounds;
            _magnifier = showMagnifier;
            _windowMode = startInWindowMode;
            _targets = ScreenCapture.SnapTargets();
            _dimmed = MakeDimmed(frozen);
            _monitors = Screen.AllScreens.Select(s => s.Bounds).ToArray();

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            Cursor = Cursors.Cross;
            Bounds = virtualBounds;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.Opaque, true);
            Text = "NoCap region";
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            // Spanning monitors with different DPI must not resize the overlay.
            if (m.Msg == Native.WM_DPICHANGED) { m.Result = IntPtr.Zero; return; }
            base.WndProc(ref m);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Bounds = _virtual;
            Activate();
            Native.SetForegroundWindow(Handle);
            if (UseAutomation && Mode != PickerMode.Fixed) _probe = new ElementProbeWorker(OnProbeDone);
            var p = PointToClient(Cursor.Position);
            UpdateCursor(p, force: true);
            Invalidate();
        }

        private static Bitmap MakeDimmed(Bitmap src)
        {
            var dim = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(dim))
            using (var veil = new SolidBrush(Color.FromArgb(120, 0x0d, 0x11, 0x19)))
            {
                g.DrawImageUnscaled(src, 0, 0);
                g.FillRectangle(veil, 0, 0, src.Width, src.Height);
            }
            return dim;
        }

        // ---------- input ----------
        protected override void OnMouseMove(MouseEventArgs e)
        {
            UpdateCursor(e.Location);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { Cancel(); return; }
            if (e.Button != MouseButtons.Left) return;
            if (Mode == PickerMode.Fixed) { UpdateCursor(e.Location); FinishFixed(); return; }
            BeginDrag(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !_dragging) return;
            EndDrag(e.Location);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_dragging || Mode == PickerMode.Fixed) return;
            WalkChain(e.Delta > 0 ? -1 : 1); // wheel up: the bigger parent; wheel down: back toward the child
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if ((keyData & Keys.KeyCode) == Keys.Tab)
            {
                bool back = (keyData & Keys.Shift) != 0;
                if (Mode == PickerMode.Fixed) CycleFixedSize(back ? -1 : 1);
                else if (!_dragging) WalkChain(back ? 1 : -1);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int step = e.Shift ? 10 : 1;
            switch (e.KeyCode)
            {
                case Keys.Escape: Cancel(); break;
                case Keys.Space:
                case Keys.W:
                    if (Mode == PickerMode.Fixed) break;
                    _windowMode = !_windowMode;
                    UpdateCursor(_cursor, force: true);
                    Invalidate();
                    break;
                case Keys.Left: Nudge(-step, 0); break;
                case Keys.Right: Nudge(step, 0); break;
                case Keys.Up: Nudge(0, -step); break;
                case Keys.Down: Nudge(0, step); break;
                case Keys.Back:
                    if (_multi.Count > 0 && !_dragging) { _multi.RemoveAt(_multi.Count - 1); Invalidate(); }
                    break;
                case Keys.Enter:
                    if (Mode == PickerMode.Fixed) FinishFixed();
                    else if (!_dragging && _multi.Count > 0 && !e.Control) FinishMulti();
                    else if (_dragging) EndDrag(_cursor);
                    else { _dragCtrl = e.Control; BeginDrag(_cursor, keepCtrl: true); }
                    break;
                default: return;
            }
            e.Handled = true;
        }

        private void Nudge(int dx, int dy)
        {
            var p = new Point(
                Math.Max(0, Math.Min(_virtual.Width - 1, _cursor.X + dx)),
                Math.Max(0, Math.Min(_virtual.Height - 1, _cursor.Y + dy)));
            Cursor.Position = PointToScreen(p);
            UpdateCursor(p);
        }

        private void BeginDrag(Point p, bool keepCtrl = false)
        {
            if (!keepCtrl) _dragCtrl = (ModifierKeys & Keys.Control) != 0;
            _dragging = true;
            _dragStart = p;
            UpdateCursor(p, force: true);
        }

        private bool Collecting => Mode == PickerMode.Multi || (Mode == PickerMode.Region && AllowMulti && (_dragCtrl || _multi.Count > 0));

        private void EndDrag(Point p)
        {
            _dragging = false;
            var rect = Normalize(_dragStart, p);
            string title = null;
            if (rect.Width < 3 && rect.Height < 3)
            {
                // A click: take the highlighted element or window (the chain is kept while the button is down).
                var hover = Hover;
                if (hover == null) { UpdateCursor(p, force: true); Invalidate(); return; }
                rect = ToClient(hover.Bounds);
                title = hover.Title ?? "";
                if (!Collecting) SelectedWindow = TopOf(hover);
            }
            rect.Intersect(new Rectangle(0, 0, _frozen.Width, _frozen.Height));
            if (Collecting)
            {
                if (rect.Width >= 1 && rect.Height >= 1) _multi.Add(rect);
                UpdateCursor(p, force: true);
                Invalidate();
                return;
            }
            if (title != null) SelectedTitle = title;
            Finish(rect);
        }

        private void Finish(Rectangle clientRect)
        {
            clientRect.Intersect(new Rectangle(0, 0, _frozen.Width, _frozen.Height));
            if (clientRect.Width < 1 || clientRect.Height < 1) { Cancel(); return; }
            SelectedImage = _frozen.Clone(clientRect, PixelFormat.Format32bppArgb);
            SelectedRegion = ToScreen(clientRect);
            SelectedRegions.Clear();
            SelectedRegions.Add(SelectedRegion);
            if (SelectedWindow == IntPtr.Zero) SelectedWindow = WindowAt(Center(SelectedRegion), out _);
            if (string.IsNullOrEmpty(SelectedTitle) && SelectedWindow != IntPtr.Zero) SelectedTitle = Native.WindowText(SelectedWindow);
            DialogResult = DialogResult.OK;
            Close();
        }

        private void FinishFixed() => Finish(FixedRect());

        private void FinishMulti()
        {
            var bounds = CaptureGeometry.Bounding(_multi);
            if (bounds.IsEmpty) { Cancel(); return; }
            SelectedImage = CaptureGeometry.ComposeMulti(_frozen, _multi, MultiTransparent);
            SelectedRegion = ToScreen(bounds);
            SelectedRegions.Clear();
            SelectedRegions.AddRange(_multi.Select(ToScreen));
            SelectedWindow = WindowAt(Center(SelectedRegions[0]), out var title);
            SelectedTitle = title ?? "";
            DialogResult = DialogResult.OK;
            Close();
        }

        private void Cancel()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private Rectangle ToClient(Rectangle screen) => new Rectangle(screen.X - _virtual.X, screen.Y - _virtual.Y, screen.Width, screen.Height);
        private Rectangle ToScreen(Rectangle client) => new Rectangle(client.X + _virtual.X, client.Y + _virtual.Y, client.Width, client.Height);
        private Point ToScreen(Point client) => new Point(client.X + _virtual.X, client.Y + _virtual.Y);
        private static Point Center(Rectangle r) => new Point(r.X + r.Width / 2, r.Y + r.Height / 2);

        private static Rectangle Normalize(Point a, Point b) =>
            Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);

        // ---------- what's under the pointer ----------

        private SnapTarget Hover => _chainIndex >= 0 && _chainIndex < _chain.Count ? _chain[_chainIndex] : null;

        private static IntPtr TopOf(SnapTarget t)
        {
            if (t == null) return IntPtr.Zero;
            if (t.IsTopLevel) return t.Handle;
            IntPtr root = CaptureNative.GetAncestor(t.Handle, CaptureNative.GA_ROOT);
            return root != IntPtr.Zero ? root : t.Handle;
        }

        private SnapTarget TopAt(Point screen) => _targets.FirstOrDefault(t => t.IsTopLevel && t.Bounds.Contains(screen));

        private IntPtr WindowAt(Point screen, out string title)
        {
            var top = TopAt(screen);
            title = top?.Title;
            return top?.Handle ?? IntPtr.Zero;
        }

        /// <summary>Builds the chain from window handles right away, then asks UI Automation for the finer one.</summary>
        private void RebuildChain(Point screenPoint)
        {
            _chainPoint = screenPoint;
            _chain = new List<SnapTarget>();
            _chainIndex = -1;
            _walked = false;
            var top = TopAt(screenPoint);
            if (top == null) return;
            _chain.Add(top);
            if (!_windowMode)
            {
                var children = _targets.Where(t => !t.IsTopLevel && t.Bounds.Contains(screenPoint) && TopOf(t) == top.Handle)
                                       .OrderByDescending(t => (long)t.Bounds.Width * t.Bounds.Height);
                foreach (var c in children) if (c.Bounds != _chain[_chain.Count - 1].Bounds) _chain.Add(c);
                _probe?.Request(top.Handle, screenPoint);
            }
            _chainIndex = _chain.Count - 1;
        }

        private void OnProbeDone(IntPtr window, Point screenPoint, List<ElementHit> hits)
        {
            if (hits.Count < 2) return; // nothing finer than the window itself: keep the child-window chain
            try
            {
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(new Action(() => ApplyProbe(window, screenPoint, hits)));
            }
            catch (InvalidOperationException) { } // also covers ObjectDisposedException: the picker closed meanwhile
        }

        private void ApplyProbe(IntPtr window, Point screenPoint, List<ElementHit> hits)
        {
            if (IsDisposed || _windowMode || Mode == PickerMode.Fixed) return;
            if (screenPoint != _chainPoint || _chain.Count == 0 || _chain[0].Handle != window) return;
            var top = _chain[0];
            var chain = new List<SnapTarget> { top };
            for (int i = 1; i < hits.Count; i++)
            {
                var r = Rectangle.Intersect(hits[i].Bounds, top.Bounds);
                if (r.Width < 4 || r.Height < 4) continue;
                var last = chain[chain.Count - 1];
                var t = new SnapTarget { Handle = top.Handle, Bounds = r, Title = top.Title, Label = hits[i].Label, IsTopLevel = false };
                if (r == last.Bounds) { if (!last.IsTopLevel) chain[chain.Count - 1] = t; continue; } // same box: keep the inner name
                chain.Add(t);
            }
            if (chain.Count < 2) return;
            // keep the element the user walked to when it's still in the new chain
            var keep = _walked ? Hover?.Bounds : null;
            _chain = chain;
            int idx = keep.HasValue ? chain.FindLastIndex(c => c.Bounds == keep.Value) : -1;
            _chainIndex = idx >= 0 ? idx : chain.Count - 1;
            if (idx < 0) _walked = false;
            if (!_dragging) RefreshOverlay();
        }

        private void WalkChain(int delta)
        {
            if (_chain.Count == 0) return;
            int i = Math.Max(0, Math.Min(_chain.Count - 1, _chainIndex + delta));
            if (i == _chainIndex) return;
            _chainIndex = i;
            _walked = true;
            RefreshOverlay();
        }

        private void UpdateCursor(Point p, bool force = false)
        {
            if (!force && p == _cursor) return;
            _cursor = p;
            if (Mode == PickerMode.Fixed) { _chain = new List<SnapTarget>(); _chainIndex = -1; }
            else if (!_dragging)
            {
                var screenPoint = ToScreen(p);
                // keep the chain (and an element walked to) while the pointer stays inside the same innermost element
                var inner = _chain.Count > 0 ? _chain[_chain.Count - 1] : null;
                var top = TopAt(screenPoint);
                bool sameWindow = !force && inner != null && top == _chain[0];
                if (!sameWindow) RebuildChain(screenPoint);
                else if (!_windowMode)
                {
                    if (!inner.Bounds.Contains(screenPoint))
                    {
                        if (_probe == null) RebuildChain(screenPoint);
                        else
                        {
                            // left an element but not the window: keep the ancestors that still hold the pointer until the lookup answers
                            int keep = _chain.FindLastIndex(c => c.Bounds.Contains(screenPoint));
                            _chain = _chain.Take(Math.Max(1, keep + 1)).ToList();
                            _chainIndex = _chain.Count - 1;
                            _walked = false;
                        }
                    }
                    if (_probe != null) { _chainPoint = screenPoint; _probe.Request(_chain[0].Handle, screenPoint); }
                }
            }
            RefreshOverlay();
            // Crosshair lines span the whole overlay: repaint their old and new strips.
            Invalidate(new Rectangle(0, _lastCross.Y - 1, Width, 3));
            Invalidate(new Rectangle(_lastCross.X - 1, 0, 3, Height));
            Invalidate(new Rectangle(0, p.Y - 1, Width, 3));
            Invalidate(new Rectangle(p.X - 1, 0, 3, Height));
            _lastCross = p;
        }

        private void RefreshOverlay()
        {
            var dirty = OverlayBounds();
            Invalidate(Rectangle.Union(dirty, _lastDirty));
            _lastDirty = dirty;
        }

        private Point _lastCross;

        private Rectangle FixedRect() => ToClient(CaptureGeometry.ClampFixed(ToScreen(_cursor), FixedSize, _monitors, _virtual));

        private void CycleFixedSize(int delta)
        {
            var sizes = CaptureGeometry.FixedSizes;
            int i = Array.FindIndex(sizes, s => s == FixedSize);
            i = i < 0 ? (delta > 0 ? 0 : sizes.Length - 1) : (i + delta + sizes.Length) % sizes.Length;
            FixedSize = sizes[i];
            Invalidate();
        }

        private Rectangle CurrentRect()
        {
            if (Mode == PickerMode.Fixed) return FixedRect();
            if (_dragging) return Normalize(_dragStart, _cursor);
            var h = Hover;
            return h != null ? ToClient(h.Bounds) : Rectangle.Empty;
        }

        private Rectangle OverlayBounds()
        {
            var r = CurrentRect();
            var b = r.IsEmpty ? new Rectangle(_cursor, Size.Empty) : r;
            b = Rectangle.Union(b, MagnifierRect());
            b = Rectangle.Union(b, LabelRect(r));
            b.Inflate(8, 8);
            return b;
        }

        // ---------- painting ----------
        private const int MagCells = 15, MagZoom = 8;
        private const int MagSize = MagCells * MagZoom;
        private const int LabelWidth = 560;

        private Rectangle MagnifierRect()
        {
            if (!_magnifier) return Rectangle.Empty;
            int x = _cursor.X + 24, y = _cursor.Y + 24;
            if (x + MagSize + 4 > Width) x = _cursor.X - 24 - MagSize;
            if (y + MagSize + 44 > Height) y = _cursor.Y - 24 - MagSize - 40;
            return new Rectangle(x, y, MagSize, MagSize + 40);
        }

        private Rectangle LabelRect(Rectangle sel)
        {
            if (sel.IsEmpty) return new Rectangle(_cursor.X + 12, _cursor.Y - 34 < 0 ? _cursor.Y + 12 : _cursor.Y - 34, LabelWidth, 24);
            int y = sel.Top - 30;
            if (y < 2) y = sel.Top + 6;
            return new Rectangle(sel.Left, y, LabelWidth, 24);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(_dimmed, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);

            for (int i = 0; i < _multi.Count; i++)
            {
                var box = _multi[i];
                var clear = Rectangle.Intersect(box, e.ClipRectangle);
                if (!clear.IsEmpty) g.DrawImage(_frozen, clear, clear, GraphicsUnit.Pixel);
                using (var pen = new Pen(Accent, 2)) g.DrawRectangle(pen, box.X, box.Y, box.Width - 1, box.Height - 1);
                DrawBadge(g, (i + 1).ToString(), box.Location);
            }

            var sel = CurrentRect();
            if (!sel.IsEmpty)
            {
                var clear = Rectangle.Intersect(sel, e.ClipRectangle);
                if (!clear.IsEmpty) g.DrawImage(_frozen, clear, clear, GraphicsUnit.Pixel);
                using (var pen = new Pen(Accent, 2)) g.DrawRectangle(pen, sel.X, sel.Y, sel.Width - 1, sel.Height - 1);
            }

            g.PixelOffsetMode = PixelOffsetMode.Default;
            using (var cross = new Pen(Color.FromArgb(180, Accent), 1) { DashStyle = DashStyle.Dash })
            {
                g.DrawLine(cross, 0, _cursor.Y, Width, _cursor.Y);
                g.DrawLine(cross, _cursor.X, 0, _cursor.X, Height);
            }

            DrawLabel(g, sel);
            if (_magnifier) DrawMagnifier(g);
        }

        private static void DrawBadge(Graphics g, string text, Point at)
        {
            using (var font = new Font("Segoe UI", 9f, FontStyle.Bold, GraphicsUnit.Point))
            {
                var size = g.MeasureString(text, font);
                var r = new RectangleF(at.X + 4, at.Y + 4, Math.Max(20, size.Width + 8), 20);
                using (var back = new SolidBrush(Accent)) g.FillRectangle(back, r);
                using (var fore = new SolidBrush(Color.White)) g.DrawString(text, font, fore, r.X + (r.Width - size.Width) / 2, r.Y + 2);
            }
        }

        private string LabelFor(Rectangle sel)
        {
            if (Mode == PickerMode.Fixed)
                return $"{FixedSize.Width} × {FixedSize.Height} · click to capture · Tab changes the size · arrows nudge";
            if (sel.IsEmpty)
            {
                if (Collecting) return _multi.Count == 0 ? "Drag areas to add them · Enter finishes" : $"{_multi.Count} area{(_multi.Count == 1 ? "" : "s")} · drag to add · Enter finishes · Backspace removes the last";
                if (!string.IsNullOrEmpty(Prompt)) return Prompt;
                return _windowMode ? "Window mode · Space for elements" : "Drag a region · click an element · wheel or Tab for the parent · Space for windows";
            }
            string size = $"{sel.Width} × {sel.Height}";
            if (_dragging) return size;
            var h = Hover;
            string what = h == null ? "" : !string.IsNullOrEmpty(h.Label) ? h.Label : (h.Title ?? "");
            string level = (!_windowMode && _chain.Count > 1) ? $"  ({_chainIndex + 1}/{_chain.Count})" : "";
            string more = Collecting ? $" · {_multi.Count} picked, Enter finishes" : "";
            return size + (what.Length == 0 ? "" : "  " + Trim(what, 44)) + level + more;
        }

        private void DrawLabel(Graphics g, Rectangle sel)
        {
            var r = LabelRect(sel);
            string text = LabelFor(sel);
            using (var font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point))
            {
                var size = g.MeasureString(text, font);
                var box = new Rectangle(r.X, r.Y, Math.Min(LabelWidth, (int)size.Width + 14), 24);
                using (var back = new SolidBrush(LabelBack)) g.FillRectangle(back, box);
                using (var fore = new SolidBrush(LabelText)) g.DrawString(text, font, fore, new RectangleF(box.X + 7, box.Y + 4, box.Width - 9, 18));
            }
        }

        private static string Trim(string s, int n) => s.Length <= n ? s : s.Substring(0, n - 1) + "…";

        private void DrawMagnifier(Graphics g)
        {
            var r = MagnifierRect();
            var src = new Rectangle(_cursor.X - MagCells / 2, _cursor.Y - MagCells / 2, MagCells, MagCells);
            var dest = new Rectangle(r.X, r.Y, MagSize, MagSize);
            using (var back = new SolidBrush(LabelBack)) g.FillRectangle(back, r);
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(_frozen, dest, src, GraphicsUnit.Pixel);
            g.PixelOffsetMode = PixelOffsetMode.Default;
            using (var grid = new Pen(Color.FromArgb(40, 255, 255, 255)))
            {
                for (int i = 1; i < MagCells; i++)
                {
                    g.DrawLine(grid, dest.X + i * MagZoom, dest.Y, dest.X + i * MagZoom, dest.Bottom);
                    g.DrawLine(grid, dest.X, dest.Y + i * MagZoom, dest.Right, dest.Y + i * MagZoom);
                }
            }
            int c = MagCells / 2 * MagZoom;
            using (var pen = new Pen(Accent, 2)) g.DrawRectangle(pen, dest.X + c, dest.Y + c, MagZoom, MagZoom);
            using (var border = new Pen(Accent, 1)) g.DrawRectangle(border, r.X, r.Y, r.Width - 1, r.Height - 1);

            Color px = (_cursor.X >= 0 && _cursor.Y >= 0 && _cursor.X < _frozen.Width && _cursor.Y < _frozen.Height) ? _frozen.GetPixel(_cursor.X, _cursor.Y) : Color.Black;
            string info = $"{_cursor.X + _virtual.X}, {_cursor.Y + _virtual.Y}\n#{px.R:X2}{px.G:X2}{px.B:X2}";
            using (var font = new Font("Consolas", 9f, FontStyle.Regular, GraphicsUnit.Point))
            using (var fore = new SolidBrush(LabelText))
                g.DrawString(info, font, fore, r.X + 6, r.Y + MagSize + 3);
            using (var swatch = new SolidBrush(px)) g.FillRectangle(swatch, r.Right - 22, r.Y + MagSize + 10, 14, 14);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _probe?.Dispose(); _probe = null; _dimmed.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
