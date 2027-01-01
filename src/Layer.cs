using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace Namp
{
    enum Tone { Question, Info, Warning, Danger }

    /// <summary>
    /// Base of the NAMP window. Dialogs, menus and short messages appear inside the window in NAMP's own
    /// style: the page stays visible behind them, and nothing opens as a separate plain Windows box.
    /// </summary>
    class LayerForm : Form
    {
        readonly List<Layer> layers = new List<Layer>();
        Toast toast;

        internal Layer TopLayer { get { return layers.Count == 0 ? null : layers[layers.Count - 1]; } }

        // ---------------- Dialogs ----------------
        /// <summary>Asks a question. onYes / onNo run after the dialog has closed (Esc counts as no).</summary>
        internal void Ask(Tone tone, string title, string text, string yes, Action onYes, string no = "Cancel", Action onNo = null)
        {
            ShowCard(new DialogCard(tone, null, title, text, null, yes, no), onYes, onNo);
        }

        internal void Tell(Tone tone, string title, string text)
        {
            ShowCard(new DialogCard(tone, null, title, text, null, "OK", null), null, null);
        }

        internal void ShowCard(DialogCard card, Action onYes, Action onNo)
        {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            var layer = new Layer(this, card, true, (window, size) => new Point((window.Width - size.Width) / 2, Math.Max(Ui.S(12), (window.Height - size.Height) * 2 / 5)));
            layer.Cancelled = onNo;
            if (card.Yes != null) card.Yes.Click += (s, e) => layer.Close(onYes);
            if (card.No != null) card.No.Click += (s, e) => layer.Cancel();
            Open(layer, card.Start ?? layer);
        }

        /// <summary>A notice with a moving bar and no buttons; stays until the window closes.</summary>
        internal void ShowWait(string title, string text)
        {
            ShowCard(new DialogCard(Tone.Question, Glyph.Clock, title, text, new BusyBar(), null, null), null, null);
            TopLayer.Locked = true;
        }

        // ---------------- Menus ----------------
        /// <summary>Opens a menu under (or above) a rectangle given in window coordinates.</summary>
        internal void OpenMenu(Rectangle anchor, IEnumerable<MenuRow> rows, int minWidth = 0)
        {
            var card = new MenuCard(rows, minWidth, Math.Min(Ui.S(460), ClientSize.Height - Ui.S(24)));
            var layer = new Layer(this, card, false, (window, size) =>
            {
                int gap = Ui.S(6), edge = Ui.S(8);
                int x = anchor.Left + size.Width <= window.Width - edge ? anchor.Left : anchor.Right - size.Width;
                int y = anchor.Bottom + gap;
                if (y + size.Height > window.Height - edge && anchor.Top - gap - size.Height >= edge) y = anchor.Top - gap - size.Height;
                return new Point(Math.Max(edge, Math.Min(x, window.Width - size.Width - edge)), Math.Max(edge, Math.Min(y, window.Height - size.Height - edge)));
            });
            card.Chosen = row => layer.Close(row.Click);
            Open(layer, layer);
        }

        // ---------------- Short messages ----------------
        /// <summary>A small confirmation next to the page title that goes away by itself.</summary>
        internal void Say(string text)
        {
            HideToast();
            if (IsHandleCreated && !IsDisposed && WindowState != FormWindowState.Minimized) toast = new Toast(this, text, MessageArea);
        }

        protected void HideToast()
        {
            if (toast != null) toast.Dispose();
            toast = null;
        }

        /// <summary>The page without the sidebar; short messages appear in its upper right corner.</summary>
        protected virtual Rectangle MessageArea { get { return ClientRectangle; } }

        // ---------------- Plumbing ----------------
        void Open(Layer layer, Control focus)
        {
            HideToast();
            layer.ReturnTo = ActiveControl;
            layers.Add(layer);
            layer.Bounds = ClientRectangle;
            layer.Arrange();
            Controls.Add(layer);
            layer.BringToFront();
            focus.Focus();
            ColourTitleBar();
        }

        internal void Remove(Layer layer)
        {
            if (!layers.Remove(layer)) return;
            var back = layer.ReturnTo;
            if (back != null && !back.IsDisposed && back.CanFocus) back.Focus();
            Controls.Remove(layer);
            layer.Dispose();
            ColourTitleBar();
            RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x0100 | 0x0080 /* update now, all children */);
        }

        /// <summary>Closes whatever is open, as if the user had pressed Esc.</summary>
        protected void CancelLayers() { while (TopLayer != null && !TopLayer.Locked) TopLayer.Cancel(); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            bool repeated = (msg.LParam.ToInt64() & 0x40000000) != 0;
            return TopLayer != null && TopLayer.Key(keyData, repeated) || base.ProcessCmdKey(ref msg, keyData);
        }

        protected override bool ProcessTabKey(bool forward)
        {
            // Tab stays inside an open dialog
            return TopLayer != null ? TopLayer.SelectNextControl(ActiveControl, forward, true, true, true) : base.ProcessTabKey(forward);
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (TopLayer != null && !TopLayer.Modal) TopLayer.Cancel();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); ColourTitleBar(); }

        /// <summary>Windows 11: the title bar has the colour of the page, and darkens together with it.</summary>
        void ColourTitleBar()
        {
            Color c = layers.Any(l => l.Modal) ? Layer.Dimmed(Theme.Page) : Theme.Page;
            int value = ColorTranslator.ToWin32(c);
            try { DwmSetWindowAttribute(Handle, 35, ref value, 4); } catch { } // ignored by Windows 10
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
        [DllImport("user32.dll")]
        static extern bool RedrawWindow(IntPtr h, IntPtr rect, IntPtr region, uint flags);
        [DllImport("user32.dll")]
        static extern bool PrintWindow(IntPtr h, IntPtr hdc, uint flags);

        /// <summary>A picture of the window's content as it looks now.</summary>
        internal Bitmap Picture()
        {
            var bmp = new Bitmap(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height), PixelFormat.Format32bppRgb);
            using (var g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                PrintWindow(Handle, hdc, 1 /* client area only */);
                g.ReleaseHdc(hdc);
            }
            return bmp;
        }
    }

    /// <summary>Covers the window while a dialog or menu is open and shows the page behind it.</summary>
    class Layer : Control
    {
        readonly LayerForm host;
        readonly Bitmap back;
        readonly Func<Size, Size, Point> place;
        internal readonly Control Card;
        internal readonly bool Modal;
        internal Control ReturnTo;
        internal Action Cancelled;
        /// <summary>Cannot be closed by the user.</summary>
        internal bool Locked;
        static readonly Color Dim = Color.FromArgb(105, 28, 25, 23);
        internal static Color Dimmed(Color c) { return Color.FromArgb((c.R * 150 + Dim.R * 105) / 255, (c.G * 150 + Dim.G * 105) / 255, (c.B * 150 + Dim.B * 105) / 255); }

        public Layer(LayerForm host, Control card, bool modal, Func<Size, Size, Point> place)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            this.host = host;
            this.place = place;
            Card = card;
            Modal = modal;
            Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right | AnchorStyles.Bottom;
            BackColor = Theme.Page;
            back = host.Picture();
            if (modal) Soften(back);
            Controls.Add(card);
        }

        /// <summary>Slightly blurred and darker, so the dialog stands out.</summary>
        static void Soften(Bitmap b)
        {
            using (var small = new Bitmap(Math.Max(1, b.Width / 3), Math.Max(1, b.Height / 3), PixelFormat.Format32bppRgb))
            using (var wrap = new ImageAttributes())
            {
                wrap.SetWrapMode(WrapMode.TileFlipXY); // clean edges
                using (var g = Graphics.FromImage(small))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(b, new Rectangle(0, 0, small.Width, small.Height), 0, 0, b.Width, b.Height, GraphicsUnit.Pixel, wrap);
                }
                using (var g = Graphics.FromImage(b))
                using (var dim = new SolidBrush(Dim))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(small, new Rectangle(0, 0, b.Width, b.Height), 0, 0, small.Width, small.Height, GraphicsUnit.Pixel, wrap);
                    g.FillRectangle(dim, 0, 0, b.Width, b.Height);
                }
            }
        }

        internal void Arrange()
        {
            Card.Location = place(ClientSize, Card.Size);
            Invalidate(true);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (!IsHandleCreated || Disposing) return;
            if (Modal) Arrange(); else BeginInvoke(new Action(Cancel));
        }

        internal void Close(Action then)
        {
            if (IsDisposed) return;
            host.Remove(this);
            if (then != null) then();
        }

        internal void Cancel() { Close(Cancelled); }

        internal bool Key(Keys key, bool repeated)
        {
            var menu = Card as MenuCard;
            if (key == Keys.Escape) { if (!Locked && !repeated) Cancel(); return true; }
            if (menu == null || (key & Keys.Alt) != 0) return false;
            if (!repeated || key != Keys.Enter && key != Keys.Space) menu.Key(key); // the key that opened the menu may still be down
            return true; // the page behind an open menu gets no keys
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            var dialog = Card as DialogCard;
            if (!Modal || dialog != null && dialog.No == null && !Locked) Cancel(); // a click outside closes menus and plain notices
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            if (back.Size == ClientSize) g.DrawImage(back, e.ClipRectangle, e.ClipRectangle, GraphicsUnit.Pixel);
            else g.DrawImage(back, ClientRectangle); // window resized meanwhile: stretch the (blurred) picture
            Shadow(g, Card.Bounds, Modal ? Ui.S(16) : Ui.S(12), Ui.S(Modal ? 28 : 16), Ui.S(Modal ? 10 : 5));
        }

        internal static void Shadow(Graphics g, Rectangle r, int radius, int spread, int drop)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var b = new SolidBrush(Color.FromArgb(3, 0, 0, 0)))
                for (int i = spread; i > 0; i -= 2)
                {
                    var q = new RectangleF(r.X - i, r.Y - i + drop, r.Width + 2 * i, r.Height + 2 * i);
                    using (var p = Ui.Round(q, radius + i)) g.FillPath(b, p);
                }
            g.SmoothingMode = SmoothingMode.Default;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) back.Dispose();
        }
    }

    /// <summary>Dialog: icon, title, text, optional content and one or two buttons.</summary>
    class DialogCard : RoundPanel
    {
        public readonly string Title, Message;
        public readonly FlatButton Yes, No;
        /// <summary>Gets the keyboard first: the safe button when something would be deleted.</summary>
        public readonly Control Start;

        public DialogCard(Tone tone, string glyph, string title, string message, Control body, string yes, string no)
        {
            Title = title;
            Message = message;
            BackColor = Color.Transparent;
            Radius = Ui.S(16);
            Padding = Margin = new Padding(0);
            int width = Ui.S(body != null ? 600 : message.Length > 260 ? 560 : 470);
            int pad = Ui.S(24), badge = Ui.S(42), x = pad + badge + Ui.S(16), room = width - x - pad;

            Color soft = tone == Tone.Danger ? Theme.RedSoft : tone == Tone.Warning ? Theme.AmberSoft : tone == Tone.Info ? Theme.BlueSoft : Theme.AccentSoft;
            Color strong = tone == Tone.Danger ? Theme.Red : tone == Tone.Warning ? Theme.Amber : tone == Tone.Info ? Theme.Blue : Theme.Accent;
            if (glyph == null) glyph = tone == Tone.Danger ? Glyph.Delete : tone == Tone.Warning ? Glyph.Warning : tone == Tone.Info ? Glyph.Info : Glyph.Question;
            Controls.Add(new IconBadge(glyph, soft, strong) { Location = new Point(pad, pad), Size = new Size(badge, badge) });

            var t = Put(title, Theme.H2, Theme.Text, x, pad + Ui.S(1), room);
            var m = Put(message, Theme.Base, Theme.Muted, x, t.Bottom + Ui.S(5), room);
            int y = Math.Max(m.Bottom, pad + badge);
            if (body != null)
            {
                body.Bounds = new Rectangle(pad, y + Ui.S(18), width - 2 * pad, body.Height);
                Controls.Add(body);
                y = body.Bottom;
            }
            y += Ui.S(24);

            if (yes == null) { Size = new Size(width, y); return; }
            Yes = new FlatButton(yes, tone == Tone.Danger ? BtnKind.Danger : BtnKind.Primary) { Margin = new Padding(0) };
            Yes.Width = Math.Max(Yes.Width, Ui.S(92));
            Yes.Location = new Point(width - pad - Yes.Width, y);
            if (no != null)
            {
                No = new FlatButton(no, BtnKind.Soft) { Margin = new Padding(0) };
                No.Width = Math.Max(No.Width, Ui.S(92));
                No.Location = new Point(Yes.Left - Ui.S(8) - No.Width, y);
                Controls.Add(No);
            }
            Controls.Add(Yes);
            Start = tone == Tone.Danger && No != null ? No : body ?? Yes;
            Size = new Size(width, Yes.Bottom + Ui.S(22));
        }

        Label Put(string text, Font font, Color color, int x, int y, int room)
        {
            var l = Ui.Lbl(text, font, color);
            var size = l.GetPreferredSize(new Size(room, 0));
            l.AutoSize = false;
            l.BackColor = Color.White;
            l.Bounds = new Rectangle(x - Ui.S(3), y, Math.Min(size.Width, room) + Ui.S(3), size.Height);
            Controls.Add(l);
            return l;
        }
    }

    /// <summary>Thin bar with a moving piece: something is being done, no telling how long it takes.</summary>
    class BusyBar : Control
    {
        readonly Timer timer = new Timer { Interval = 25 };
        float at;

        public BusyBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.White;
            Height = Ui.S(6);
            timer.Tick += (s, e) => { at = (at + 0.018f) % 1; Invalidate(); };
            timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new RectangleF(0, 0, Width - 1, Height - 1), Height / 2f))
            {
                using (var b = new SolidBrush(Theme.GraySoft)) g.FillPath(b, path);
                g.SetClip(path);
            }
            float piece = Width * 0.3f;
            using (var path = Ui.Round(new RectangleF(at * (Width + piece) - piece, 0, piece, Height - 1), Height / 2f))
            using (var b = new SolidBrush(Theme.Accent)) g.FillPath(b, path);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>One line of a menu.</summary>
    class MenuRow
    {
        public string Text = "", Glyph, Hint;
        public Action Click;
        public bool Enabled = true, Danger, Checked;
        /// <summary>A group title / a divider: shown, but not clickable.</summary>
        public bool Header, Line;
        public bool Live { get { return Enabled && !Header && !Line; } }

        public static MenuRow Item(string glyph, string text, Action click) { return new MenuRow { Glyph = glyph, Text = text, Click = click }; }
        public static MenuRow Divider() { return new MenuRow { Line = true }; }
    }

    /// <summary>Rounded menu with icons; also the list that opens from a Select field.</summary>
    class MenuCard : Control
    {
        readonly List<MenuRow> rows;
        readonly bool icons, marks;
        readonly int full;
        int hot = -1, scroll;
        internal Action<MenuRow> Chosen;
        internal IList<MenuRow> Rows { get { return rows; } }

        public MenuCard(IEnumerable<MenuRow> items, int minWidth, int maxHeight)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, false);
            BackColor = Color.Transparent;
            rows = items.ToList();
            icons = rows.Any(r => r.Glyph != null);
            marks = rows.Any(r => r.Checked);
            int w = 0, h = 2 * Ui.S(6);
            foreach (var r in rows)
            {
                h += HeightOf(r);
                w = Math.Max(w, TextRenderer.MeasureText(r.Text, r.Checked ? Theme.Semi : Theme.Base).Width + (r.Hint == null ? 0 : TextRenderer.MeasureText(r.Hint, Theme.Small).Width + Ui.S(16)));
            }
            w += Ui.S(6 + 10 + (icons ? 28 : 0) + (marks ? 26 : 0) + 14 + 6);
            full = h;
            Size = new Size(Math.Max(w, Math.Max(minWidth, Ui.S(190))), Math.Min(h, maxHeight));
            int at = rows.FindIndex(r => r.Checked);
            if (at >= 0) { hot = at; Reveal(at); }
        }

        static int HeightOf(MenuRow r) { return Ui.S(r.Line ? 11 : r.Header ? 30 : 36); }

        Rectangle RowRect(int i)
        {
            int y = Ui.S(6) - scroll;
            for (int k = 0; k < i; k++) y += HeightOf(rows[k]);
            return new Rectangle(Ui.S(6), y, Width - Ui.S(full > Height ? 19 : 12), HeightOf(rows[i])); // leaves room for the scroll bar
        }

        void Reveal(int i)
        {
            var r = RowRect(i);
            int pad = Ui.S(6);
            if (i > 0 && rows[i - 1].Header) { r.Y -= HeightOf(rows[i - 1]); r.Height += HeightOf(rows[i - 1]); } // keep the group title in view
            if (r.Top < pad) ScrollTo(scroll + r.Top - pad);
            else if (r.Bottom > Height - pad) ScrollTo(scroll + r.Bottom - Height + pad);
        }

        void ScrollTo(int value)
        {
            value = Math.Max(0, Math.Min(value, full - Height));
            if (value == scroll) return;
            scroll = value;
            Invalidate();
        }

        void Choose(int i) { if (i >= 0 && rows[i].Live && Chosen != null) Chosen(rows[i]); }

        internal void Key(Keys key)
        {
            switch (key)
            {
                case Keys.Down: Step(hot, 1); break;
                case Keys.Up: Step(hot < 0 ? 0 : hot, -1); break;
                case Keys.Home: Step(-1, 1); break;
                case Keys.End: Step(0, -1); break;
                case Keys.Enter: case Keys.Space: Choose(hot); break;
            }
        }

        void Step(int from, int step)
        {
            for (int n = 0, i = from; n < rows.Count; n++)
            {
                i = (i + step + rows.Count) % rows.Count;
                if (!rows[i].Live) continue;
                hot = i;
                Reveal(i);
                Invalidate();
                return;
            }
        }

        int At(Point p)
        {
            for (int i = 0; i < rows.Count; i++) if (rows[i].Live && RowRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int i = At(e.Location);
            Cursor = i >= 0 ? Cursors.Hand : Cursors.Default;
            if (i == hot || i < 0) return;
            hot = i;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (e.Button == MouseButtons.Left) Choose(At(e.Location)); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); ScrollTo(scroll - Math.Sign(e.Delta) * Ui.S(72)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Ui.S(12)))
            {
                using (var b = new SolidBrush(Color.White)) g.FillPath(b, path);
                using (var p = new Pen(Theme.Border)) g.DrawPath(p, path);
            }
            g.SetClip(new Rectangle(Ui.S(2), Ui.S(4), Width - Ui.S(4), Height - Ui.S(8)));
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.PreserveGraphicsClipping;
            for (int i = 0; i < rows.Count; i++)
            {
                var row = rows[i];
                var r = RowRect(i);
                if (r.Bottom < 0 || r.Top > Height) continue;
                if (row.Line)
                {
                    using (var p = new Pen(Theme.GraySoft)) g.DrawLine(p, r.Left + Ui.S(8), r.Top + r.Height / 2, r.Right - Ui.S(8), r.Top + r.Height / 2);
                    continue;
                }
                int x = r.Left + Ui.S(10), right = r.Right - Ui.S(10);
                if (row.Header)
                {
                    TextRenderer.DrawText(g, row.Text, Theme.SmallSemi, new Rectangle(x, r.Top + Ui.S(4), right - x, r.Height - Ui.S(4)), Theme.Faint, flags);
                    continue;
                }
                bool on = i == hot && row.Live;
                Color fore = !row.Enabled ? Theme.Faint : row.Danger ? Theme.Red : Theme.Text;
                if (on)
                    using (var path = Ui.Round(r, Ui.S(8)))
                    using (var b = new SolidBrush(row.Danger ? Theme.RedSoft : Theme.GraySoft)) g.FillPath(b, path);
                if (icons)
                {
                    if (row.Glyph != null) TextRenderer.DrawText(g, row.Glyph, Theme.Icon, new Rectangle(x, r.Top, Ui.S(18), r.Height), row.Danger ? Theme.Red : on ? Theme.Accent : Theme.Muted, flags | TextFormatFlags.HorizontalCenter);
                    x += Ui.S(28);
                }
                if (marks)
                {
                    if (row.Checked) TextRenderer.DrawText(g, Glyph.Check, Theme.Icon, new Rectangle(right - Ui.S(18), r.Top, Ui.S(18), r.Height), Theme.Accent, flags | TextFormatFlags.Right);
                    right -= Ui.S(26);
                }
                if (row.Hint != null)
                {
                    int w = TextRenderer.MeasureText(g, row.Hint, Theme.Small, r.Size, flags).Width;
                    TextRenderer.DrawText(g, row.Hint, Theme.Small, new Rectangle(right - w, r.Top, w, r.Height), Theme.Faint, flags);
                    right -= w + Ui.S(12);
                }
                TextRenderer.DrawText(g, row.Text, row.Checked ? Theme.Semi : Theme.Base, new Rectangle(x, r.Top, right - x, r.Height), fore, flags);
            }
            g.ResetClip();
            Ui.PaintThumb(g, new Rectangle(Width - Ui.S(9), Ui.S(8), Ui.S(5), Height - Ui.S(16)), full, Height, scroll, false);
        }
    }

    /// <summary>"Settings saved" and similar: a dark note beside the page title, where it covers nothing. Disappears after a moment.</summary>
    class Toast : Control
    {
        readonly Timer timer;
        readonly int margin = Ui.S(10);

        public Toast(LayerForm host, string text, Rectangle area)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            SetStyle(ControlStyles.Selectable, false);
            Text = text;
            BackColor = Theme.Page;
            int w = Math.Min(TextRenderer.MeasureText(text, Theme.Semi).Width + Ui.S(58), Ui.S(360)) + 2 * margin, h = Ui.S(36) + 2 * margin;
            Bounds = new Rectangle(area.Right - Ui.S(26) - w + margin, area.Top + Ui.S(14) - margin, w, h);
            host.Controls.Add(this);
            BringToFront();
            timer = new Timer { Interval = 2600 };
            timer.Tick += (s, e) => Dispose();
            timer.Start();
        }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Dispose(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            var r = new Rectangle(margin, margin, Width - 2 * margin, Height - 2 * margin);
            Layer.Shadow(g, r, Ui.S(12), Ui.S(8), Ui.S(2));
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new RectangleF(r.X, r.Y, r.Width - 1, r.Height - 1), Ui.S(12)))
            using (var b = new SolidBrush(Theme.Dark)) g.FillPath(b, path);
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, Glyph.Done, Theme.Icon, new Rectangle(r.X + Ui.S(14), r.Y, Ui.S(20), r.Height), ColorTranslator.FromHtml("#4ADE80"), flags);
            TextRenderer.DrawText(g, Text, Theme.Semi, new Rectangle(r.X + Ui.S(40), r.Y, r.Width - Ui.S(52), r.Height), Color.White, flags);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !IsDisposed)
            {
                if (timer != null) timer.Dispose();
                if (Parent != null) Parent.Controls.Remove(this);
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Dark tooltip for texts that are cut off.</summary>
    class Tip : ToolTip
    {
        public Tip()
        {
            OwnerDraw = true;
            InitialDelay = 400;
            Popup += (s, e) =>
            {
                var size = TextRenderer.MeasureText(GetToolTip(e.AssociatedControl), Theme.Small);
                e.ToolTipSize = new Size(size.Width + Ui.S(14), size.Height + Ui.S(10));
            };
            Draw += (s, e) =>
            {
                e.Graphics.Clear(Theme.Dark);
                TextRenderer.DrawText(e.Graphics, e.ToolTipText, Theme.Small, e.Bounds, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };
        }
    }

    /// <summary>The Explorer-style "choose a folder" window (the one Windows itself uses today).</summary>
    static class FolderPicker
    {
        [ComImport, Guid("DC1C5A9C-E88A-4DDE-A5A1-60F82A20AEF7")]
        class OpenDialog { }

        [ComImport, Guid("42F85136-DB7E-439C-85F1-E4075D135FC8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint count, IntPtr types);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem item);
            void SetFolder(IShellItem item);
            void GetFolder(out IShellItem item);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr context, ref Guid handler, ref Guid id, out IntPtr result);
            void GetParent(out IShellItem item);
            void GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
        static extern void SHCreateItemFromParsingName(string path, IntPtr context, ref Guid id, out IShellItem item);

        /// <summary>Returns the chosen folder, or null if the user cancelled.</summary>
        public static string Choose(IWin32Window owner, string title, string start)
        {
            var dialog = (IFileDialog)new OpenDialog();
            try
            {
                dialog.SetOptions(0x20 | 0x40 | 0x800); // folders only, real file system, must exist
                dialog.SetTitle(title);
                dialog.SetOkButtonLabel("Use this folder");
                try
                {
                    IShellItem folder;
                    var id = typeof(IShellItem).GUID;
                    SHCreateItemFromParsingName(start, IntPtr.Zero, ref id, out folder);
                    dialog.SetFolder(folder);
                }
                catch { } // opens wherever Windows likes
                if (dialog.Show(owner.Handle) != 0) return null;
                IShellItem result;
                string path;
                dialog.GetResult(out result);
                result.GetDisplayName(0x80058000 /* file system path */, out path);
                return path;
            }
            finally { Marshal.FinalReleaseComObject(dialog); }
        }
    }
}
