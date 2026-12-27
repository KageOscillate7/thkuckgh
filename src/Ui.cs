using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PCTweaker
{
    static class Theme
    {
        public static readonly Color Back = Color.FromArgb(16, 17, 20);
        public static readonly Color Surface = Color.FromArgb(24, 26, 31);
        public static readonly Color Hover = Color.FromArgb(31, 34, 40);
        public static readonly Color Tile = Color.FromArgb(37, 42, 56);
        public static readonly Color Border = Color.FromArgb(46, 50, 58);
        public static readonly Color Text = Color.FromArgb(236, 237, 239);
        public static readonly Color Muted = Color.FromArgb(150, 155, 165);
        public static readonly Color Accent = Color.FromArgb(124, 168, 255);
        public static readonly Color Good = Color.FromArgb(95, 211, 154);
        public static readonly Color Warn = Color.FromArgb(240, 179, 91);

        static readonly float scale = ReadScale();

        public static readonly Font Body = new Font("Segoe UI", 9f);
        public static readonly Font BodyStrong = new Font("Segoe UI Semibold", 9f);
        public static readonly Font Strong = new Font("Segoe UI Semibold", 10f);
        public static readonly Font Title = new Font("Segoe UI Semibold", 15f);

        public const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        public const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter
            | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        static float ReadScale()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
        }

        /// <summary>Converts a size designed at 100% to the current display scaling.</summary>
        public static int Px(int size) { return (int)Math.Round(size * scale); }

        public static Size Measure(string text, Font font, int width)
        {
            return TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), Wrap);
        }

        public static void Box(Graphics g, Rectangle r, int radius, Color fill, Color border)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = Px(radius) * 2;
            using (var path = new GraphicsPath())
            using (var brush = new SolidBrush(fill))
            using (var pen = new Pen(border))
            {
                r.Width--; r.Height--;
                path.AddArc(r.X, r.Y, d, d, 180, 90);
                path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
                path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
        }

        public static void Tick(Graphics g, Rectangle r, bool on)
        {
            Box(g, r, 4, on ? Accent : Back, on ? Accent : Muted);
            if (!on) return;
            using (var pen = new Pen(Back, Px(2)))
                g.DrawLines(pen, new[]
                {
                    new PointF(r.X + r.Width * .25f, r.Y + r.Height * .5f),
                    new PointF(r.X + r.Width * .43f, r.Y + r.Height * .68f),
                    new PointF(r.X + r.Width * .75f, r.Y + r.Height * .3f)
                });
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        public static void DarkTitleBar(IntPtr window)
        {
            int on = 1;
            try
            {
                // 20 is the documented attribute; Windows 10 before 2004 used 19.
                if (DwmSetWindowAttribute(window, 20, ref on, 4) != 0) DwmSetWindowAttribute(window, 19, ref on, 4);
            }
            catch (TypeLoadException) { }
        }
    }

    class FlatButton : Button
    {
        public bool Arrow;
        public string Glyph = "";
        bool primary, hover;

        public bool Primary
        {
            get { return primary; }
            set { primary = value; Font = value ? Theme.BodyStrong : Theme.Body; }
        }

        public FlatButton() { UseMnemonic = false; Font = Theme.Body; }

        public void Fit()
        {
            Size = new Size(TextRenderer.MeasureText(Text, Font).Width + Theme.Px((Arrow ? 42 : 28) + (Glyph == "" ? 0 : 22)), Theme.Px(34));
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            bool filled = Primary && Enabled;
            Color fill = filled ? (hover ? ControlPaint.Light(Theme.Accent, .4f) : Theme.Accent)
                : hover && Enabled ? Theme.Hover : Theme.Surface;
            Color border = Focused && ShowFocusCues ? Theme.Text : filled ? fill : Theme.Border;
            e.Graphics.Clear(Parent.BackColor);
            Theme.Box(e.Graphics, ClientRectangle, 7, fill, border);
            Color text = !Enabled ? Color.FromArgb(105, 110, 120) : filled ? Theme.Back : Theme.Text;
            int icon = Glyph == "" ? 0 : Theme.Px(22), room = Width - Theme.Px(Arrow ? 14 : 0);
            int left = (room - icon - TextRenderer.MeasureText(Text, Font).Width) / 2;
            Icons.Draw(e.Graphics, Glyph, new Rectangle(left + Theme.Px(4), 0, icon, Height), text);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(icon, 0, room - icon, Height), text, Theme.Center);
            if (!Arrow) return;
            int x = Width - Theme.Px(20), y = Height / 2 - Theme.Px(2), size = Theme.Px(4);
            using (var pen = new Pen(Theme.Muted, Theme.Px(3) / 2f))
                e.Graphics.DrawLines(pen, new[] { new Point(x - size, y), new Point(x, y + size), new Point(x + size, y) });
        }
    }

    class NavButton : RadioButton
    {
        public string Glyph = "";
        bool hover;

        int IconWidth { get { return Glyph == "" ? 0 : Theme.Px(24); } }

        public NavButton() { UseMnemonic = false; Font = Theme.Strong; Cursor = Cursors.Hand; }

        public void Fit()
        {
            Size = new Size(Theme.Measure(Text, Font, int.MaxValue).Width + IconWidth + Theme.Px(2), Theme.Px(36));
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Parent.BackColor);
            Icons.Draw(e.Graphics, Glyph, new Rectangle(0, 0, Theme.Px(18), Height), Checked ? Theme.Accent : hover ? Theme.Text : Theme.Muted);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(IconWidth, 0, Width - IconWidth, Height),
                Checked || hover ? Theme.Text : Theme.Muted, Theme.Center | TextFormatFlags.NoPadding);
            if (Checked)
                using (var brush = new SolidBrush(Theme.Accent))
                    e.Graphics.FillRectangle(brush, 0, Height - Theme.Px(2), Width, Theme.Px(2));
            if (Focused && ShowFocusCues)
                using (var pen = new Pen(Theme.Muted)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    class FlatCheck : CheckBox
    {
        public FlatCheck() { UseMnemonic = false; Font = Theme.Body; }

        public void Fit()
        {
            Size = new Size(TextRenderer.MeasureText(Text, Font).Width + Theme.Px(30), Theme.Px(34));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            int box = Theme.Px(16), left = box + Theme.Px(8);
            e.Graphics.Clear(Parent.BackColor);
            Theme.Tick(e.Graphics, new Rectangle(0, (Height - box) / 2, box, box), Checked);
            TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(left, 0, Width - left, Height),
                Focused && ShowFocusCues ? Theme.Text : Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>A card in the list. Derives from CheckBox so keyboard and screen readers keep working.</summary>
    class Row : CheckBox
    {
        public string Details = "", Status = "", Gain = "", Glyph = "";
        /// <summary>Shown instead of the glyph. Owned by Icons.</summary>
        public Image Picture;
        public Color StatusColor = Theme.Muted;
        public bool Selectable = true, OneLineDetails;
        bool hover;

        public Row() { UseMnemonic = false; Font = Theme.Body; }

        int IconLeft { get { return Theme.Px(Selectable ? 48 : 16); } }
        int TextLeft { get { return IconLeft + Theme.Px(50); } }
        int SideWidth { get { return Theme.Px(170); } }
        int TextWidth { get { return Width - TextLeft - SideWidth - Theme.Px(36); } }

        public void Fit(int width)
        {
            Width = width;
            int pad = Theme.Px(14);
            int main = Theme.Measure(Text, Theme.Strong, TextWidth).Height + Theme.Px(3)
                + (OneLineDetails ? Font.Height : Theme.Measure(Details, Font, TextWidth).Height);
            int side = Theme.Measure(Status, Font, SideWidth).Height + Theme.Px(3) + Theme.Measure(Gain, Font, SideWidth).Height;
            Height = Math.Max(Math.Max(main, side), Theme.Px(36)) + pad * 2;
            AccessibleName = Text + ". " + Status;
            AccessibleDescription = Details;
        }

        void DrawIcon(Graphics g, Rectangle area)
        {
            Theme.Box(g, area, 8, Theme.Tile, Theme.Tile);
            if (Picture == null) Icons.Draw(g, Glyph, area, Theme.Accent, true);
            else
            {
                area.Inflate(-Theme.Px(6), -Theme.Px(6));
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(Picture, area);
            }
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; base.OnMouseEnter(e); Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; base.OnMouseLeave(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int pad = Theme.Px(14), gap = Theme.Px(3);
            g.Clear(Parent.BackColor);
            Theme.Box(g, ClientRectangle, 9, hover && Selectable ? Theme.Hover : Theme.Surface,
                Focused && ShowFocusCues ? Theme.Text : Selectable && Checked ? Theme.Accent : Theme.Surface);
            if (Selectable)
                Theme.Tick(g, new Rectangle(Theme.Px(16), pad + Theme.Px(9), Theme.Px(18), Theme.Px(18)), Checked);
            DrawIcon(g, new Rectangle(IconLeft, pad, Theme.Px(36), Theme.Px(36)));

            int nameHeight = Theme.Measure(Text, Theme.Strong, TextWidth).Height;
            TextRenderer.DrawText(g, Text, Theme.Strong, new Rectangle(TextLeft, pad, TextWidth, nameHeight), Theme.Text, Theme.Wrap);
            var body = new Rectangle(TextLeft, pad + nameHeight + gap, TextWidth, Height - pad - nameHeight - gap);
            TextRenderer.DrawText(g, Details, Font, body, Theme.Muted, OneLineDetails
                ? TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding
                : Theme.Wrap);

            int x = Width - SideWidth - Theme.Px(18);
            int statusHeight = Status == "" ? 0 : Theme.Measure(Status, Font, SideWidth).Height + gap;
            TextRenderer.DrawText(g, Status, Font, new Rectangle(x, pad, SideWidth, Height), StatusColor, Theme.Wrap | TextFormatFlags.Right);
            TextRenderer.DrawText(g, Gain, Font, new Rectangle(x, pad + statusHeight, SideWidth, Height), Theme.Muted, Theme.Wrap | TextFormatFlags.Right);
        }
    }

    /// <summary>Scrolling column of rows with a thin dark scrollbar; the native one cannot be coloured.</summary>
    class RowList : Panel
    {
        readonly Panel content = new Panel { BackColor = Theme.Back };
        int offset, grab = -1;

        public RowList()
        {
            BackColor = Theme.Back;
            DoubleBuffered = true;
            Controls.Add(content);
        }

        public IEnumerable<Row> Rows { get { return content.Controls.Cast<Row>(); } }

        public void SetRows(IEnumerable<Row> rows)
        {
            var old = Rows.ToArray();
            content.SuspendLayout();
            content.Controls.Clear();
            foreach (var row in old) row.Dispose();
            foreach (var row in rows)
            {
                row.Enter += delegate(object sender, EventArgs e) { Reveal((Row)sender); };
                content.Controls.Add(row);
            }
            content.ResumeLayout();
            Arrange();
        }

        void Arrange()
        {
            int width = Width - Theme.Px(14), y = 0;
            if (width < Theme.Px(300)) return;
            foreach (var row in Rows)
            {
                row.Fit(width);
                row.Location = new Point(0, y);
                y += row.Height + Theme.Px(8);
            }
            content.Size = new Size(width, y);
            ScrollTo(offset);
        }

        void ScrollTo(int value)
        {
            offset = Math.Max(0, Math.Min(value, content.Height - Height));
            content.Location = new Point(0, -offset);
            Invalidate();
        }

        void Reveal(Row row)
        {
            if (row.Top < offset) ScrollTo(row.Top);
            else if (row.Bottom > offset + Height) ScrollTo(row.Bottom - Height);
        }

        Rectangle Thumb
        {
            get
            {
                if (content.Height <= Height) return Rectangle.Empty;
                int size = Math.Max(Theme.Px(32), Height * Height / content.Height);
                int top = (int)((long)offset * (Height - size) / (content.Height - Height));
                return new Rectangle(Width - Theme.Px(7), top, Theme.Px(6), size);
            }
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

        protected override void OnMouseWheel(MouseEventArgs e) { ScrollTo(offset - e.Delta * Theme.Px(80) / 120); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            var thumb = Thumb;
            if (thumb.IsEmpty) return;
            grab = e.Y >= thumb.Top && e.Y < thumb.Bottom ? e.Y - thumb.Top : thumb.Height / 2;
            OnMouseMove(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (grab < 0) return;
            ScrollTo((int)((long)(e.Y - grab) * (content.Height - Height) / Math.Max(1, Height - Thumb.Height)));
        }

        protected override void OnMouseUp(MouseEventArgs e) { grab = -1; }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (!Thumb.IsEmpty) Theme.Box(e.Graphics, Thumb, 2, Theme.Border, Theme.Border);
        }
    }

    class DarkMenu : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Theme.Surface); }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var pen = new Pen(Theme.Border))
                e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected) return;
            using (var brush = new SolidBrush(Theme.Border))
                e.Graphics.FillRectangle(brush, 2, 0, e.Item.Width - 4, e.Item.Height);
        }
    }

    class Dialog : Form
    {
        /// <summary>
        /// Returns true for the confirm button. When there is a cancel button it has the initial focus,
        /// and with a countdown it is chosen automatically at zero.
        /// </summary>
        public static bool Show(IWin32Window owner, Func<int, string> text, string confirm, string cancel, int seconds)
        {
            int pad = Theme.Px(24), width = Theme.Px(440);
            using (var dialog = new Dialog())
            using (var timer = new Timer { Interval = 1000 })
            {
                var label = new Label
                {
                    Text = text(seconds), UseMnemonic = false, Location = new Point(pad, pad),
                    Size = new Size(width - pad * 2, Theme.Measure(text(seconds), Theme.Body, width - pad * 2 - Theme.Px(8)).Height + Theme.Px(8))
                };
                var ok = new FlatButton { Text = confirm, Primary = true, DialogResult = DialogResult.OK };
                ok.Fit();
                dialog.ClientSize = new Size(width, label.Bottom + ok.Height + Theme.Px(40));
                ok.Location = new Point(width - pad - ok.Width, label.Bottom + Theme.Px(18));
                if (cancel != null)
                {
                    var no = new FlatButton { Text = cancel, DialogResult = DialogResult.Cancel };
                    no.Fit();
                    no.Location = new Point(ok.Left - no.Width - Theme.Px(8), ok.Top);
                    dialog.Controls.Add(no);
                    dialog.CancelButton = no;
                    dialog.ActiveControl = no;
                }
                else dialog.CancelButton = ok;
                dialog.Controls.Add(ok);
                dialog.Controls.Add(label);
                dialog.StartPosition = owner == null ? FormStartPosition.CenterScreen : FormStartPosition.CenterParent;
                dialog.ShowInTaskbar = owner == null;

                timer.Tick += delegate
                {
                    if (--seconds <= 0) dialog.DialogResult = DialogResult.Cancel;
                    else label.Text = text(seconds);
                };
                if (seconds > 0) timer.Start();
                return dialog.ShowDialog(owner) == DialogResult.OK;
            }
        }

        Dialog()
        {
            Text = "PC Tweaker";
            Font = Theme.Body;
            BackColor = Theme.Surface;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.None;
            AutoScaleMode = AutoScaleMode.None;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var pen = new Pen(Theme.Border)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }
}
