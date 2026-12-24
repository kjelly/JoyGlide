using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace JoyGlide
{
    /// <summary>
    /// A small pill at the top of the screen that says what the controller is
    /// doing after the state changes ("映射已暫停" …), then hides itself. It never
    /// takes focus and lets clicks through, so it cannot get in the way.
    /// </summary>
    public class StatusToastOverlay : Form
    {
        private const int ToastHeight = 58;
        private const int PadX = 18;
        private const int DotSize = 14;
        private const int DotGap = 12;
        private const int TopMargin = 36;
        private const int CornerRadius = 12;
        private const int MinTextWidth = 150;

        internal const int DefaultDurationMs = 1800;

        private static readonly Color PanelColor = Color.FromArgb(20, 20, 30);

        private readonly System.Windows.Forms.Timer _hideTimer = new();
        private readonly Font _titleFont = new("Segoe UI", 11.5F, FontStyle.Bold);
        private readonly Font _detailFont = new("Segoe UI", 9F);
        private StatusToastMessage _message;

        public StatusToastOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            BackColor = PanelColor;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Opacity = 0.93;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            _hideTimer.Tick += (_, _) => { _hideTimer.Stop(); Hide(); };
        }

        internal static Color AccentFor(ToastKind kind) => kind switch
        {
            ToastKind.Active => Color.FromArgb(60, 200, 120),
            ToastKind.PointerOnly => Color.FromArgb(255, 180, 60),
            _ => Color.FromArgb(150, 150, 160),
        };

        /// <summary>Show <paramref name="message"/> at the top centre of <paramref name="screen"/>.</summary>
        internal void ShowMessage(StatusToastMessage message, Rectangle screen, int durationMs = DefaultDurationMs)
        {
            SetMessage(message);
            Location = new Point(screen.X + (screen.Width - Width) / 2, screen.Y + TopMargin);

            _hideTimer.Stop();
            _hideTimer.Interval = Math.Max(300, durationMs);
            if (!Visible) Show();
            Invalidate();
            _hideTimer.Start();
        }

        /// <summary>Set the text and resize to fit it, without showing the window.</summary>
        internal void SetMessage(StatusToastMessage message)
        {
            _message = message;
            Size = MeasureToast(message);
            using var path = RoundedRect(new Rectangle(0, 0, Width, Height), CornerRadius);
            Region = new Region(path);
        }

        private Size MeasureToast(StatusToastMessage message)
        {
            Size title = TextRenderer.MeasureText(message.Title, _titleFont);
            Size detail = TextRenderer.MeasureText(message.Detail, _detailFont);
            int textWidth = Math.Max(MinTextWidth, Math.Max(title.Width, detail.Width));
            return new Size(PadX + DotSize + DotGap + textWidth + PadX, ToastHeight);
        }

        /// <summary>Draw the toast into <paramref name="g"/>; also used to render previews.</summary>
        internal void PaintToast(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(PanelColor);

            using (var border = new Pen(Color.FromArgb(70, 70, 95), 1.5f))
            using (var path = RoundedRect(new Rectangle(0, 0, Width - 1, Height - 1), CornerRadius))
                g.DrawPath(border, path);

            using (var dot = new SolidBrush(AccentFor(_message.Kind)))
                g.FillEllipse(dot, PadX, (Height - DotSize) / 2, DotSize, DotSize);

            int textX = PadX + DotSize + DotGap;
            const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(g, _message.Title, _titleFont, new Point(textX, 8), Color.FromArgb(235, 235, 245), Flags);
            TextRenderer.DrawText(g, _message.Detail, _detailFont, new Point(textX, 32), Color.FromArgb(170, 170, 195), Flags);
        }

        protected override void OnPaint(PaintEventArgs e) => PaintToast(e.Graphics);

        private static GraphicsPath RoundedRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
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
            if (disposing)
            {
                _hideTimer.Dispose();
                _titleFont.Dispose();
                _detailFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
