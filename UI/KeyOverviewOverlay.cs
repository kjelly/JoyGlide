using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace JoyGlide
{
    /// <summary>
    /// The "按鍵一覽" cheat sheet: every mapping in effect for the focused
    /// program, in columns. It never takes focus and lets clicks through, so
    /// the program underneath keeps working; it hides itself after a while.
    /// </summary>
    public class KeyOverviewOverlay : Form
    {
        private const int Pad = 16;
        private const int TitleH = 40;
        private const int HeadH = 24;
        private const int ItemH = 24;
        private const int FooterH = 26;
        private const int MaxColW = 236;
        private const int MinColW = 150;
        private const int KeyW = 46;
        private const int ScreenMargin = 24;

        internal const int AutoHideMs = 20000;

        private static readonly Color PanelColor = Color.FromArgb(20, 20, 30);
        private static readonly Color KeyColor = Color.FromArgb(0, 160, 255);
        private static readonly Color AppKeyColor = Color.FromArgb(255, 170, 60);

        private readonly List<KeyOverviewSection> _sections;
        private readonly string _title;
        private readonly int _colW;
        private readonly System.Windows.Forms.Timer _hideTimer = new();

        /// <summary>The process this sheet was built for; it is stale once focus moves elsewhere.</summary>
        internal string Process { get; }

        internal KeyOverviewOverlay(List<KeyOverviewSection> sections, string process, Rectangle screen)
        {
            _sections = sections;
            Process = process;
            _title = process.Length > 0 ? $"按鍵一覽 — {process}" : "按鍵一覽";

            FormBorderStyle = FormBorderStyle.None;
            BackColor = PanelColor;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Opacity = 0.95;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);

            int cols = Math.Max(1, sections.Count);
            int rows = 1;
            foreach (var s in sections) rows = Math.Max(rows, s.Items.Count);

            // Shrink the columns rather than run off a small (or DPI-virtualised) screen.
            int available = screen.Width - 2 * ScreenMargin - (cols + 1) * Pad;
            _colW = Math.Clamp(available / cols, MinColW, MaxColW);

            Size = new Size(cols * _colW + (cols + 1) * Pad,
                            TitleH + HeadH + rows * ItemH + FooterH + Pad);
            Location = new Point(
                screen.X + Math.Max(0, (screen.Width - Width) / 2),
                screen.Y + Math.Max(0, (screen.Height - Height) / 2));

            _hideTimer.Interval = AutoHideMs;
            _hideTimer.Tick += (_, _) => Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _hideTimer.Start();
        }

        protected override void OnPaint(PaintEventArgs e) => PaintSheet(e.Graphics);

        /// <summary>Draw the sheet into <paramref name="g"/>; also used to render previews.</summary>
        internal void PaintSheet(Graphics g)
        {
            g.Clear(PanelColor);
            using (var border = new Pen(Color.FromArgb(70, 70, 95), 1.5f))
                g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

            using var titleFont = new Font("Segoe UI", 12F, FontStyle.Bold);
            using var headFont = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            using var keyFont = new Font("Segoe UI", 10F, FontStyle.Bold);
            using var labelFont = new Font("Segoe UI", 9.5F);
            using var smallFont = new Font("Segoe UI", 8.5F);

            const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                                          TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis |
                                          TextFormatFlags.VerticalCenter;

            TextRenderer.DrawText(g, _title, titleFont, new Rectangle(Pad, 0, Width - 2 * Pad, TitleH),
                Color.FromArgb(190, 190, 245), Flags);
            using (var sep = new Pen(Color.FromArgb(50, 50, 75)))
                g.DrawLine(sep, Pad, TitleH - 2, Width - Pad, TitleH - 2);

            int top = TitleH + 2;
            for (int c = 0; c < _sections.Count; c++)
            {
                var section = _sections[c];
                int x = Pad + c * (_colW + Pad);
                TextRenderer.DrawText(g, section.Title, headFont, new Rectangle(x, top, _colW, HeadH),
                    Color.FromArgb(150, 150, 185), Flags);

                for (int i = 0; i < section.Items.Count; i++)
                {
                    var item = section.Items[i];
                    int y = top + HeadH + i * ItemH;
                    TextRenderer.DrawText(g, item.Key, keyFont, new Rectangle(x, y, KeyW, ItemH),
                        item.AppSpecific ? AppKeyColor : KeyColor, Flags);
                    TextRenderer.DrawText(g, item.Label, labelFont,
                        new Rectangle(x + KeyW + 6, y, _colW - KeyW - 6, ItemH),
                        Color.FromArgb(215, 215, 235), Flags);
                }
            }

            var footer = new Rectangle(Pad, Height - FooterH - 4, Width - 2 * Pad, FooterH);
            TextRenderer.DrawText(g, "橘色：此程式專用的對應", smallFont, footer, AppKeyColor, Flags);
            TextRenderer.DrawText(g, "再按一次關閉", smallFont, footer, Color.FromArgb(140, 140, 170),
                Flags | TextFormatFlags.Right);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                // WS_EX_NOACTIVATE | WS_EX_TOPMOST | WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT (click-through)
                cp.ExStyle |= 0x08000000 | 0x00000008 | 0x00000080 | 0x00000020;
                return cp;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _hideTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
