using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace JoyGlide
{
    /// <summary>
    /// The letter wheel shown while LB is held and the left stick is in use:
    /// eight petals of four characters, each placed where its face button sits
    /// on the pad. Clicks pass through it and it never takes focus, so the
    /// program underneath keeps receiving what is typed.
    /// </summary>
    public class LetterWheelOverlay : OverlayForm
    {
        private const int WheelSize = 420;
        private const int FooterHeight = 44;
        private const int PetalDistance = 150;
        private const int PetalRadius = 52;
        private const int CellOffset = 24;
        private const int CentreRadius = 44;
        private const int ScreenGutter = 60;

        // Y, X, B, A as they sit on the pad, in the colours printed on it.
        private static readonly Point[] CellOffsets =
            { new(0, -CellOffset), new(-CellOffset, 0), new(CellOffset, 0), new(0, CellOffset) };
        private static readonly Color[] ButtonColors =
        {
            Color.FromArgb(240, 200, 60), Color.FromArgb(80, 160, 255),
            Color.FromArgb(240, 95, 85), Color.FromArgb(95, 205, 115),
        };
        private static readonly string[] CentreLabels = { "空白", "⌫", "Esc", "↵" };

        private int _sector = -1;
        private WheelPage _page = WheelPage.Letters;

        public LetterWheelOverlay()
        {
            BackColor = Color.FromArgb(15, 15, 23);
            Opacity = 0.92;
            Size = new Size(WheelSize, WheelSize + FooterHeight);

            // Bottom centre, above the gesture pads when they are shown.
            var screen = Screen.PrimaryScreen ?? Screen.FromPoint(Cursor.Position);
            bool gesturePads = Program._config.EnableStickGestures && Program._config.ShowStickGestureOverlay;
            int reserve = gesturePads ? StickGestureOverlay.ReservedBottomHeight + 16 : ScreenGutter;
            int y = screen.Bounds.Bottom - reserve - Height;
            Location = new Point(screen.Bounds.X + (screen.Bounds.Width - Width) / 2,
                Math.Max(screen.Bounds.Y + 10, y));

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
        }

        protected override bool ClickThrough => true;
        protected override bool RaiseToTopOnShown => true;

        /// <summary>Show which sector the stick points at (-1 = centre) and which page is up.</summary>
        internal void SetState(int sector, WheelPage page)
        {
            if (_sector == sector && _page == page) return;
            _sector = sector;
            _page = page;
            if (IsHandleCreated) Invalidate();
        }

        private static Point PetalCentre(int sector)
        {
            // Sector 0 is up, then clockwise; screen Y grows downwards.
            double a = sector * Math.PI / 4.0;
            return new Point(
                WheelSize / 2 + (int)Math.Round(Math.Sin(a) * PetalDistance),
                WheelSize / 2 - (int)Math.Round(Math.Cos(a) * PetalDistance));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using var petalFill = new SolidBrush(Color.FromArgb(32, 32, 46));
            using var petalBorder = new Pen(Color.FromArgb(60, 60, 85));
            using var activeFill = new SolidBrush(Color.FromArgb(0, 70, 150));
            using var activeBorder = new Pen(Color.FromArgb(0, 170, 255), 2f);
            using var cellFont = new Font("Consolas", 17F, FontStyle.Bold);
            using var activeFont = new Font("Consolas", 21F, FontStyle.Bold);
            using var centre = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };

            for (int s = 0; s < LetterWheel.SectorCount; s++)
            {
                bool active = s == _sector;
                Point c = PetalCentre(s);
                var bounds = new Rectangle(c.X - PetalRadius, c.Y - PetalRadius, PetalRadius * 2, PetalRadius * 2);
                g.FillEllipse(active ? activeFill : petalFill, bounds);
                g.DrawEllipse(active ? activeBorder : petalBorder, bounds);

                string cells = LetterWheel.Cells(_page, s);
                for (int b = 0; b < cells.Length; b++)
                {
                    Color color = active ? ButtonColors[b] : Color.FromArgb(215, ButtonColors[b]);
                    using var brush = new SolidBrush(color);
                    g.DrawString(cells[b].ToString(), active ? activeFont : cellFont, brush,
                        c.X + CellOffsets[b].X, c.Y + CellOffsets[b].Y + 1, centre);
                }
            }

            // Centre: the editing keys the face buttons send while the stick rests.
            bool resting = _sector < 0;
            var mid = new Point(WheelSize / 2, WheelSize / 2);
            var midBounds = new Rectangle(mid.X - CentreRadius, mid.Y - CentreRadius, CentreRadius * 2, CentreRadius * 2);
            g.FillEllipse(resting ? activeFill : petalFill, midBounds);
            g.DrawEllipse(resting ? activeBorder : petalBorder, midBounds);
            using var centreFont = new Font("Segoe UI", 9F, FontStyle.Bold);
            for (int b = 0; b < CentreLabels.Length; b++)
            {
                using var brush = new SolidBrush(resting ? ButtonColors[b] : Color.FromArgb(130, ButtonColors[b]));
                g.DrawString(CentreLabels[b], centreFont, brush,
                    mid.X + CellOffsets[b].X, mid.Y + CellOffsets[b].Y, centre);
            }

            // Footer: which page is up and how to reach the others.
            using var footFont = new Font("Segoe UI", 10F);
            using var footBold = new Font("Segoe UI", 10F, FontStyle.Bold);
            using var dim = new SolidBrush(Color.FromArgb(130, 130, 160));
            using var lit = new SolidBrush(Color.FromArgb(0, 190, 255));
            var parts = new (string Text, bool On)[]
            {
                ("abc", _page == WheelPage.Letters),
                ("RT  ABC", _page == WheelPage.Shifted),
                ("RB  123 #", _page == WheelPage.Symbols),
            };
            float slot = WheelSize / (float)parts.Length;
            for (int i = 0; i < parts.Length; i++)
            {
                var area = new RectangleF(i * slot, WheelSize, slot, FooterHeight - 6);
                g.DrawString(parts[i].Text, parts[i].On ? footBold : footFont, parts[i].On ? lit : dim, area, centre);
            }

            using var border = new Pen(Color.FromArgb(65, 65, 95));
            g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        }
    }
}
