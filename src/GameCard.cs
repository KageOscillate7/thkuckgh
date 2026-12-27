using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace PCTweaker
{
    /// <summary>A game with one button that optimizes it and one that puts its settings back.</summary>
    class GameCard : Panel
    {
        public readonly FlatButton Optimize = new FlatButton { Primary = true }, Undo = new FlatButton();
        public RegistryTweak Tweak;
        string status = "";
        Color statusColor = Theme.Muted;

        public GameCard()
        {
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Theme.Surface;
            Controls.Add(Optimize);
            Controls.Add(Undo);
        }

        public void Set(RegistryTweak tweak)
        {
            Tweak = tweak;
            bool found = tweak.Values.Length > 0, done = false, undo = false;
            status = Lang.T("game.missing");
            statusColor = Theme.Muted;
            try
            {
                done = found && tweak.IsApplied;
                undo = found && tweak.CanUndo;
                if (found) status = Lang.T(done ? "game.done" : "game.ready");
                if (done) statusColor = Theme.Good;
            }
            catch (Exception error)
            {
                found = false;
                status = error.Message;
                statusColor = Theme.Warn;
            }
            Optimize.Text = done ? Lang.T("game.done") : Lang.T("btn.optimize", tweak.Name);
            Optimize.Glyph = Icons.Glyph(done ? "apply" : "optimize");
            Optimize.Enabled = found && !done;
            Undo.Text = Lang.T("btn.gameundo");
            Undo.Glyph = Icons.Glyph("undo");
            Undo.Visible = undo;
            PerformLayout();
            Invalidate();
        }

        int Pad { get { return Theme.Px(24); } }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int height = Theme.Px(44), width = Width - Pad * 2, y = Height - Pad - Theme.Px(34);
            Undo.SetBounds(Pad, y, width, Theme.Px(34));
            Optimize.SetBounds(Pad, y - Theme.Px(8) - height, width, height);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            Theme.Box(g, ClientRectangle, 12, Theme.Surface, Theme.Border);
            if (Tweak == null) return;

            int size = Math.Min(Theme.Px(96), Math.Max(Theme.Px(40), Height - Theme.Px(320))), y = Pad;
            var area = new Rectangle((Width - size) / 2, y, size, size);
            var image = Icons.Game(Tweak.Id, Theme.Px(96));
            if (image != null)
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(image, area);
            }
            else
            {
                Theme.Box(g, area, 16, Theme.Hover, Theme.Hover);
                Icons.Draw(g, Icons.Glyph("games"), area, Theme.Muted, true);
            }

            int width = Width - Pad * 2;
            y = area.Bottom + Theme.Px(14);
            y = Line(g, Tweak.Name, Theme.Title, Theme.Text, y, width) + Theme.Px(2);
            y = Line(g, status, Theme.BodyStrong, statusColor, y, width) + Theme.Px(12);
            TextRenderer.DrawText(g, Tweak.Details, Theme.Body, new Rectangle(Pad, y, width, Math.Max(0, Optimize.Top - y - Theme.Px(8))),
                Theme.Muted, Theme.Wrap | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
        }

        int Line(Graphics g, string text, Font font, Color color, int y, int width)
        {
            int height = Theme.Measure(text, font, width).Height;
            TextRenderer.DrawText(g, text, font, new Rectangle(Pad, y, width, height), color, Theme.Wrap | TextFormatFlags.HorizontalCenter);
            return y + height;
        }
    }
}
