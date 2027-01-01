using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace Namp
{
    class LogLine
    {
        /// <summary>Optional, shown in grey in front of the text.</summary>
        public string Time;
        public string Text;
        public Color Color;
    }

    /// <summary>
    /// Coloured read-only text (activity and logs) with the same slim scroll bar as the tables. Follows new
    /// lines while the end is in view, and stays where it is while the user reads further up.
    /// </summary>
    class LogView : Control
    {
        static readonly Color[] Palette = { Theme.Text, Theme.Muted, Theme.Faint, Theme.Red, Theme.Amber, Theme.Green };
        readonly Box box = new Box();
        readonly Panel clip = new Panel { BackColor = Color.White };
        readonly int indent;
        int dragFrom = -1, dragPos, rowHeight;
        bool hot;
        Rectangle thumb;

        /// <param name="indent">How many characters the following lines of a long entry are moved in.</param>
        public LogView(int indent)
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            this.indent = indent;
            BackColor = Color.White;
            Dock = DockStyle.Fill;
            box.VScroll += (s, e) => Invalidate();
            clip.Controls.Add(box);
            Controls.Add(clip);
        }

        /// <summary>Draws the text off screen first (WS_EX_COMPOSITED); otherwise rows flash when a new line arrives.</summary>
        protected override CreateParams CreateParams { get { var p = base.CreateParams; p.ExStyle |= 0x02000000; return p; } }

        /// <summary>The text box itself; Windows' own scroll bar is always there but lies outside the visible part.</summary>
        class Box : RichTextBox
        {
            public Box()
            {
                ReadOnly = true;
                BorderStyle = BorderStyle.None;
                BackColor = Color.White;
                Font = Theme.Mono;
                DetectUrls = false;
                HideSelection = false;
                ScrollBars = RichTextBoxScrollBars.ForcedVertical;
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x007B /* WM_CONTEXTMENU */) { InputBox.OpenMenu(this, m.LParam); return; }
                base.WndProc(ref m);
                if (m.Msg == 0x0007 || m.Msg == 0x0100 || m.Msg == 0x0201 || m.Msg == 0x0202) HideCaret(Handle); // focus, key, mouse: read-only text needs no blinking cursor
            }
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            bool follow = AtEnd;
            int h = rowHeight > 0 && Height > rowHeight ? Height - Height % rowHeight : Height; // whole rows only
            clip.Bounds = new Rectangle(0, 0, Math.Max(0, Width - Ui.S(14)), h);
            box.Bounds = new Rectangle(0, 0, clip.Width + SystemInformation.VerticalScrollBarWidth, h);
            if (follow) ScrollToEnd();
        }

        void MeasureRows()
        {
            if (rowHeight > 0 || box.TextLength == 0 || !box.IsHandleCreated) return;
            int second = box.GetFirstCharIndexFromLine(1);
            if (second <= 0) return;
            rowHeight = Math.Max(0, box.GetPositionFromCharIndex(second).Y - box.GetPositionFromCharIndex(0).Y);
            if (rowHeight > 0) PerformLayout();
        }

        // ---------------- content ----------------
        public string Content { get { return box.Text; } }
        public int Length { get { return box.TextLength; } }

        /// <summary>The user has scrolled up or selected something.</summary>
        public bool Reading { get { return box.SelectionLength > 0 || !AtEnd; } }

        /// <summary>Replaces everything. Written as one rich text, which stays fast with thousands of lines.</summary>
        public void Show(IEnumerable<LogLine> lines)
        {
            var s = new StringBuilder("{\\rtf1\\ansi\\deff0{\\fonttbl{\\f0\\fmodern Consolas;}}{\\colortbl ;");
            foreach (var c in Palette) s.Append("\\red" + c.R + "\\green" + c.G + "\\blue" + c.B + ";");
            s.Append("}\\uc1\\pard\\li" + indent * 105 + "\\fi-" + indent * 105 + "\\sl264\\slmult1\\f0\\fs19 ");
            bool first = true;
            foreach (var l in lines)
            {
                if (!first) s.Append("\\par\n");
                first = false;
                if (l.Time != null) Write(s, l.Time, Theme.Faint);
                Write(s, l.Text, l.Color);
            }
            s.Append("}");
            Quietly(() => box.Rtf = s.ToString());
            MeasureRows();
            ScrollToEnd();
        }

        static void Write(StringBuilder s, string text, Color color)
        {
            s.Append("\\cf" + (Array.IndexOf(Palette, color) + 1) + " ");
            foreach (char c in text)
            {
                if (c == '\\' || c == '{' || c == '}') s.Append('\\').Append(c);
                else if (c == '\t') s.Append("    ");
                else if (c == '\n') s.Append("\\line ");
                else if (c > 126) s.Append("\\u" + (short)c + "?");
                else if (c >= ' ') s.Append(c);
            }
        }

        public void Add(LogLine line)
        {
            bool follow = AtEnd;
            int from = box.SelectionStart, length = box.SelectionLength;
            Quietly(() =>
            {
                if (box.TextLength > 300000)
                {
                    box.Select(0, box.GetFirstCharIndexFromLine(box.GetLineFromCharIndex(box.TextLength / 2)));
                    box.ReadOnly = false; // otherwise deleting is refused
                    box.SelectedText = "";
                    box.ReadOnly = true;
                    length = 0;
                }
                if (box.TextLength > 0) box.AppendText("\n");
                Append(line.Time ?? "", Theme.Faint);
                Append(line.Text, line.Color);
                if (!follow) box.Select(from, length);
            });
            MeasureRows();
            if (follow) ScrollToEnd();
        }

        void Append(string text, Color color)
        {
            box.Select(box.TextLength, 0);
            box.SelectionColor = color;
            box.AppendText(text);
        }

        void Quietly(Action change)
        {
            var at = new Point();
            SendMessage(box.Handle, 0x04DD /* EM_GETSCROLLPOS */, IntPtr.Zero, ref at);
            SendMessage(box.Handle, 0x000B /* WM_SETREDRAW */, IntPtr.Zero, IntPtr.Zero);
            try { change(); }
            finally
            {
                SendMessage(box.Handle, 0x04DE /* EM_SETSCROLLPOS */, IntPtr.Zero, ref at);
                SendMessage(box.Handle, 0x000B, (IntPtr)1, IntPtr.Zero);
                Invalidate(true);
            }
        }

        // ---------------- scrolling ----------------
        [StructLayout(LayoutKind.Sequential)]
        struct ScrollInfo { public int Size, Mask, Min, Max, Page, Pos, TrackPos; }

        ScrollInfo Info()
        {
            var i = new ScrollInfo { Size = 28, Mask = 7 };
            if (box.IsHandleCreated) GetScrollInfo(box.Handle, 1, ref i);
            return i;
        }

        /// <summary>Everything is visible. Windows does not tell: it leaves the old scroll range in place when a text gets short enough.</summary>
        bool Fits
        {
            get
            {
                if (!box.IsHandleCreated || box.TextLength == 0) return true;
                Point first = new Point(), last = new Point();
                SendMessage(box.Handle, 0x00D6 /* EM_POSFROMCHAR */, ref first, IntPtr.Zero);
                SendMessage(box.Handle, 0x00D6, ref last, (IntPtr)box.TextLength);
                return last.Y - first.Y + Math.Max(rowHeight, box.Font.Height) <= box.Height;
            }
        }

        bool AtEnd { get { var i = Info(); return i.Pos + i.Page >= i.Max - box.Font.Height || Fits; } }

        void ScrollToEnd()
        {
            if (!box.IsHandleCreated) return;
            SendMessage(box.Handle, 0x0115 /* WM_VSCROLL */, (IntPtr)7 /* bottom */, IntPtr.Zero);
            Invalidate();
        }

        void ScrollLines(int lines)
        {
            SendMessage(box.Handle, 0x00B6 /* EM_LINESCROLL */, IntPtr.Zero, (IntPtr)lines);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.White);
            thumb = Rectangle.Empty;
            if (Fits) return;
            var i = Info();
            thumb = Ui.PaintThumb(e.Graphics, new Rectangle(Width - Ui.S(7), Ui.S(2), Ui.S(5), Math.Max(1, Height - Ui.S(4))), i.Max, i.Page, Math.Min(i.Pos, Math.Max(0, i.Max - i.Page)), hot || dragFrom >= 0);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left || thumb.IsEmpty) return;
            if (e.Y >= thumb.Top && e.Y <= thumb.Bottom) { dragFrom = e.Y; dragPos = Info().Pos; }
            else ScrollLines((e.Y < thumb.Top ? -1 : 1) * Math.Max(1, Info().Page / box.Font.Height - 1)); // one page
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!hot) { hot = true; Invalidate(); }
            int room = Height - Ui.S(4) - thumb.Height;
            if (dragFrom < 0 || room <= 0) return;
            var i = Info();
            int target = dragPos + (int)((long)(e.Y - dragFrom) * (i.Max - i.Page) / room);
            int lines = (target - i.Pos) / Math.Max(1, box.Font.Height);
            if (lines != 0) ScrollLines(lines);
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragFrom = -1; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = false; Invalidate(); }
        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); ScrollLines(-Math.Sign(e.Delta) * 3); }

        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref Point p);
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr h, int msg, ref Point p, IntPtr l);
        [DllImport("user32.dll")]
        static extern bool GetScrollInfo(IntPtr h, int bar, ref ScrollInfo info);
        [DllImport("user32.dll")]
        static extern bool HideCaret(IntPtr h);
    }
}
