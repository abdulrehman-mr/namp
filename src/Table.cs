using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace Namp
{
    /// <summary>One cell: a main line and an optional smaller line under it.</summary>
    class TableCell
    {
        public string Text = "", Sub;
        public Color Color = Theme.Text, SubColor = Theme.Muted;
        public bool Strong;
        /// <summary>The smaller line is a folder path: shorten it in the middle, not at the end.</summary>
        public bool SubIsPath;
        /// <summary>Makes the main line clickable.</summary>
        public string Link;
    }

    class TableRow
    {
        public object Tag;
        public string Glyph;
        public Color Soft = Theme.AccentSoft, Strong = Theme.Accent;
        public TableCell[] Cells;
    }

    /// <summary>
    /// NAMP's table: every row has an icon, two-line cells and its own buttons. Works with mouse, wheel and keyboard
    /// (arrow keys choose row and button, Enter presses it). With Pick = true rows are chosen instead (restore list).
    /// </summary>
    class Table : Control
    {
        readonly string[] heads, buttons;
        readonly float[] weights;
        readonly int[] widths;
        readonly BtnKind[] kinds;
        readonly int rowHeight;
        readonly Tip tip = new Tip();
        public readonly List<TableRow> Rows = new List<TableRow>();

        /// <summary>Row, button number, and where the button is (for menus).</summary>
        public Action<TableRow, int, Rectangle> ButtonClicked;
        public Action<TableRow, int> LinkClicked;
        public Action<TableRow, Point> RightClicked;
        /// <summary>Double click on a row.</summary>
        public Action<TableRow> Opened;
        public string[] ButtonTips = new string[0];

        public bool Pick;
        public int Picked = -1;

        // Shown instead of rows when there are none
        string emptyGlyph, emptyTitle, emptyText, emptyButton;
        Action emptyClick;

        int offset, hotRow = -1, hotButton = -1, hotLink = -1, downButton = -1, keyRow, keyButton, dragFrom = -1, dragOffset;
        bool hotEmpty, hotBar;
        Rectangle thumb, emptyRect;
        string tipText = "";

        /// <param name="columns">"Title|share of the width"</param>
        /// <param name="rowButtons">"Text|width" or "Text|width|tint"; a text ending in " v" gets a drop-down arrow.</param>
        public Table(string[] columns, string[] rowButtons, int rowHeight)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            BackColor = Color.White;
            Dock = DockStyle.Fill;
            heads = columns.Select(c => c.Split('|')[0]).ToArray();
            weights = columns.Select(c => float.Parse(c.Split('|')[1], System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            buttons = rowButtons.Select(b => b.Split('|')[0]).ToArray();
            widths = rowButtons.Select(b => Ui.S(int.Parse(b.Split('|')[1]))).ToArray();
            kinds = rowButtons.Select(b => b.EndsWith("|tint") ? BtnKind.Tint : BtnKind.Soft).ToArray();
            this.rowHeight = Ui.S(rowHeight);
        }

        public void SetEmpty(string glyph, string title, string text, string button = null, Action click = null)
        {
            emptyGlyph = glyph; emptyTitle = title; emptyText = text; emptyButton = button; emptyClick = click;
        }

        /// <summary>Call after changing Rows.</summary>
        public void Reload()
        {
            keyRow = Math.Max(0, Math.Min(keyRow, Rows.Count - 1));
            hotRow = hotButton = hotLink = downButton = -1;
            ScrollTo(offset);
            Invalidate();
        }

        // ---------------- geometry ----------------
        int Head { get { return heads.Any(h => h.Length > 0) ? Ui.S(38) : 0; } }
        int Total { get { return Rows.Count * rowHeight; } }
        int View { get { return Math.Max(0, Height - Head); } }
        int Inner { get { return Width - (Total > View ? Ui.S(12) : 0); } }
        int ButtonsWidth { get { return buttons.Length == 0 ? (Pick ? Ui.S(40) : 0) : widths.Sum() + Ui.S(6) * (buttons.Length - 1) + Ui.S(20); } }

        internal Rectangle RowRect(int i) { return new Rectangle(0, Head + i * rowHeight - offset, Inner, rowHeight); }

        Rectangle ColumnRect(int col)
        {
            int left = Ui.S(14), room = Math.Max(0, Inner - left - ButtonsWidth);
            float sum = weights.Sum(), x = left;
            for (int i = 0; i < col; i++) x += room * weights[i] / sum;
            return new Rectangle((int)x, 0, Math.Max(0, (int)(room * weights[col] / sum) - Ui.S(14)), 0);
        }

        internal Rectangle CellRect(int row, int col)
        {
            var r = RowRect(row);
            var c = ColumnRect(col);
            int icon = col == 0 && Rows[row].Glyph != null ? Ui.S(48) : 0;
            return new Rectangle(c.X + icon, r.Top, Math.Max(0, c.Width - icon), r.Height);
        }

        internal Rectangle ButtonRect(int row, int button)
        {
            var r = RowRect(row);
            int x = r.Right - Ui.S(12), h = Ui.S(32);
            for (int i = buttons.Length - 1; i >= button; i--) x -= widths[i] + (i > button ? Ui.S(6) : 0);
            return new Rectangle(x, r.Top + (r.Height - h) / 2, widths[button], h);
        }

        void ScrollTo(int value)
        {
            value = Math.Max(0, Math.Min(value, Total - View));
            if (value == offset) return;
            offset = value;
            Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); ScrollTo(offset); }

        // ---------------- painting ----------------
        const TextFormatFlags Flags = TextFormatFlags.Left | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.PreserveGraphicsClipping;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.White);
            for (int i = 0; i < Rows.Count; i++)
            {
                var r = RowRect(i);
                if (r.Bottom > Head && r.Top < Height) PaintRow(g, i, r);
            }
            if (Head > 0)
            {
                using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, 0, 0, Width, Head);
                if (Rows.Count > 0)
                    for (int c = 0; c < heads.Length; c++)
                    {
                        var r = ColumnRect(c);
                        TextRenderer.DrawText(g, heads[c], Theme.SmallSemi, new Rectangle(r.X, 0, r.Width, Head), Theme.Muted, Flags | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    }
                if (Rows.Count > 0) using (var p = new Pen(Theme.Border)) g.DrawLine(p, Ui.S(2), Head - 1, Width - Ui.S(2), Head - 1);
            }
            thumb = Ui.PaintThumb(g, new Rectangle(Width - Ui.S(7), Head + Ui.S(6), Ui.S(5), Math.Max(1, View - Ui.S(12))), Total, View, offset, hotBar || dragFrom >= 0);
            emptyRect = Rectangle.Empty;
            if (Rows.Count == 0 && emptyTitle != null) PaintEmpty(g);
        }

        void PaintRow(Graphics g, int i, Rectangle r)
        {
            var row = Rows[i];
            bool picked = Pick && i == Picked, hot = i == hotRow;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (picked || hot)
                using (var path = Ui.Round(new RectangleF(r.X + Ui.S(2), r.Y + Ui.S(2), r.Width - Ui.S(4) - 1, r.Height - Ui.S(4) - 1), Ui.S(10)))
                {
                    using (var b = new SolidBrush(picked ? Theme.AccentSoft : Theme.RowHover)) g.FillPath(b, path);
                    if (picked) using (var p = new Pen(Theme.Accent)) g.DrawPath(p, path);
                }
            if (row.Glyph != null)
            {
                int size = Ui.S(36);
                var box = new Rectangle(Ui.S(14), r.Y + (r.Height - size) / 2, size, size);
                using (var path = Ui.Round(box, Ui.S(10)))
                using (var b = new SolidBrush(picked ? Color.White : row.Soft)) g.FillPath(b, path);
                TextRenderer.DrawText(g, row.Glyph, Theme.IconBig, box, row.Strong, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping);
            }
            g.SmoothingMode = SmoothingMode.Default;
            if (i < Rows.Count - 1 && !Pick)
                using (var p = new Pen(Theme.GraySoft)) g.DrawLine(p, Ui.S(14), r.Bottom - 1, r.Right - Ui.S(12), r.Bottom - 1);

            for (int c = 0; c < row.Cells.Length && c < weights.Length; c++)
            {
                var cell = row.Cells[c];
                var a = CellRect(i, c);
                var font = cell.Strong ? Theme.Semi : Theme.Base;
                int h1 = Ui.LineHeight(font), h2 = cell.Sub != null ? Ui.LineHeight(Theme.Small) : 0, y = a.Top + (a.Height - h1 - h2) / 2;
                var line = new Rectangle(a.X, y, a.Width, h1);
                if (hot && c == hotLink)
                    using (var f = new Font(font, FontStyle.Underline)) TextRenderer.DrawText(g, cell.Text, f, line, cell.Color, Flags | TextFormatFlags.EndEllipsis);
                else TextRenderer.DrawText(g, cell.Text, font, line, cell.Color, Flags | TextFormatFlags.EndEllipsis);
                if (cell.Sub != null)
                    TextRenderer.DrawText(g, cell.Sub, Theme.Small, new Rectangle(a.X, y + h1, a.Width, h2), cell.SubColor, Flags | (cell.SubIsPath ? TextFormatFlags.PathEllipsis : TextFormatFlags.EndEllipsis));
            }

            for (int b = 0; b < buttons.Length; b++)
            {
                bool drop = buttons[b].EndsWith(" v");
                var box = ButtonRect(i, b);
                Ui.PaintButton(g, box, drop ? buttons[b].Substring(0, buttons[b].Length - 2) : buttons[b], Theme.Base, null, drop, kinds[b], hot && b == hotButton, hot && b == downButton, true, true);
                if (Focused && ShowFocusCues && i == keyRow && b == keyButton)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (var p = new Pen(Theme.Accent, Ui.Scale * 1.5f))
                    using (var path = Ui.Round(new RectangleF(box.X - 1.5f, box.Y - 1.5f, box.Width + 2, box.Height + 2), Ui.S(9))) g.DrawPath(p, path);
                    g.SmoothingMode = SmoothingMode.Default;
                }
            }
            if (picked) TextRenderer.DrawText(g, Glyph.Done, Theme.IconBig, new Rectangle(r.Right - Ui.S(40), r.Y, Ui.S(28), r.Height), Theme.Accent, TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
        }

        void PaintEmpty(Graphics g)
        {
            int badge = Ui.S(52), bw = emptyButton == null ? 0 : TextRenderer.MeasureText(emptyButton, Theme.Semi).Width + Ui.S(32), bh = emptyButton == null ? 0 : Ui.S(34);
            int total = badge + Ui.S(14) + Ui.LineHeight(Theme.H2) + Ui.S(4) + Ui.LineHeight(Theme.Base) + (bh > 0 ? Ui.S(18) + bh : 0);
            int y = Math.Max(Ui.S(8), (Height - total) * 2 / 5);
            var box = new Rectangle((Width - badge) / 2, y, badge, badge);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Ui.Round(box, Ui.S(15)))
            using (var b = new SolidBrush(Theme.GraySoft)) g.FillPath(b, path);
            g.SmoothingMode = SmoothingMode.Default;
            const TextFormatFlags center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(g, emptyGlyph, Theme.IconBig, box, Theme.Muted, center | TextFormatFlags.NoPadding);
            y += badge + Ui.S(14);
            TextRenderer.DrawText(g, emptyTitle, Theme.H2, new Rectangle(0, y, Width, Ui.LineHeight(Theme.H2)), Theme.Text, center);
            y += Ui.LineHeight(Theme.H2) + Ui.S(4);
            TextRenderer.DrawText(g, emptyText, Theme.Base, new Rectangle(Ui.S(20), y, Width - Ui.S(40), Ui.LineHeight(Theme.Base)), Theme.Muted, center);
            if (emptyButton == null) return;
            emptyRect = new Rectangle((Width - bw) / 2, y + Ui.LineHeight(Theme.Base) + Ui.S(18), bw, bh);
            Ui.PaintButton(g, emptyRect, emptyButton, Theme.Semi, null, false, BtnKind.Primary, hotEmpty, false, true, true);
        }

        // ---------------- mouse ----------------
        void Hit(Point p, out int row, out int button, out int link, out string full)
        {
            row = button = link = -1;
            full = "";
            if (p.Y < Head || p.X >= Inner || Rows.Count == 0) return;
            int i = (p.Y - Head + offset) / rowHeight;
            if (i < 0 || i >= Rows.Count) return;
            row = i;
            for (int b = 0; b < buttons.Length; b++) if (ButtonRect(i, b).Contains(p)) { button = b; if (b < ButtonTips.Length) full = ButtonTips[b] ?? ""; return; }
            for (int c = 0; c < Rows[i].Cells.Length && c < weights.Length; c++)
            {
                var a = CellRect(i, c);
                if (!a.Contains(p)) continue;
                var cell = Rows[i].Cells[c];
                int w = TextRenderer.MeasureText(cell.Text, cell.Strong ? Theme.Semi : Theme.Base, Size.Empty, Flags).Width;
                bool below = cell.Sub != null && p.Y > a.Top + a.Height / 2;
                if (!below && cell.Link != null && p.X < a.X + Math.Min(w, a.Width) + Ui.S(4)) link = c;
                // Full text of whatever is cut off
                if (below) { if (TextRenderer.MeasureText(cell.Sub, Theme.Small, Size.Empty, Flags).Width > a.Width) full = cell.Sub; }
                else if (w > a.Width) full = cell.Text;
                return;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragFrom >= 0)
            {
                int track = View - Ui.S(12) - thumb.Height;
                if (track > 0) ScrollTo(dragOffset + (int)((long)(e.Y - dragFrom) * (Total - View) / track));
                return;
            }
            int row, button, link;
            string full;
            Hit(e.Location, out row, out button, out link, out full);
            bool empty = emptyRect.Contains(e.Location), bar = Total > View && e.X >= Inner;
            if (row != hotRow || button != hotButton || link != hotLink || empty != hotEmpty || bar != hotBar)
            {
                hotRow = row; hotButton = button; hotLink = link; hotEmpty = empty; hotBar = bar;
                Invalidate();
            }
            Cursor = button >= 0 || link >= 0 || empty || Pick && row >= 0 ? Cursors.Hand : Cursors.Default;
            if (full != tipText) { tipText = full; tip.SetToolTip(this, full); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hotRow = hotButton = hotLink = downButton = -1;
            hotEmpty = hotBar = false;
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (e.Button != MouseButtons.Left) return;
            if (thumb.Contains(e.Location)) { dragFrom = e.Y; dragOffset = offset; return; }
            downButton = e.Clicks > 1 ? -1 : hotButton; // a double click presses a button once
            if (Pick && hotRow >= 0) Picked = keyRow = hotRow;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            int pressed = downButton;
            downButton = dragFrom = -1;
            Invalidate();
            int row, button, link;
            string full;
            Hit(e.Location, out row, out button, out link, out full);
            if (e.Button == MouseButtons.Right) { if (row >= 0 && RightClicked != null) RightClicked(Rows[row], e.Location); return; }
            if (e.Button != MouseButtons.Left) return;
            if (emptyRect.Contains(e.Location)) { if (emptyClick != null) emptyClick(); return; }
            if (row < 0) return;
            keyRow = row;
            if (button >= 0) { if (button == pressed) Press(row, button); }
            else if (link >= 0 && LinkClicked != null) LinkClicked(Rows[row], link);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            int row, button, link;
            string full;
            Hit(e.Location, out row, out button, out link, out full);
            if (e.Button == MouseButtons.Left && row >= 0 && button < 0 && link < 0 && Opened != null) Opened(Rows[row]);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollTo(offset - Math.Sign(e.Delta) * rowHeight);
            OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, e.X, e.Y, 0));
        }

        void Press(int row, int button)
        {
            keyRow = row; keyButton = button;
            if (ButtonClicked != null) ButtonClicked(Rows[row], button, ButtonRect(row, button));
        }

        // ---------------- keyboard ----------------
        protected override bool IsInputKey(Keys keyData)
        {
            switch (keyData) { case Keys.Up: case Keys.Down: case Keys.Left: case Keys.Right: case Keys.Home: case Keys.End: return true; }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (Rows.Count == 0)
            {
                if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && emptyButton != null && emptyClick != null) emptyClick();
                return;
            }
            switch (e.KeyCode)
            {
                case Keys.Up: keyRow = Math.Max(0, keyRow - 1); break;
                case Keys.Down: keyRow = Math.Min(Rows.Count - 1, keyRow + 1); break;
                case Keys.Home: keyRow = 0; break;
                case Keys.End: keyRow = Rows.Count - 1; break;
                case Keys.Left: keyButton = Math.Max(0, keyButton - 1); break;
                case Keys.Right: keyButton = Math.Max(0, Math.Min(buttons.Length - 1, keyButton + 1)); break;
                case Keys.Enter: case Keys.Space: if (buttons.Length > 0) { e.SuppressKeyPress = true; Press(keyRow, keyButton); } return;
                case Keys.Apps: if (RightClicked != null) RightClicked(Rows[keyRow], new Point(Ui.S(60), RowRect(keyRow).Bottom - Ui.S(8))); return;
                default: return;
            }
            if (Pick) Picked = keyRow;
            int top = keyRow * rowHeight;
            if (top < offset) ScrollTo(top); else if (top + rowHeight > offset + View) ScrollTo(top + rowHeight - View);
            Invalidate();
        }

        // In a dialog, Enter on the list means the main button.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            var dialog = Parent as DialogCard;
            if (keyData != Keys.Enter || dialog == null) return base.ProcessCmdKey(ref msg, keyData);
            if ((msg.LParam.ToInt64() & 0x40000000) == 0) dialog.Yes.PerformClick();
            return true;
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }

        // ---------------- screen readers ----------------
        protected override AccessibleObject CreateAccessibilityInstance() { return new TableReader(this); }

        class TableReader : ControlAccessibleObject
        {
            readonly Table table;
            public TableReader(Table t) : base(t) { table = t; }
            public override AccessibleRole Role { get { return AccessibleRole.Table; } }
            public override int GetChildCount() { return table.Rows.Count; }
            public override AccessibleObject GetChild(int index) { return index >= 0 && index < table.Rows.Count ? new RowReader(table, index) : null; }
        }

        class RowReader : AccessibleObject
        {
            readonly Table table;
            readonly int row;
            public RowReader(Table t, int i) { table = t; row = i; }
            public override AccessibleObject Parent { get { return table.AccessibilityObject; } }
            public override AccessibleRole Role { get { return AccessibleRole.Row; } }
            public override string Name
            {
                get { return row >= table.Rows.Count ? "" : string.Join(", ", table.Rows[row].Cells.Select(c => c.Sub == null ? c.Text : c.Text + ", " + c.Sub)); }
                set { }
            }
            public override Rectangle Bounds { get { return table.RectangleToScreen(table.RowRect(row)); } }
            public override string DefaultAction { get { return table.buttons.Length > 0 ? table.buttons[0] : ""; } }
            public override void DoDefaultAction() { if (row < table.Rows.Count && table.buttons.Length > 0) table.Press(row, 0); }
        }
    }
}
