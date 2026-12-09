using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Picky
{
    /// <summary>
    /// Everything the picker looks like: metrics, layout and painting. The window
    /// and the settings preview both drive this one class, so what the preview
    /// shows cannot drift from what a link actually opens.
    /// </summary>
    public class PickerView : IDisposable
    {
        /// <summary>
        /// Not scaled: on Windows 11 the desktop manager rounds the window at
        /// a fixed 8px, and the painted edge has to follow the same curve.
        /// </summary>
        const int Corner = 8;
        const int DesignTileRadius = 6;
        const int DesignRowH = 52;
        const int DesignHeaderH = 46;
        const int DesignPadX = 12;
        const int DesignIconSize = 24;
        const int DesignChipW = 20;
        const int DesignRowInset = 7;
        const int DesignEdgePad = 5;

        readonly double _scale;
        readonly int _tileRadius;
        readonly int _rowH;
        readonly int _headerH;
        readonly int _padX;
        readonly int _iconSize;
        readonly int _chipW;
        readonly int _rowInset;
        readonly int _edgePad;
        int _pad;
        int _rowX;

        readonly List<Target> _targets;
        readonly string _url;
        readonly AppConfig _cfg;

        Font _fLabel;
        Font _fSub;
        Font _fHost;
        Font _fChip;
        readonly int _labelH;
        readonly int _subH;

        bool _row;
        bool _labels;
        int _cellW;
        int _cellH;
        int _measuredHeaderH;
        int _w;
        int _h;

        /// <summary>Corner radius for the window region, where Windows does not round it.</summary>
        public int CornerRadius { get { return Corner; } }

        /// <summary>
        /// Set by the settings preview, which lists hidden entries too and draws
        /// them faded. The menu itself is never handed one.
        /// </summary>
        public bool MarkHidden { get; set; }

        public PickerView(List<Target> targets, string url, AppConfig cfg)
        {
            _targets = targets == null ? new List<Target>() : targets;
            _url = url;
            _cfg = cfg == null ? new AppConfig() : cfg;

            // Clamp defensively in case config was tampered with.
            double s = _cfg.PickerScale;
            if (s < 0.5) s = 0.5;
            if (s > 2.0) s = 2.0;
            _scale = s;

            _tileRadius = S(DesignTileRadius);
            _rowH = S(DesignRowH);
            _headerH = S(DesignHeaderH);
            _padX = S(DesignPadX);
            _iconSize = S(DesignIconSize);
            _chipW = S(DesignChipW);
            _rowInset = S(DesignRowInset);
            _edgePad = S(DesignEdgePad);

            // Sizes in pixels at the designed scale: 13.5 for a name, 11.5 for
            // the line under it, 12 for the address.
            _fLabel = MakeFont(13.5);
            _fSub = MakeFont(11.5);
            _fHost = MakeFont(12);
            // 8pt, as before: the shortcut digits, and the browser under a tile,
            // where "Microsoft Edge" has only a 94px tile to fit in.
            _fChip = MakeFont(32 / 3.0);

            // A two-line entry is centred as one block, so both heights are needed.
            _labelH = TextRenderer.MeasureText("Ag", _fLabel).Height;
            _subH = TextRenderer.MeasureText("Ag", _fSub).Height;
        }

        /// <summary>Scales a design-size pixel value by the configured scale.</summary>
        int S(int designPx)
        {
            return (int)Math.Round(designPx * _scale);
        }

        /// <summary>The family face at a design size in pixels, scaled like everything else.</summary>
        Font MakeFont(double designPx)
        {
            // Theme sizes are points; at the 96 DPI GDI reports here, a point is 4/3 px.
            return Theme.Font((float)(designPx * 0.75 * _scale), FontStyle.Regular);
        }

        public Size Size { get { return new Size(_w, _h); } }

        /// <summary>
        /// Picks the cell size for the configured layout and returns the size the
        /// picker needs. Every measurement lands here, so painting and hit-testing
        /// never need a special case for one of the four layout combinations.
        /// </summary>
        public Size Measure(int screenWidth)
        {
            _row = _cfg.IsRowLayout();
            _labels = _cfg.ShowLabels;

            int n = _targets.Count;
            if (n < 1) n = 1;

            SizeCells();
            int w = _row ? n * _cellW + _pad * 2 : (_labels ? _cellW : _cellW + _pad * 2);

            // A strip wider than the screen would be unusable, and clamping its
            // position only pushes the far end off the edge - so a machine that
            // cannot fit the row gets the list instead.
            if (_row && w > screenWidth - 48)
            {
                _row = false;
                SizeCells();
                w = _labels ? _cellW : _cellW + _pad * 2;
            }

            // Asked for the address, so make room for it rather than dropping it:
            // a dock of logos is never 200px wide on its own, which used to make
            // the setting look broken.
            if (_cfg.ShowHost && w < S(190)) w = S(190);

            _measuredHeaderH = _cfg.ShowHost ? (_labels && !_row ? _headerH : S(38)) : 0;

            _w = w;
            // Room made for the address is room around the strip, not after it.
            _rowX = _row ? (_w - n * _cellW) / 2 : (_labels ? 0 : (_w - _cellW) / 2);
            // The same gap above the cells as below them. Padding only the bottom
            // left the logos sitting visibly high in the window.
            _h = _measuredHeaderH + _pad * 2 + (_row ? _cellH : n * _cellH);
            return new Size(_w, _h);
        }

        void SizeCells()
        {
            // Each tile is already inset inside its cell, so the padding round the
            // outside has to match that inset or the first and last gap read wider
            // than the ones between.
            _pad = _labels ? _edgePad : S(2);

            if (_row)
            {
                _cellW = _labels ? S(94) : S(42);
                _cellH = _labels ? (_cfg.ShowBrowserName ? S(88) : S(72)) : S(42);
            }
            else
            {
                _cellW = _labels ? S(420) : S(42);
                _cellH = _labels ? _rowH : S(42);
            }
        }

        public Rectangle CellRect(int i)
        {
            int top = _measuredHeaderH + _pad;
            if (_row) return new Rectangle(_rowX + i * _cellW, top, _cellW, _cellH);
            if (_labels) return new Rectangle(0, top + i * _cellH, _w, _cellH);
            // The dock gets the same gap at its sides as above and below it.
            return new Rectangle(_rowX, top + i * _cellH, _cellW, _cellH);
        }

        /// <summary>The tile entry i is drawn on, inset inside its cell.</summary>
        public Rectangle TileRect(int i)
        {
            return Rectangle.Round(TileFill(CellRect(i)));
        }

        /// <summary>The tile inside cell r: what is shaded, ringed and washed out.</summary>
        RectangleF TileFill(Rectangle r)
        {
            // Twice the inset, never S(4): each S() rounds on its own, so at
            // 0.8 the pair came out 2 and 3 and every tile sat a pixel low and
            // right of centre.
            int ins = S(2);
            return (_row || !_labels)
                ? new RectangleF(r.X + ins, r.Y + ins, r.Width - ins * 2, r.Height - ins * 2)
                : new RectangleF(_rowInset, r.Y + ins, _w - _rowInset * 2, r.Height - ins * 2);
        }

        public int IndexAt(Point p)
        {
            for (int i = 0; i < _targets.Count; i++)
            {
                if (CellRect(i).Contains(p)) return i;
            }
            return -1;
        }

        public void Paint(Graphics g, int sel, int hover)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // Filling the rounded path rather than clearing the whole surface lets
            // the preview render onto a transparent bitmap with the same code the
            // window uses, where Windows or the region clips the corners instead.
            using (GraphicsPath p = Theme.Rounded(new RectangleF(0, 0, _w, _h), Corner))
            using (SolidBrush b = new SolidBrush(Theme.Popover))
                g.FillPath(b, p);

            if (_measuredHeaderH > 0) DrawHeader(g);

            for (int i = 0; i < _targets.Count; i++)
                DrawCell(g, i, sel, hover);

            // Hairline edge along the rounded outline. On Windows 11 the desktop
            // manager draws its border in the same colour over it, so the popup
            // and the preview, which has no such border, look the same.
            using (GraphicsPath p = Theme.Rounded(new RectangleF(0.5f, 0.5f, _w - 1f, _h - 1f), Corner))
            using (Pen bp = new Pen(Theme.PopoverEdge, 1f))
                g.DrawPath(bp, p);
        }

        void DrawHeader(Graphics g)
        {
            string host = AppConfig.GetHost(_url);
            if (string.IsNullOrEmpty(host)) host = _url;

            TextFormatFlags f = TextFormatFlags.Left | TextFormatFlags.VerticalCenter
                              | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

            // Context, not a choice: muted, so the eye goes to the rows.
            Rectangle r = new Rectangle(_padX + S(6), 0, _w - (_padX + S(6)) * 2, _measuredHeaderH);
            TextRenderer.DrawText(g, host, _fHost, r, Theme.Dim, f);

            using (Pen p = new Pen(Theme.Line, 1f))
                g.DrawLine(p, _padX, _measuredHeaderH - 1, _w - _padX, _measuredHeaderH - 1);
        }

        void DrawCell(Graphics g, int i, int sel, int hover)
        {
            Rectangle r = CellRect(i);
            bool selected = (i == sel);
            bool hovered = (i == hover);

            // A logo with no text beside it needs a container of its own, or it
            // floats on the background with nothing to say where the click lands.
            bool always = !_labels;

            RectangleF fill = TileFill(r);

            if (always || selected || hovered)
            {
                Color shade = selected ? Theme.AccentWash : (hovered ? Theme.HoverWash : Theme.Field);
                using (GraphicsPath p = Theme.Rounded(fill, _tileRadius))
                using (SolidBrush b = new SolidBrush(shade))
                    g.FillPath(b, p);

                // The selection is what Enter opens, so it is ringed as well as
                // tinted: it has to read at a glance beside a row the pointer is on.
                if (selected)
                {
                    RectangleF ring = new RectangleF(fill.X + 0.5f, fill.Y + 0.5f, fill.Width - 1f, fill.Height - 1f);
                    using (GraphicsPath p = Theme.Rounded(ring, _tileRadius - 0.5f))
                    using (Pen pen = new Pen(Theme.Accent, 1f))
                        g.DrawPath(pen, p);
                }
            }

            if (_row && _labels) DrawTile(g, i, r, selected);
            else if (_labels) DrawListRow(g, i, r, selected);
            else DrawIconOnly(g, i, r, selected);

            if (!IsMuted(i)) return;

            // Washed out rather than left off, so it can be found here and shown
            // again. Kept to the tile: the preview paints onto a transparent
            // bitmap, and anything past the menu's rounded edge would show.
            using (GraphicsPath p = Theme.Rounded(fill, _tileRadius))
            using (SolidBrush b = new SolidBrush(Color.FromArgb(170, Theme.Popover)))
                g.FillPath(b, p);

            // On top of the wash, so the mark is the one thing on the entry
            // that still reads clearly. The dock has no room for one.
            Rectangle box = MarkBox(r);
            if (box.IsEmpty) return;
            float m = S(14);
            DrawHiddenMark(g, new RectangleF(
                box.X + (box.Width - m) / 2f, box.Y + (box.Height - m) / 2f, m, m), Theme.Dim);
        }

        /// <summary>An entry the preview lists only so it can be shown again.</summary>
        bool IsMuted(int i)
        {
            return MarkHidden && _cfg.IsHidden(_targets[i].Id);
        }

        /// <summary>
        /// The number key entry i answers to in the real menu, counting from 0,
        /// or -1 for none. Hidden entries are not in that menu, so the digits
        /// skip them rather than leave a gap.
        /// </summary>
        int Shortcut(int i)
        {
            if (!MarkHidden) return i;
            if (IsMuted(i)) return -1;
            int k = 0;
            for (int j = 0; j < i; j++)
            {
                if (!IsMuted(j)) k++;
            }
            return k;
        }

        /// <summary>
        /// Where a labelled entry prints its shortcut digit, and a hidden one
        /// its mark instead. Empty for the dock, which has neither.
        /// </summary>
        Rectangle MarkBox(Rectangle r)
        {
            if (!_labels) return Rectangle.Empty;
            if (_row) return new Rectangle(r.Right - S(20), r.Y + S(4), S(16), S(16));
            return Rectangle.Round(new RectangleF(
                _w - _padX - _chipW - S(4), r.Y + (r.Height - _chipW) / 2f, _chipW, _chipW));
        }

        /// <summary>
        /// An eye with a slash through it: the usual sign for something kept
        /// out of sight, and it reads at the size of a digit.
        /// </summary>
        void DrawHiddenMark(Graphics g, RectangleF box, Color ink)
        {
            float pw = Math.Max(1f, (float)(1.2 * _scale));
            // Inset by half the pen, so the stroke stays inside the box.
            float h = box.Height * 0.6f;
            RectangleF eye = new RectangleF(box.X + pw / 2f, box.Y + (box.Height - h) / 2f,
                box.Width - pw, h);
            float pupil = h * 0.25f;
            float cx = box.X + box.Width / 2f;
            float cy = box.Y + box.Height / 2f;

            using (Pen p = new Pen(ink, pw))
            using (SolidBrush b = new SolidBrush(ink))
            {
                g.DrawEllipse(p, eye);
                g.FillEllipse(b, cx - pupil, cy - pupil, pupil * 2f, pupil * 2f);
                g.DrawLine(p, box.X + pw / 2f, box.Y + pw / 2f, box.Right - pw / 2f, box.Bottom - pw / 2f);
            }
        }

        /// <summary>
        /// A browser with no profiles of its own - Firefox, or one known only
        /// from its registration with Windows - is its own name. Printing the
        /// browser under it would say the same word twice.
        /// </summary>
        static bool SingleProfile(Target t)
        {
            return string.Equals(t.ProfileLabel, t.BrowserName, StringComparison.Ordinal);
        }

        void DrawIcon(Graphics g, Target t, Rectangle box)
        {
            if (t.Image == null) return;
            try
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(t.Image, box);
            }
            catch { }
        }

        /// <summary>Logo alone: a dock, as tight as the artwork allows.</summary>
        void DrawIconOnly(Graphics g, int i, Rectangle r, bool selected)
        {
            // No shortcut digit here. Printing one needs a band of its own under
            // every logo, and that band was most of the height of a mode whose
            // whole point is to be small. The number keys still launch.
            int size = S(28);
            DrawIcon(g, _targets[i], new Rectangle(
                r.X + (r.Width - size) / 2, r.Y + (r.Height - size) / 2, size, size));
        }

        /// <summary>Logo above a centred name - the horizontal strip with labels.</summary>
        void DrawTile(Graphics g, int i, Rectangle r, bool selected)
        {
            Target t = _targets[i];
            int size = S(34);

            DrawIcon(g, t, new Rectangle(r.X + (r.Width - size) / 2, r.Y + S(10), size, size));

            // No side padding: centred text keeps clear of the tile's edge anyway,
            // and those few pixels are what a browser's full name needs here.
            TextFormatFlags f = TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis
                              | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

            int nameY = S(48);
            int m = S(6);
            TextRenderer.DrawText(g, t.ProfileLabel, _fLabel,
                new Rectangle(r.X + m, r.Y + nameY, r.Width - m * 2, _labelH), Theme.Text, f);

            // Left empty rather than centring the name alone, so every name in
            // the strip stays on one line with its neighbours.
            if (_cfg.ShowBrowserName && !SingleProfile(t))
                TextRenderer.DrawText(g, t.BrowserName, _fChip,
                    new Rectangle(r.X + m, r.Y + S(66), r.Width - m * 2, S(16)), Theme.Dim, f);

            // Counted the way the real menu counts. A hidden entry has no key;
            // DrawCell puts its mark here instead.
            int k = Shortcut(i);
            if (k < 0 || k >= 9) return;
            TextRenderer.DrawText(g, (k + 1).ToString(), _fChip,
                MarkBox(r), selected ? Theme.Dim : Theme.Dimmer,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        /// <summary>Logo, name and account on one line - the vertical list.</summary>
        void DrawListRow(Graphics g, int i, Rectangle r, bool selected)
        {
            Target t = _targets[i];

            int x = _padX + S(6);
            DrawIcon(g, t, new Rectangle(x, r.Y + (r.Height - _iconSize) / 2, _iconSize, _iconSize));
            x += _iconSize + S(12);

            int chipSpace = _chipW + S(10);
            int textW = _w - x - _padX - chipSpace;

            TextFormatFlags f = TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;

            // The second line is whichever of the browser and the account is
            // wanted and present; with neither, the name takes the row alone.
            // A browser that is its own name never repeats it there.
            string second = _cfg.ShowBrowserName && !SingleProfile(t) ? t.BrowserName : null;
            if (!string.IsNullOrEmpty(t.Subtitle))
            {
                second = string.IsNullOrEmpty(second)
                    ? t.Subtitle : second + "  \u00B7  " + t.Subtitle;
            }

            if (string.IsNullOrEmpty(second))
            {
                TextRenderer.DrawText(g, t.ProfileLabel, _fLabel,
                    new Rectangle(x, r.Y, textW, r.Height), Theme.Text,
                    f | TextFormatFlags.VerticalCenter);
            }
            else
            {
                // Both lines centred in the row as one block.
                int top = r.Y + (r.Height - _labelH - _subH) / 2;
                TextRenderer.DrawText(g, t.ProfileLabel, _fLabel,
                    new Rectangle(x, top, textW, _labelH), Theme.Text, f);
                TextRenderer.DrawText(g, second, _fSub,
                    new Rectangle(x, top + _labelH, textW, _subH), Theme.Dim, f);
            }

            // Counted the way the real menu counts. A hidden entry has no key;
            // DrawCell puts its mark here instead.
            int k = Shortcut(i);
            if (k >= 0 && k < 9)
            {
                TextFormatFlags fn = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
                                   | TextFormatFlags.NoPrefix;
                TextRenderer.DrawText(g, (k + 1).ToString(), _fChip,
                    MarkBox(r), selected ? Theme.Dim : Theme.Dimmer, fn);
            }
        }

        public void Dispose()
        {
            if (_fLabel != null) { _fLabel.Dispose(); _fLabel = null; }
            if (_fSub != null) { _fSub.Dispose(); _fSub = null; }
            if (_fHost != null) { _fHost.Dispose(); _fHost = null; }
            if (_fChip != null) { _fChip.Dispose(); _fChip = null; }
        }
    }

    /// <summary>
    /// The settings preview: the real picker, rendered to a bitmap and scaled to
    /// the width on offer. Anything taller than the box is simply cut off, which
    /// keeps the logos at a readable size instead of shrinking a long list to dots.
    /// </summary>
    public class PickerPreview : Control
    {
        const string Sample = "https://example.com";

        List<Target> _targets;
        AppConfig _cfg;
        PickerView _view;
        Size _pickerSize;
        ActionMenu _menu;

        int _hover = -1;
        int _drag = -1;
        bool _dragging;
        Point _down;

        // The entry the open right-click menu acts on, -1 while none is open.
        int _menuFor = -1;
        // What the menu's action does, set each time it opens: the menu is reused.
        string _menuId;
        bool _menuHides;

        /// <summary>Raised once a drag has actually changed the order.</summary>
        public event EventHandler Reordered;

        /// <summary>Raised after an entry was hidden from the menu or shown again.</summary>
        public event EventHandler HiddenChanged;

        /// <summary>What the menu measures right now, so the host can hand the
        /// preview exactly that much room and show it at life size.</summary>
        public Size PickerSize { get { return _pickerSize; } }

        public PickerPreview()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint
                   | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Card;
        }

        public void Bind(List<Target> targets, AppConfig cfg)
        {
            _targets = targets;
            _cfg = cfg;

            if (_view != null) { _view.Dispose(); _view = null; }
            _pickerSize = Size.Empty;

            if (_targets != null && _targets.Count > 0 && _cfg != null)
            {
                // Kept rather than rebuilt per paint: the same instance answers
                // both what to draw and which entry the pointer is over.
                _view = new PickerView(_targets, Sample, _cfg);
                // Hidden entries stay in the preview, faded, so they can be shown again.
                _view.MarkHidden = true;
                _pickerSize = _view.Measure(Screen.PrimaryScreen.WorkingArea.Width);
            }
            Invalidate();
        }

        /// <summary>How much the menu is shrunk to fit the room on offer.</summary>
        float Scale()
        {
            if (_pickerSize.Width < 1 || _pickerSize.Height < 1) return 1f;
            return Math.Min(1f, Math.Min(
                ClientSize.Width / (float)_pickerSize.Width,
                ClientSize.Height / (float)_pickerSize.Height));
        }

        int OffsetX(float scale)
        {
            return (ClientSize.Width - (int)Math.Round(_pickerSize.Width * scale)) / 2;
        }

        /// <summary>
        /// Centred down the box as well as across it. Pinned to the top, a menu
        /// smaller than the space it was given piled all its slack underneath,
        /// which reads as uneven padding around the menu itself.
        /// </summary>
        int OffsetY(float scale)
        {
            return (ClientSize.Height - (int)Math.Round(_pickerSize.Height * scale)) / 2;
        }

        /// <summary>Control point to a point inside the menu it is showing.</summary>
        int IndexAt(Point p)
        {
            if (_view == null) return -1;
            float s = Scale();
            if (s <= 0f) return -1;
            return _view.IndexAt(new Point(
                (int)((p.X - OffsetX(s)) / s), (int)((p.Y - OffsetY(s)) / s)));
        }

        /// <summary>An entry's tile in this control's coordinates, scaled and
        /// offset the same way the menu is painted.</summary>
        Rectangle TileOnControl(int i)
        {
            if (_view == null) return Rectangle.Empty;
            float s = Scale();
            Rectangle tile = _view.TileRect(i);
            return new Rectangle(
                OffsetX(s) + (int)Math.Round(tile.X * s),
                OffsetY(s) + (int)Math.Round(tile.Y * s),
                (int)Math.Round(tile.Width * s),
                (int)Math.Round(tile.Height * s));
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            _drag = IndexAt(e.Location);
            _down = e.Location;
            _dragging = false;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = IndexAt(e.Location);

            if (_drag >= 0 && e.Button == MouseButtons.Left)
            {
                // A few pixels of slack, so a click that wobbles is not a drag.
                if (!_dragging
                    && Math.Abs(e.X - _down.X) < 4 && Math.Abs(e.Y - _down.Y) < 4) return;

                _dragging = true;
                Cursor = Cursors.SizeAll;

                if (i >= 0 && i != _drag && _targets != null && _drag < _targets.Count)
                {
                    Target moved = _targets[_drag];
                    _targets.RemoveAt(_drag);
                    _targets.Insert(i, moved);
                    _drag = i;
                    Invalidate();
                }
                return;
            }

            if (i != _hover)
            {
                _hover = i;
                Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
                Invalidate();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);

            if (e.Button == MouseButtons.Right)
            {
                int i = IndexAt(e.Location);
                if (i < 0 || _targets == null || _cfg == null || i >= _targets.Count) return;

                // Taken now, so the click acts on the entry that was right-clicked.
                Target t = _targets[i];
                bool hidden = _cfg.IsHidden(t.Id);

                // The menu always keeps at least one entry, so the last one
                // still showing cannot be hidden.
                bool last = false;
                if (!hidden)
                {
                    int shown = 0;
                    foreach (Target x in _targets)
                    {
                        if (!_cfg.IsHidden(x.Id)) shown++;
                    }
                    last = shown <= 1;
                }

                if (_menu == null)
                {
                    _menu = new ActionMenu(Font);
                    // Once the menu goes away, nothing is held lit for it any more.
                    _menu.Closed += delegate { _menuFor = -1; Invalidate(); };
                    // Acts on whichever entry the menu was last opened for.
                    _menu.Chosen += delegate
                    {
                        _cfg.SetHidden(_menuId, _menuHides);
                        if (HiddenChanged != null) HiddenChanged(this, EventArgs.Empty);
                    };
                }

                // Names the entry, so the menu says which one it acts on.
                string name = string.IsNullOrEmpty(t.ProfileLabel) ? t.BrowserName : t.ProfileLabel;
                _menu.Set(hidden ? "Show " + name : "Hide " + name, !last);
                _menuId = t.Id;
                _menuHides = !hidden;

                _menuFor = i;
                Invalidate();

                // Centred under a logo, or under the row's left edge in the list,
                // so it lines up with what it acts on and never covers the names.
                Rectangle tile = TileOnControl(i);
                Point at = e.Location;
                if (!tile.IsEmpty)
                {
                    Size ms = _menu.GetPreferredSize(Size.Empty);
                    bool sideBySide = _cfg.IsRowLayout() || !_cfg.ShowLabels;
                    int x = sideBySide ? tile.Left + (tile.Width - ms.Width) / 2 : tile.Left;
                    at = new Point(x, tile.Bottom + 4);
                }
                _menu.Show(this, at);
                return;
            }

            bool moved = _dragging;

            _drag = -1;
            _dragging = false;
            Cursor = IndexAt(e.Location) >= 0 ? Cursors.Hand : Cursors.Default;

            if (moved && Reordered != null) Reordered(this, EventArgs.Empty);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_dragging) return;   // keep the held entry lit while dragging out
            _hover = -1;
            Cursor = Cursors.Default;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            using (SolidBrush b = new SolidBrush(Theme.Card))
                g.FillRectangle(b, ClientRectangle);

            if (_view == null || _targets == null || _targets.Count == 0)
            {
                TextRenderer.DrawText(g, "No browsers found", Font, ClientRectangle, Theme.Dimmer,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            Size s = _pickerSize;
            if (s.Width < 1 || s.Height < 1) return;

            // The real menu starts on its first entry, and hidden ones are not
            // in it - so that is the first one still showing.
            int sel = 0;
            if (_dragging) sel = _drag;
            else
            {
                for (int i = 0; i < _targets.Count; i++)
                {
                    if (!_cfg.IsHidden(_targets[i].Id)) { sel = i; break; }
                }
            }

            using (Bitmap bmp = new Bitmap(s.Width, s.Height))
            {
                using (Graphics bg = Graphics.FromImage(bmp))
                {
                    bg.Clear(Color.Transparent);
                    // The entry a menu is open for stays lit, so it is clear which one it acts on.
                    _view.Paint(bg, sel, _menuFor >= 0 ? _menuFor : _hover);
                }

                // Life size whenever it fits, and only ever scaled down - a
                // preview that cropped the last entries answers the wrong question.
                float scale = Scale();
                int w = (int)Math.Round(s.Width * scale);
                int h = (int)Math.Round(s.Height * scale);

                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(bmp, new Rectangle(OffsetX(scale), OffsetY(scale), w, h));
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _view != null) { _view.Dispose(); _view = null; }
            if (disposing && _menu != null) { _menu.Dispose(); _menu = null; }
            base.Dispose(disposing);
        }
    }
}
