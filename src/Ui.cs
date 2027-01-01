using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Namp
{
    static class Theme
    {
        public static readonly Color Page = Hex("#F5F5F3");
        public static readonly Color Card = Color.White;
        public static readonly Color Border = Hex("#E7E5E4");
        public static readonly Color Hover = Hex("#EEEDEA");
        public static readonly Color Text = Hex("#1C1917");
        public static readonly Color Muted = Hex("#78716C");
        public static readonly Color Faint = Hex("#A8A29E");
        public static readonly Color Accent = Hex("#EA580C");
        public static readonly Color AccentHover = Hex("#C2410C");
        public static readonly Color AccentSoft = Hex("#FFF1E8");
        public static readonly Color Dark = Hex("#1C1917");
        public static readonly Color DarkHover = Hex("#44403C");
        public static readonly Color Green = Hex("#16A34A");
        public static readonly Color GreenSoft = Hex("#DCFCE7");
        public static readonly Color Red = Hex("#DC2626");
        public static readonly Color RedSoft = Hex("#FEE2E2");
        public static readonly Color Amber = Hex("#B45309");
        public static readonly Color AmberSoft = Hex("#FEF3C7");
        public static readonly Color Blue = Hex("#2563EB");
        public static readonly Color BlueSoft = Hex("#E0ECFF");
        public static readonly Color GraySoft = Hex("#F1F0EE");
        public static readonly Color RowHover = Hex("#FAFAF9");
        public static readonly Color Track = Hex("#D6D3D1");

        public static readonly Font Base = new Font("Segoe UI", 9.75f);
        public static readonly Font Semi = new Font("Segoe UI Semibold", 9.75f);
        public static readonly Font Small = new Font("Segoe UI", 8.75f);
        public static readonly Font H2 = new Font("Segoe UI Semibold", 11.5f);
        public static readonly Font SmallSemi = new Font("Segoe UI Semibold", 8.75f);
        public static readonly Font Title = new Font("Segoe UI Semilight", 21f);
        public static readonly Font Brand = new Font("Segoe UI Semibold", 13.5f);
        public static readonly Font Mono = new Font("Consolas", 9.5f);
        public static readonly Font Icon = IconFont(11f);
        public static readonly Font IconBig = IconFont(14f);
        public static readonly Font IconSmall = IconFont(8f);

        /// <summary>Base for text boxes. Windows rounds their font size down but all other text up, so this one has the exact pixel size.</summary>
        public static readonly Font Field = FieldFont();

        static Font FieldFont()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
                return new Font(Base.FontFamily, (float)Math.Ceiling(Base.SizeInPoints * g.DpiY / 72f - 0.01f), GraphicsUnit.Pixel);
        }

        static Font IconFont(float size)
        {
            foreach (var name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
            {
                var f = new Font(name, size);
                if (f.Name == name) return f;
            }
            return new Font("Segoe UI Symbol", size);
        }

        static Color Hex(string h) { return ColorTranslator.FromHtml(h); }
    }

    /// <summary>Fluent icon code points.</summary>
    static class Glyph
    {
        public const string Home = "", Globe = "", Database = "", Logs = "", Settings = "";
        public const string Play = "", Stop = "", Open = "", Folder = "", Add = "", Delete = "";
        public const string Restore = "", Backup = "", Lock = "", Activity = "", Refresh = "", Doc = "";
        public const string Check = "\uE73E", ChevronDown = "\uE70D", Warning = "\uE7BA", Info = "\uE946", Question = "\uE9CE", Done = "\uE930";
        public const string Copy = "\uE8C8", Phone = "\uE8EA", Forward = "\uE8AB", Undo = "\uE7A7", Clock = "\uE823", Explorer = "\uEC50";
    }

    enum BtnKind { Soft, Primary, Dark, Tint, Danger }

    static class Ui
    {
        public static float Scale = 1f;
        public static int S(int v) { return (int)Math.Round(v * Scale); }
        public static Padding P(int l, int t, int r, int b) { return new Padding(S(l), S(t), S(r), S(b)); }
        public static Padding P(int all) { return new Padding(S(all)); }

        public static GraphicsPath Round(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>Paints a button; glyph and the drop-down arrow are optional.</summary>
        public static void PaintButton(Graphics g, Rectangle r, string text, Font font, string glyph, bool drop, BtnKind kind, bool hover, bool down, bool enabled, bool center)
        {
            Color fill, fore, stroke;
            switch (kind)
            {
                case BtnKind.Primary: fill = hover ? Theme.AccentHover : Theme.Accent; fore = Color.White; stroke = fill; break;
                case BtnKind.Dark: fill = hover ? Theme.DarkHover : Theme.Dark; fore = Color.White; stroke = fill; break;
                case BtnKind.Tint: fill = hover ? ColorTranslator.FromHtml("#FFE2D1") : Theme.AccentSoft; fore = hover ? Theme.AccentHover : Theme.Accent; stroke = fill; break;
                case BtnKind.Danger: fill = hover ? ColorTranslator.FromHtml("#B91C1C") : Theme.Red; fore = Color.White; stroke = fill; break;
                default: fill = hover ? Theme.Hover : Color.White; fore = Theme.Text; stroke = Theme.Border; break;
            }
            if (down) fill = ControlPaint.Dark(fill, 0.03f);
            if (!enabled) { fill = Theme.GraySoft; fore = Theme.Faint; stroke = Theme.GraySoft; }
            var smooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f), S(8)))
            {
                using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                using (var p = new Pen(stroke)) g.DrawPath(p, path);
            }
            g.SmoothingMode = smooth;

            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping;
            int icon = glyph != null ? S(24) : 0, arrow = drop ? S(18) : 0;
            int w = TextRenderer.MeasureText(g, text, font, r.Size, flags).Width;
            int x = center ? r.X + Math.Max(S(4), (r.Width - w - icon - arrow) / 2) : r.X + S(13);
            if (glyph != null) TextRenderer.DrawText(g, glyph, Theme.Icon, new Rectangle(x, r.Y, S(18), r.Height), fore, flags | TextFormatFlags.HorizontalCenter);
            TextRenderer.DrawText(g, text, font, new Rectangle(x + icon, r.Y, w + S(4), r.Height), fore, flags);
            if (drop) TextRenderer.DrawText(g, Glyph.ChevronDown, Theme.IconSmall, new Rectangle(x + icon + w + S(8), r.Y + S(1), S(12), r.Height), kind == BtnKind.Soft ? Theme.Muted : fore, flags);
        }

        static readonly Dictionary<Font, int> lineHeights = new Dictionary<Font, int>();

        /// <summary>Height one line of text really needs. Font.Height is too small on enlarged screens and cuts off letters like g and p.</summary>
        public static int LineHeight(Font font)
        {
            int h;
            if (!lineHeights.TryGetValue(font, out h))
                lineHeights[font] = h = TextRenderer.MeasureText("Ag", font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Height;
            return h;
        }

        /// <summary>Slim scroll bar. Returns where its handle is (empty when everything fits).</summary>
        public static Rectangle PaintThumb(Graphics g, Rectangle track, int total, int view, int offset, bool strong)
        {
            if (total <= view || view <= 0) return Rectangle.Empty;
            int h = Math.Min(track.Height, Math.Max(S(28), (int)((long)track.Height * view / total)));
            var r = new Rectangle(track.Left, track.Top + (int)((long)(track.Height - h) * offset / (total - view)), track.Width, h);
            var smooth = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Round(r, track.Width / 2f))
            using (var b = new SolidBrush(strong ? Theme.Faint : Theme.Track)) g.FillPath(b, path);
            g.SmoothingMode = smooth;
            return r;
        }

        public static Label Lbl(string text, Font font, Color color)
        {
            return new Label { Text = text, Font = font, ForeColor = color, AutoSize = true, Margin = P(0, 0, 0, 4), BackColor = Color.Transparent, UseMnemonic = false };
        }

        /// <summary>Rounded text input. Returns the container; the TextBox comes out via the out parameter.</summary>
        public static Control Input(string cue, out TextBox box)
        {
            var wrap = new RoundPanel { Radius = S(8), Margin = P(0, 0, 8, 0), Height = S(34), BackColor = Color.White };
            var tb = new InputBox { Cue = cue, AccessibleName = cue };
            PutInto(wrap, tb, S(10));
            box = tb;
            return wrap;
        }

        /// <summary>Text box inside a field: its text is level with the buttons and lists beside it, and the whole field reacts to a click.</summary>
        public static void PutInto(RoundPanel field, TextBox box, int left)
        {
            int line = LineHeight(Theme.Base), top = (field.Height - line) / 2;
            field.Padding = new Padding(left, top, S(10), field.Height - top - line - 2);
            field.Cursor = Cursors.IBeam;
            field.MouseDown += (s, e) => box.Focus();
            box.AutoSize = false;
            box.BorderStyle = BorderStyle.None;
            box.Font = Theme.Field;
            box.BackColor = Color.White;
            box.ForeColor = Theme.Text;
            box.Dock = DockStyle.Fill;
            box.GotFocus += (s, e) => { field.Stroke = Theme.Accent; field.Invalidate(); };
            box.LostFocus += (s, e) => { field.Stroke = Theme.Border; field.Invalidate(); };
            field.Controls.Add(box);
        }

        public static FlowLayoutPanel Row(params Control[] controls)
        {
            var f = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Margin = new Padding(0), BackColor = Color.Transparent };
            f.Controls.AddRange(controls);
            return f;
        }

        /// <summary>Single-column page: rows AutoSize, except a row tagged "fill".</summary>
        public static TableLayoutPanel Stack(Padding padding, params Control[] rows)
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length, BackColor = Color.Transparent, Padding = padding, Margin = new Padding(0) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            foreach (var r in rows)
            {
                bool fill = r.Tag as string == "fill";
                t.RowStyles.Add(fill ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
                r.Dock = DockStyle.Fill;
                t.Controls.Add(r);
            }
            return t;
        }

        /// <summary>Equal-width columns.</summary>
        public static TableLayoutPanel Columns(int gap, params Control[] cells)
        {
            var t = new TableLayoutPanel { ColumnCount = cells.Length, RowCount = 1, AutoSize = true, BackColor = Color.Transparent, Margin = P(0, 0, 0, 14) };
            for (int i = 0; i < cells.Length; i++)
            {
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / cells.Length));
                cells[i].Dock = DockStyle.Fill;
                cells[i].Margin = new Padding(i == 0 ? 0 : S(gap) / 2, 0, i == cells.Length - 1 ? 0 : S(gap) / 2, 0);
                t.Controls.Add(cells[i], i, 0);
            }
            return t;
        }

        public static Control PageTitle(string title, string subtitle)
        {
            var f = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = P(0, 0, 0, 16) };
            var t = Lbl(title, Theme.Title, Theme.Text);
            t.Margin = new Padding(0);
            f.Controls.Add(t);
            if (subtitle != null)
            {
                var s = Lbl(subtitle, Theme.Base, Theme.Muted);
                s.Margin = P(2, 0, 0, 0);
                f.Controls.Add(s);
            }
            return f;
        }
    }

    /// <summary>White card with rounded corners and a hairline border.</summary>
    class RoundPanel : Panel
    {
        public int Radius;
        public Color Fill = Color.White;
        public Color Stroke = Theme.Border;

        public RoundPanel()
        {
            Radius = Ui.S(14);
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Theme.Page;
            Padding = Ui.P(20, 18, 20, 18);
            Margin = Ui.P(0, 0, 0, 14);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            // BackColor = colour behind the rounded corners (page grey for cards, white for inputs inside cards)
            if (BackColor == Color.Transparent) base.OnPaintBackground(e);
            else using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, ClientRectangle);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius))
            {
                using (var b = new SolidBrush(Fill)) g.FillPath(b, path);
                using (var p = new Pen(Stroke)) g.DrawPath(p, path);
            }
        }
    }

    /// <summary>A page that gets NAMP's own slim scroll bar when the window is too low for it.</summary>
    class ScrollPage : Control
    {
        readonly Control body;
        int offset, dragFrom = -1, dragOffset;
        bool hot, arranging;
        Rectangle thumb;

        public ScrollPage(Control body)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Theme.Page;
            Dock = DockStyle.Fill;
            this.body = body;
            body.Dock = DockStyle.None;
            body.Layout += (s, e) => Arrange();
            Controls.Add(body);
            Follow(body);
        }

        /// <summary>Tab key: the field that gets the focus is scrolled into view.</summary>
        void Follow(Control c)
        {
            c.GotFocus += (s, e) =>
            {
                if (MouseButtons != MouseButtons.None) return; // a click must not move its target away
                var r = RectangleToClient(c.RectangleToScreen(c.ClientRectangle));
                if (r.Top < Ui.S(12)) ScrollTo(offset + r.Top - Ui.S(12));
                else if (r.Bottom > Height - Ui.S(12)) ScrollTo(offset + r.Bottom - Height + Ui.S(12));
            };
            foreach (Control k in c.Controls) Follow(k);
        }

        protected override void OnLayout(LayoutEventArgs e) { base.OnLayout(e); Arrange(); }

        void Arrange()
        {
            if (arranging || Width <= 0 || Height <= 0) return;
            arranging = true;
            try
            {
                int w = Width, need = body.GetPreferredSize(new Size(w, 0)).Height;
                if (need > Height) { w -= Ui.S(14); need = body.GetPreferredSize(new Size(w, 0)).Height; }
                offset = Math.Max(0, Math.Min(offset, need - Height));
                body.SetBounds(0, -offset, w, Math.Max(need, Height));
                Invalidate();
            }
            finally { arranging = false; }
        }

        void ScrollTo(int value) { offset = value; Arrange(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            thumb = Ui.PaintThumb(e.Graphics, new Rectangle(Width - Ui.S(6), Ui.S(2), Ui.S(5), Math.Max(1, Height - Ui.S(4))), body.Height, Height, offset, hot || dragFrom >= 0);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || thumb.IsEmpty) return;
            if (e.Y >= thumb.Top && e.Y <= thumb.Bottom) { dragFrom = e.Y; dragOffset = offset; }
            else ScrollTo(offset + (e.Y < thumb.Top ? -1 : 1) * (Height - Ui.S(40))); // one page
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!hot) { hot = true; Invalidate(); }
            int room = Height - Ui.S(4) - thumb.Height;
            if (dragFrom >= 0 && room > 0) ScrollTo(dragOffset + (int)((long)(e.Y - dragFrom) * (body.Height - Height) / room));
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragFrom = -1; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); ScrollTo(offset - Math.Sign(e.Delta) * Ui.S(60)); }
    }

    /// <summary>Rounded button with optional Fluent icon.</summary>
    class FlatButton : Control
    {
        BtnKind kind;
        string glyph;
        bool hover, down;

        public FlatButton(string text, BtnKind kind, string glyph = null)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
            Font = Theme.Semi;
            Margin = Ui.P(0, 0, 8, 0);
            TabStop = true;
            Set(text, kind, glyph);
        }

        public int FixedWidth;

        public void Set(string text, BtnKind k, string g)
        {
            if (Text == text && kind == k && glyph == g && Width > 0) return;
            Text = text;
            kind = k;
            glyph = g;
            int w = FixedWidth > 0 ? FixedWidth : TextRenderer.MeasureText(Text, Font).Width + Ui.S(26) + (glyph != null ? Ui.S(22) : 0);
            Size = new Size(w, Ui.S(34));
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        public void PerformClick() { if (Enabled && Visible) OnClick(EventArgs.Empty); }

        // Enter works on the key press, Space on its release - and holding a key down does not repeat the action.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != Keys.Enter) return base.ProcessCmdKey(ref msg, keyData);
            if ((msg.LParam.ToInt64() & 0x40000000) == 0) PerformClick();
            return true;
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space) { down = true; Invalidate(); }
            base.OnKeyDown(e);
        }
        protected override void OnKeyUp(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space && down) { down = false; Invalidate(); PerformClick(); }
            base.OnKeyUp(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { down = false; Invalidate(); base.OnLostFocus(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Ui.PaintButton(e.Graphics, ClientRectangle, Text, Font, glyph, false, kind, hover, down, Enabled, FixedWidth == 0);
            if (!Focused || !ShowFocusCues) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(kind == BtnKind.Soft ? Theme.Accent : Color.White))
            using (var path = Ui.Round(new RectangleF(2.5f, 2.5f, Width - 5.5f, Height - 5.5f), Ui.S(6))) e.Graphics.DrawPath(p, path);
        }
    }

    /// <summary>Sidebar navigation entry.</summary>
    class NavItem : Control
    {
        readonly string glyph;
        bool active, hover;

        public NavItem(string glyph, string text)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.glyph = glyph;
            Text = text;
            Font = Theme.Semi;
            Size = new Size(Ui.S(200), Ui.S(40));
            Margin = Ui.P(0, 0, 0, 4);
            Cursor = Cursors.Hand;
            BackColor = Theme.Page;
        }

        public bool Active { get { return active; } set { active = value; Invalidate(); } }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = active ? Color.White : hover ? Theme.Hover : BackColor;
            Color fore = active ? Theme.Text : Theme.Muted;
            if (active || hover)
            {
                using (var path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Ui.S(10)))
                {
                    using (var b = new SolidBrush(fill)) g.FillPath(b, path);
                    if (active) using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
                }
            }
            if (active)
            {
                using (var b = new SolidBrush(Theme.Accent))
                using (var path = Ui.Round(new RectangleF(Ui.S(6), Ui.S(11), Ui.S(3), Height - Ui.S(22)), Ui.S(2))) g.FillPath(b, path);
            }
            TextRenderer.DrawText(g, glyph, Theme.Icon, new Rectangle(Ui.S(16), 0, Ui.S(22), Height), active ? Theme.Accent : fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Ui.S(46), 0, Width - Ui.S(50), Height), fore, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Rounded status badge with a dot.</summary>
    class Pill : Control
    {
        Color fill = Theme.GraySoft, fore = Theme.Muted;

        public Pill()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Font = Theme.Semi;
            Margin = new Padding(0);
            Set("Stopped", Theme.GraySoft, Theme.Muted);
        }

        public void Set(string text, Color f, Color c)
        {
            if (Text == text && fill == f && fore == c) return;
            Text = text; fill = f; fore = c;
            var sz = TextRenderer.MeasureText(text, Font);
            Size = new Size(sz.Width + Ui.S(30), sz.Height + Ui.S(8));
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new RectangleF(0, 0, Width - 1, Height - 1), (Height - 1) / 2f))
            using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            int d = Ui.S(7);
            using (var b = new SolidBrush(fore)) g.FillEllipse(b, Ui.S(11), (Height - d) / 2f, d, d);
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Ui.S(22), 0, Width - Ui.S(24), Height), fore, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>Coloured rounded square with an icon (card headers).</summary>
    class IconBadge : Control
    {
        readonly string glyph;
        public Color Fill, Fore;

        public IconBadge(string glyph, Color fill, Color fore)
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            BackColor = Color.Transparent;
            this.glyph = glyph; Fill = fill; Fore = fore;
            Size = new Size(Ui.S(38), Ui.S(38));
            Margin = Ui.P(0, 0, 12, 0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new RectangleF(0, 0, Width - 1, Height - 1), Ui.S(10)))
            using (var b = new SolidBrush(Fill)) g.FillPath(b, path);
            TextRenderer.DrawText(g, glyph, Theme.IconBig, ClientRectangle, Fore, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>Clickable quick-action tile.</summary>
    class Tile : Control
    {
        readonly string glyph;
        readonly string caption;
        bool hover;

        public Tile(string glyph, string title, string caption)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            this.glyph = glyph;
            this.caption = caption;
            Text = title;
            Font = Theme.Semi;
            Height = Ui.S(72);
            Cursor = Cursors.Hand;
            BackColor = Theme.Page;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Ui.S(14)))
            {
                using (var b = new SolidBrush(Color.White)) g.FillPath(b, path);
                using (var p = new Pen(hover ? Theme.Accent : Theme.Border)) g.DrawPath(p, path);
            }
            int box = Ui.S(38), x = Ui.S(16), y = (Height - box) / 2;
            using (var path = Ui.Round(new RectangleF(x, y, box, box), Ui.S(10)))
            using (var b = new SolidBrush(Theme.AccentSoft)) g.FillPath(b, path);
            TextRenderer.DrawText(g, glyph, Theme.IconBig, new Rectangle(x, y, box, box), Theme.Accent, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            int tx = x + box + Ui.S(12);
            int th = TextRenderer.MeasureText(Text, Font).Height;
            int ch = TextRenderer.MeasureText(caption, Theme.Small).Height;
            int top = (Height - th - ch) / 2;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(tx, top, Width - tx - Ui.S(8), th), Theme.Text, TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
            TextRenderer.DrawText(g, caption, Theme.Small, new Rectangle(tx, top + th, Width - tx - Ui.S(8), ch), Theme.Muted, TextFormatFlags.NoPrefix | (caption.Contains("\\") ? TextFormatFlags.PathEllipsis : TextFormatFlags.EndEllipsis));
        }
    }
}
