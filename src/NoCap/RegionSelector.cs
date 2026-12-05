using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Windows.Forms;

namespace NoCap
{
    /// <summary>
    /// Full-screen region picker over a frozen copy of every monitor. Drag to select, click to take the
    /// highlighted window or control, Space for whole windows only, arrow keys nudge the pointer by a pixel
    /// (Shift: 10), Enter starts or ends a selection, Esc or right-click cancels.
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
        private Point _dragStart;
        private Point _cursor;
        private SnapTarget _hover;
        private Rectangle _lastDirty = Rectangle.Empty;

        private static readonly Color Accent = Color.FromArgb(0x08, 0xB9, 0xF2);
        private static readonly Color LabelBack = Color.FromArgb(235, 0x0d, 0x11, 0x19);
        private static readonly Color LabelText = Color.FromArgb(0xe6, 0xed, 0xf8);

        public Rectangle SelectedRegion { get; private set; } = Rectangle.Empty;   // screen coordinates
        public Bitmap SelectedImage { get; private set; }
        public string SelectedTitle { get; private set; } = "";

        public RegionSelector(Bitmap frozen, Rectangle virtualBounds, bool showMagnifier, bool startInWindowMode = false)
        {
            _frozen = frozen;
            _virtual = virtualBounds;
            _magnifier = showMagnifier;
            _windowMode = startInWindowMode;
            _targets = ScreenCapture.SnapTargets();
            _dimmed = MakeDimmed(frozen);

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
            var p = PointToClient(Cursor.Position);
            UpdateCursor(p);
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
            BeginDrag(e.Location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !_dragging) return;
            EndDrag(e.Location);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int step = e.Shift ? 10 : 1;
            switch (e.KeyCode)
            {
                case Keys.Escape: Cancel(); break;
                case Keys.Space:
                    _windowMode = !_windowMode;
                    UpdateCursor(_cursor, force: true);
                    Invalidate();
                    break;
                case Keys.Left: Nudge(-step, 0); break;
                case Keys.Right: Nudge(step, 0); break;
                case Keys.Up: Nudge(0, -step); break;
                case Keys.Down: Nudge(0, step); break;
                case Keys.Enter:
                    if (_dragging) EndDrag(_cursor); else BeginDrag(_cursor);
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

        private void BeginDrag(Point p)
        {
            _dragging = true;
            _dragStart = p;
            UpdateCursor(p, force: true);
        }

        private void EndDrag(Point p)
        {
            _dragging = false;
            var rect = Normalize(_dragStart, p);
            if (rect.Width < 3 && rect.Height < 3)
            {
                // A click: take the highlighted window or control.
                if (_hover == null) { Invalidate(); return; }
                rect = ToClient(_hover.Bounds);
                SelectedTitle = _hover.Title ?? "";
            }
            Finish(rect);
        }

        private void Finish(Rectangle clientRect)
        {
            clientRect.Intersect(new Rectangle(0, 0, _frozen.Width, _frozen.Height));
            if (clientRect.Width < 1 || clientRect.Height < 1) { Cancel(); return; }
            SelectedImage = _frozen.Clone(clientRect, PixelFormat.Format32bppArgb);
            SelectedRegion = new Rectangle(clientRect.X + _virtual.X, clientRect.Y + _virtual.Y, clientRect.Width, clientRect.Height);
            DialogResult = DialogResult.OK;
            Close();
        }

        private void Cancel()
        {
            DialogResult = DialogResult.Cancel;
            Close();
        }

        private Rectangle ToClient(Rectangle screen) => new Rectangle(screen.X - _virtual.X, screen.Y - _virtual.Y, screen.Width, screen.Height);

        private static Rectangle Normalize(Point a, Point b) =>
            Rectangle.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X) + 1, Math.Max(a.Y, b.Y) + 1);

        private void UpdateCursor(Point p, bool force = false)
        {
            if (!force && p == _cursor) return;
            _cursor = p;
            _hover = null;
            if (!_dragging)
            {
                var screenPoint = new Point(p.X + _virtual.X, p.Y + _virtual.Y);
                _hover = _targets.FirstOrDefault(t => (!_windowMode || t.IsTopLevel) && t.Bounds.Contains(screenPoint));
            }
            var dirty = OverlayBounds();
            Invalidate(Rectangle.Union(dirty, _lastDirty));
            // Crosshair lines span the whole overlay: repaint their old and new strips.
            Invalidate(new Rectangle(0, _lastCross.Y - 1, Width, 3));
            Invalidate(new Rectangle(_lastCross.X - 1, 0, 3, Height));
            Invalidate(new Rectangle(0, p.Y - 1, Width, 3));
            Invalidate(new Rectangle(p.X - 1, 0, 3, Height));
            _lastCross = p;
            _lastDirty = dirty;
        }

        private Point _lastCross;

        private Rectangle CurrentRect() => _dragging ? Normalize(_dragStart, _cursor) : (_hover != null ? ToClient(_hover.Bounds) : Rectangle.Empty);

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
            if (sel.IsEmpty) return Rectangle.Empty;
            int y = sel.Top - 30;
            if (y < 2) y = sel.Top + 6;
            return new Rectangle(sel.Left, y, 260, 24);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(_dimmed, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);

            var sel = CurrentRect();
            if (!sel.IsEmpty)
            {
                var clear = Rectangle.Intersect(sel, e.ClipRectangle);
                if (!clear.IsEmpty) g.DrawImage(_frozen, clear, clear, GraphicsUnit.Pixel);
                using (var pen = new Pen(Accent, 2))
                    g.DrawRectangle(pen, sel.X, sel.Y, sel.Width - 1, sel.Height - 1);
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

        private void DrawLabel(Graphics g, Rectangle sel)
        {
            var r = LabelRect(sel);
            if (r.IsEmpty)
            {
                r = new Rectangle(_cursor.X + 12, _cursor.Y - 34, 260, 24);
                if (r.Y < 0) r.Y = _cursor.Y + 12;
            }
            string mode = _windowMode ? "Window mode · Space for region" : "Drag a region · click a window · Space for windows";
            string text = sel.IsEmpty ? mode : $"{sel.Width} × {sel.Height}" + (_dragging ? "" : (string.IsNullOrEmpty(_hover?.Title) ? "" : "  " + Trim(_hover.Title, 28)));
            using (var font = new Font("Segoe UI", 9f, FontStyle.Regular, GraphicsUnit.Point))
            {
                var size = g.MeasureString(text, font);
                var box = new Rectangle(r.X, r.Y, (int)size.Width + 14, 24);
                using (var back = new SolidBrush(LabelBack)) g.FillRectangle(back, box);
                using (var fore = new SolidBrush(LabelText)) g.DrawString(text, font, fore, box.X + 7, box.Y + 4);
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
            if (disposing) _dimmed.Dispose();
            base.Dispose(disposing);
        }
    }
}
