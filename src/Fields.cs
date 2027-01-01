using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Namp
{
    /// <summary>One entry of a Select field.</summary>
    class Choice
    {
        /// <summary>Shown in the closed field; Label (if set) is the shorter text in the open list.</summary>
        public string Text, Label, Hint, Group, Glyph;
        public object Tag;
    }

    /// <summary>Drop-down field that opens NAMP's own menu.</summary>
    class Select : Control
    {
        public readonly List<Choice> Items = new List<Choice>();
        public event EventHandler Changed;
        int index = -1;
        bool hover, open;

        public Select(int width)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Font = Theme.Base;
            BackColor = Color.White;
            Cursor = Cursors.Hand;
            Size = new Size(Ui.S(width), Ui.S(34));
            Margin = Ui.P(0, 0, 8, 0);
            AccessibleRole = AccessibleRole.ComboBox;
        }

        public Choice Selected { get { return index >= 0 && index < Items.Count ? Items[index] : null; } }

        public int SelectedIndex
        {
            get { return index; }
            set
            {
                if (value == index) return;
                index = value;
                Text = Selected == null ? "" : Selected.Text;
                Invalidate();
                if (Changed != null) Changed(this, EventArgs.Empty);
            }
        }

        /// <summary>Replaces the entries without reporting a change.</summary>
        public void Fill(IEnumerable<Choice> items, int selected)
        {
            Items.Clear();
            Items.AddRange(items);
            index = selected;
            Text = Selected == null ? "" : Selected.Text;
            Invalidate();
        }

        void OpenList()
        {
            var host = FindForm() as LayerForm;
            if (host == null || Items.Count == 0) return;
            var rows = new List<MenuRow>();
            string group = null;
            for (int i = 0; i < Items.Count; i++)
            {
                var c = Items[i];
                int at = i;
                if (c.Group != group && c.Group != null) rows.Add(new MenuRow { Text = c.Group, Header = true });
                group = c.Group;
                rows.Add(new MenuRow { Text = c.Label ?? c.Text, Hint = c.Hint, Glyph = c.Glyph, Checked = i == index, Click = () => SelectedIndex = at });
            }
            host.OpenMenu(host.RectangleToClient(RectangleToScreen(ClientRectangle)), rows, Width);
        }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) { Focus(); open = true; } }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); if (open) { open = false; OpenList(); } }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

        protected override bool IsInputKey(Keys keyData) { return keyData == Keys.Up || keyData == Keys.Down || base.IsInputKey(keyData); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.F4 || e.Alt && e.KeyCode == Keys.Down) { e.SuppressKeyPress = true; OpenList(); }
            else if (e.KeyCode == Keys.Down && index < Items.Count - 1) SelectedIndex = index + 1;
            else if (e.KeyCode == Keys.Up && index > 0) SelectedIndex = index - 1;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Ui.S(8)))
            using (var p = new Pen(Focused ? Theme.Accent : hover ? Theme.Track : Theme.Border)) g.DrawPath(p, path);
            const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, Text, Font, new Rectangle(Ui.S(12), 0, Width - Ui.S(42), Height), Enabled ? Theme.Text : Theme.Faint, flags);
            TextRenderer.DrawText(g, Glyph.ChevronDown, Theme.IconSmall, new Rectangle(Width - Ui.S(26), Ui.S(1), Ui.S(14), Height), Theme.Muted, flags | TextFormatFlags.HorizontalCenter);
        }
    }

    /// <summary>Explanation next to input fields. Says in red what is wrong until the user types again.</summary>
    class Hint : Label
    {
        readonly string normal;
        RoundPanel marked;

        public Hint(string text)
        {
            normal = text;
            Font = Theme.Base;
            ForeColor = Theme.Muted;
            BackColor = Color.Transparent;
            AutoSize = true;
            UseMnemonic = false;
            Margin = Ui.P(0, 0, 0, 14);
            Text = text;
        }

        public void Say(string text, Color color) { Text = text; ForeColor = color; }

        /// <summary>Shows the problem and marks the field it belongs to.</summary>
        public void Fail(TextBox box, string problem)
        {
            Reset();
            Say(problem, Theme.Red);
            box.Focus();
            box.SelectAll();
            marked = box.Parent as RoundPanel;
            if (marked != null) { marked.Stroke = Theme.Red; marked.Invalidate(); }
        }

        /// <summary>Typing in this field clears the message.</summary>
        public void Watch(TextBox box) { box.TextChanged += (s, e) => Reset(); }

        void Reset()
        {
            Say(normal, Theme.Muted);
            if (marked != null) { marked.Stroke = marked.ContainsFocus ? Theme.Accent : Theme.Border; marked.Invalidate(); }
            marked = null;
        }
    }

    /// <summary>Text field with a light example text while it is empty, and NAMP's own right-click menu.</summary>
    class InputBox : TextBox
    {
        public string Cue;
        bool empty = true;

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            if (empty == (TextLength == 0)) return;
            empty = TextLength == 0;
            Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x007B /* WM_CONTEXTMENU */) { OpenMenu(this, m.LParam); return; }
            base.WndProc(ref m);
            if (m.Msg != 0x000F /* WM_PAINT */ || Cue == null || TextLength > 0) return;
            using (var g = Graphics.FromHwnd(Handle))
                TextRenderer.DrawText(g, Cue, Theme.Base, new Rectangle(1, 0, Width - 1, Height), Theme.Faint, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        }

        /// <param name="where">Position from the message: screen coordinates, or -1 for the menu key.</param>
        public static void OpenMenu(TextBoxBase box, IntPtr where)
        {
            var host = box.FindForm() as LayerForm;
            if (host == null) return;
            long at = where.ToInt64();
            var p = (int)at == -1 ? box.PointToScreen(new Point(0, Math.Min(box.Height, Ui.S(24)))) : new Point((short)at, (short)(at >> 16));
            box.Focus();
            bool text = false, some = box.SelectionLength > 0;
            try { text = Clipboard.ContainsText(); } catch { }
            var rows = new List<MenuRow>();
            if (!box.ReadOnly) rows.Add(new MenuRow { Text = "Cut", Hint = "Ctrl+X", Enabled = some, Click = box.Cut });
            rows.Add(new MenuRow { Text = "Copy", Hint = "Ctrl+C", Enabled = some, Click = box.Copy });
            if (!box.ReadOnly) rows.Add(new MenuRow { Text = "Paste", Hint = "Ctrl+V", Enabled = text, Click = box.Paste });
            rows.Add(MenuRow.Divider());
            rows.Add(new MenuRow { Text = "Select all", Hint = "Ctrl+A", Enabled = box.TextLength > 0, Click = box.SelectAll });
            host.OpenMenu(new Rectangle(host.PointToClient(p), Size.Empty), rows);
        }
    }

    /// <summary>Number field in the same style as the text fields: digits only, kept between its limits, arrow keys change it.</summary>
    class NumberField : RoundPanel
    {
        readonly InputBox box = new InputBox();
        readonly int min, max;
        public event EventHandler Changed;

        public NumberField(int min, int max, int width)
        {
            this.min = min;
            this.max = max;
            Radius = Ui.S(8);
            Margin = Ui.P(0, 0, 8, 0);
            Size = new Size(Ui.S(width), Ui.S(34));
            BackColor = Color.White;
            Ui.PutInto(this, box, Ui.S(12));
            box.MaxLength = max.ToString().Length;
            box.Text = min.ToString();
            box.TextChanged += (s, e) =>
            {
                string digits = new string(box.Text.Where(c => c >= '0' && c <= '9').ToArray()); // also cleans pasted text
                if (digits != box.Text)
                {
                    box.Text = digits;
                    box.SelectionStart = digits.Length;
                }
                else if (Changed != null) Changed(this, EventArgs.Empty);
            };
            box.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Up && e.KeyCode != Keys.Down) return;
                Value += e.KeyCode == Keys.Up ? 1 : -1;
                box.SelectAll();
                e.SuppressKeyPress = true;
            };
            box.LostFocus += (s, e) => Value = Value;
        }

        public int Value
        {
            get { int v; return int.TryParse(box.Text, out v) ? Math.Max(min, Math.Min(max, v)) : min; }
            set { box.Text = Math.Max(min, Math.Min(max, value)).ToString(); }
        }
    }

    /// <summary>Setting line: title and explanation on the left, switch on the right. The whole line is clickable.</summary>
    class Toggle : Control
    {
        readonly string hint;
        readonly bool divider;
        public event EventHandler Changed;
        readonly Timer slide = new Timer { Interval = 15 };
        float knob; // 0 = off ... 1 = on
        bool on, hover, pressed;

        public Toggle(string title, string hint, bool divider = true)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.StandardDoubleClick, false); // two quick clicks are two clicks
            Text = title;
            this.hint = hint;
            this.divider = divider;
            TabStop = true;
            Cursor = Cursors.Hand;
            BackColor = Color.White;
            Height = Ui.S(50);
            Margin = new Padding(0);
            AccessibleRole = AccessibleRole.CheckButton;
            slide.Tick += (s, e) =>
            {
                float goal = on ? 1 : 0;
                knob = Math.Abs(goal - knob) < 0.2f ? goal : knob + (goal > knob ? 0.2f : -0.2f);
                if (knob == goal) slide.Stop();
                Invalidate();
            };
        }

        public bool Checked
        {
            get { return on; }
            set { on = value; slide.Stop(); knob = on ? 1 : 0; Invalidate(); }
        }

        void Flip()
        {
            on = !on;
            slide.Start();
            AccessibilityNotifyClients(AccessibleEvents.StateChange, -1);
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        protected override void OnClick(EventArgs e) { Focus(); Flip(); base.OnClick(e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { pressed = false; Invalidate(); base.OnLostFocus(e); }
        protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Space) pressed = true; base.OnKeyDown(e); }
        protected override void OnKeyUp(KeyEventArgs e) { if (e.KeyCode == Keys.Space && pressed) { pressed = false; Flip(); } base.OnKeyUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            if (divider) using (var p = new Pen(Theme.GraySoft)) g.DrawLine(p, 0, 0, Width, 0);
            int w = Ui.S(38), h = Ui.S(22), x = Width - w - Ui.S(2), y = (Height - h) / 2;
            const TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            int h1 = Ui.LineHeight(Theme.Semi), h2 = Ui.LineHeight(Theme.Small), top = (Height - h1 - h2) / 2;
            TextRenderer.DrawText(g, Text, Theme.Semi, new Rectangle(Ui.S(3), top, x - Ui.S(19), h1), Theme.Text, flags); // in line with the labels above
            TextRenderer.DrawText(g, hint, Theme.Small, new Rectangle(Ui.S(3), top + h1, x - Ui.S(19), h2), Theme.Muted, flags);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color off = hover ? Theme.Faint : Theme.Track, full = hover ? Theme.AccentHover : Theme.Accent;
            var fill = Color.FromArgb((int)(off.R + (full.R - off.R) * knob), (int)(off.G + (full.G - off.G) * knob), (int)(off.B + (full.B - off.B) * knob));
            using (var path = Ui.Round(new RectangleF(x, y, w - 1, h - 1), h / 2f)) using (var b = new SolidBrush(fill)) g.FillPath(b, path);
            float d = h - Ui.S(6), kx = x + Ui.S(3) + (w - 1 - Ui.S(6) - d) * knob;
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, kx, y + Ui.S(3) - 0.5f, d, d);
            if (Focused && ShowFocusCues)
                using (var p = new Pen(Theme.Accent, Ui.Scale * 1.5f))
                using (var path = Ui.Round(new RectangleF(x - Ui.S(3), y - Ui.S(3), w + Ui.S(6) - 1, h + Ui.S(6) - 1), h / 2f + Ui.S(3))) g.DrawPath(p, path);
        }

        protected override AccessibleObject CreateAccessibilityInstance() { return new ToggleReader(this); }

        class ToggleReader : ControlAccessibleObject
        {
            readonly Toggle toggle;
            public ToggleReader(Toggle t) : base(t) { toggle = t; }
            public override string Description { get { return toggle.hint; } }
            public override AccessibleStates State { get { return base.State | (toggle.on ? AccessibleStates.Checked : AccessibleStates.None); } }
            public override void DoDefaultAction() { toggle.OnClick(EventArgs.Empty); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) slide.Dispose();
            base.Dispose(disposing);
        }
    }
}
