using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace JoyGlide
{
    /// <summary>
    /// The shortcut wheel shown while LB is held and the right stick is in
    /// use: a 3×3 grid whose outer eight blocks are the stick directions. Each
    /// block lists its shortcuts where the D-pad direction that runs them
    /// sits: four in a cross, or eight around the title when the block uses
    /// the diagonals. Clicks pass through it and it never takes focus.
    /// </summary>
    public class ShortcutWheelOverlay : OverlayForm
    {
        private const int BlockWidth = 268;
        private const int BlockHeight = 116;
        private const int TitleHeight = 20;
        private const int Gap = 8;
        private const int RowHeight = 30;
        private const int FooterHeight = 34;
        private const int ScreenGutter = 60;
        private const int FlashMs = 350;

        // Grid position (column, row) of each sector, 0 = up then clockwise.
        private static readonly Point[] SectorCells =
        {
            new(1, 0), new(2, 0), new(2, 1), new(2, 2), new(1, 2), new(0, 2), new(0, 1), new(0, 0),
        };
        private static readonly string[] PadArrows = { "▲", "◀", "▶", "▼", "↖", "↗", "↙", "↘" };
        // Where each pad sits in a block: column and row, 0 to 2.
        private static readonly int[] PadColumns = { 1, 0, 2, 1, 0, 2, 0, 2 };
        private static readonly int[] PadRows = { 0, 1, 1, 2, 0, 0, 2, 2 };

        private readonly string[] _labels;
        private readonly System.Windows.Forms.Timer _flashTimer = new() { Interval = FlashMs };
        private int _sector = -1;
        private int _firedSector = -2;
        private int _firedPad = -1;
        private bool _rbPage;

        /// <param name="labels">Per page, per sector then the centre: one label per pad in
        /// <see cref="ShortcutWheel.Pads"/> order and the block's title.</param>
        public ShortcutWheelOverlay(string[] labels)
        {
            _labels = labels;
            BackColor = Color.FromArgb(15, 15, 23);
            Opacity = 0.93;
            Size = new Size(BlockWidth * 3 + Gap * 4, BlockHeight * 3 + Gap * 4 + FooterHeight);

            // Bottom centre, above the gesture pads when they are shown.
            var screen = Screen.PrimaryScreen ?? Screen.FromPoint(Cursor.Position);
            bool gesturePads = Program._config.EnableStickGestures && Program._config.ShowStickGestureOverlay &&
                               !Program._config.EnableLetterWheel;
            int reserve = gesturePads ? StickGestureOverlay.ReservedBottomHeight + 16 : ScreenGutter;
            int y = screen.Bounds.Bottom - reserve - Height;
            Location = new Point(screen.Bounds.X + (screen.Bounds.Width - Width) / 2,
                Math.Max(screen.Bounds.Y + 10, y));

            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            _flashTimer.Tick += (_, _) =>
            {
                _flashTimer.Stop();
                _firedPad = -1;
                Invalidate();
            };
        }

        protected override bool ClickThrough => true;
        protected override bool RaiseToTopOnShown => true;

        /// <summary>Show which sector the stick points at (-1 = centre); flash a cell that just ran.</summary>
        internal void SetState(int sector, int firedPad, bool rbPage = false)
        {
            if (_sector == sector && _rbPage == rbPage && firedPad < 0) return;
            if (_rbPage != rbPage) _firedPad = -1;
            _sector = sector;
            _rbPage = rbPage;
            if (firedPad >= 0)
            {
                _firedSector = sector;
                _firedPad = firedPad;
                _flashTimer.Stop();
                if (IsHandleCreated) _flashTimer.Start();
            }
            if (IsHandleCreated) Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _flashTimer.Dispose();
            base.Dispose(disposing);
        }

        private static Rectangle BlockBounds(Point cell) =>
            new(Gap + cell.X * (BlockWidth + Gap), Gap + cell.Y * (BlockHeight + Gap), BlockWidth, BlockHeight);

        /// <param name="slot">A pad index, or <see cref="ShortcutWheel.PadCount"/> for the title.</param>
        private string Label(int sector, int slot)
        {
            int perPage = (ShortcutWheel.Sectors.Length + 1) * ShortcutWheel.Slots;
            int index = (_rbPage ? perPage : 0) +
                        (sector < 0 ? ShortcutWheel.Sectors.Length : sector) * ShortcutWheel.Slots + slot;
            return index < _labels.Length ? _labels[index] ?? "" : "";
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using var font = new Font("Microsoft JhengHei UI", 10.5F);
            using var bold = new Font("Microsoft JhengHei UI", 10.5F, FontStyle.Bold);
            for (int s = 0; s < ShortcutWheel.Sectors.Length; s++)
                DrawBlock(g, BlockBounds(SectorCells[s]), s, font, bold);

            var middle = BlockBounds(new Point(1, 1));
            bool centreCells = false;
            for (int p = 0; p < ShortcutWheel.PadCount; p++) centreCells |= Label(-1, p).Length > 0;
            if (centreCells) DrawBlock(g, middle, -1, font, bold);
            else
            {
                using var dim = new SolidBrush(Color.FromArgb(120, 120, 150));
                using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(_rbPage ? "第 2 頁\n放開 RB 回第 1 頁" : "右搖桿選方向\n十字鍵執行", font, dim, middle, fmt);
            }

            using var foot = new SolidBrush(Color.FromArgb(130, 130, 160));
            using var lit = new SolidBrush(Color.FromArgb(0, 190, 255));
            using var footFmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            float footTop = Height - FooterHeight - 2;
            g.DrawString("右搖桿選一格　十字鍵執行（可斜按）", font, foot,
                new RectangleF(0, footTop, Width * 0.5f, FooterHeight), footFmt);
            g.DrawString("第 1 頁", _rbPage ? font : bold, _rbPage ? foot : lit,
                new RectangleF(Width * 0.5f, footTop, Width * 0.2f, FooterHeight), footFmt);
            g.DrawString("按住 RB：第 2 頁", _rbPage ? bold : font, _rbPage ? lit : foot,
                new RectangleF(Width * 0.7f, footTop, Width * 0.3f, FooterHeight), footFmt);

            using var border = new Pen(Color.FromArgb(65, 65, 95));
            g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);
        }

        private void DrawBlock(Graphics g, Rectangle bounds, int sector, Font font, Font bold)
        {
            bool active = sector == _sector;
            using var fill = new SolidBrush(active ? Color.FromArgb(0, 62, 135) : Color.FromArgb(30, 30, 44));
            using var edge = new Pen(active ? Color.FromArgb(0, 170, 255) : Color.FromArgb(58, 58, 82), active ? 2f : 1f);
            g.FillRectangle(fill, bounds);
            g.DrawRectangle(edge, bounds);

            bool grid = false;
            for (int p = ShortcutWheel.StraightPadCount; p < ShortcutWheel.PadCount; p++)
                grid |= Label(sector, p).Length > 0;

            // The block's name: top left, or in the middle of a block that
            // uses the diagonals, where no D-pad direction points.
            string title = Label(sector, ShortcutWheel.PadCount);
            if (title.Length > 0)
            {
                using var titleFont = new Font("Microsoft JhengHei UI", 9F, FontStyle.Bold);
                using var titleBrush = new SolidBrush(active ? Color.FromArgb(120, 210, 255) : Color.FromArgb(0, 150, 215));
                if (grid)
                {
                    using var centred = new StringFormat(StringFormatFlags.NoWrap)
                    {
                        Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
                        Trimming = StringTrimming.EllipsisCharacter,
                    };
                    g.DrawString(title, titleFont, titleBrush, GridCell(bounds, 1, 1), centred);
                }
                else g.DrawString(title, titleFont, titleBrush, bounds.Left + 7, bounds.Top + 3);
            }

            Rectangle[] cells;
            if (grid)
            {
                cells = new Rectangle[ShortcutWheel.PadCount];
                for (int p = 0; p < cells.Length; p++) cells[p] = GridCell(bounds, PadColumns[p], PadRows[p]);
            }
            else
            {
                int top = bounds.Top + TitleHeight - 6;
                int mid = top + (bounds.Bottom - 2 - top - RowHeight) / 2;
                int half = bounds.Width / 2;
                cells = new[]
                {
                    new Rectangle(bounds.Left + 6, top, bounds.Width - 12, RowHeight),                   // up
                    new Rectangle(bounds.Left + 6, mid, half - 9, RowHeight),                            // left
                    new Rectangle(bounds.Left + half + 3, mid, half - 9, RowHeight),                     // right
                    new Rectangle(bounds.Left + 6, bounds.Bottom - RowHeight - 2, bounds.Width - 12, RowHeight), // down
                };
            }

            using var small = new Font("Microsoft JhengHei UI", 9F, active ? FontStyle.Bold : FontStyle.Regular);
            for (int p = 0; p < cells.Length; p++)
            {
                string label = Label(sector, p);
                if (label.Length == 0) continue;
                bool fired = _firedPad == p && _firedSector == sector;
                if (fired)
                {
                    using var flash = new SolidBrush(Color.FromArgb(0, 150, 90));
                    g.FillRectangle(flash, cells[p]);
                }

                // The arrow sits on the outer side, where the D-pad direction points.
                bool rightSide = PadColumns[p] == 2;
                string text = rightSide ? $"{label} {PadArrows[p]}" : $"{PadArrows[p]} {label}";
                using var brush = new SolidBrush(fired ? Color.White
                    : active ? Color.White : Color.FromArgb(190, 195, 215));
                using var fmt = new StringFormat(StringFormatFlags.NoWrap)
                {
                    Alignment = PadColumns[p] == 0 ? StringAlignment.Near
                        : rightSide ? StringAlignment.Far : StringAlignment.Center,
                    LineAlignment = StringAlignment.Center,
                    Trimming = StringTrimming.EllipsisCharacter,
                };
                g.DrawString(text, grid ? small : active ? bold : font, brush, cells[p], fmt);
            }
        }

        /// <summary>One of the nine cells of a block that uses the diagonals.</summary>
        private static Rectangle GridCell(Rectangle bounds, int column, int row)
        {
            int width = (bounds.Width - 8) / 3, height = (bounds.Height - 6) / 3;
            return new Rectangle(bounds.Left + 4 + column * width, bounds.Top + 3 + row * height, width, height);
        }
    }
}
