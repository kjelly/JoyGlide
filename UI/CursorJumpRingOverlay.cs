using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace JoyGlide
{
    /// <summary>
    /// A ring that shrinks onto the cursor right after a cursor jump. The
    /// window is cut to the ring's shape, never takes focus and lets clicks
    /// through.
    /// </summary>
    public class CursorJumpRingOverlay : Form
    {
        private static readonly Color RingColor = Color.FromArgb(0, 170, 255);

        private readonly System.Windows.Forms.Timer _timer = new() { Interval = 15 };
        private long _startMs;

        public CursorJumpRingOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            BackColor = RingColor;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(CursorJumpRing.WindowSize, CursorJumpRing.WindowSize);
            _timer.Tick += (_, _) => Step();
        }

        /// <summary>Start (or restart) the animation around <paramref name="cursor"/>.</summary>
        internal void Play(Point cursor)
        {
            _startMs = Environment.TickCount64;
            SetRing(CursorJumpRing.RadiusAt(0));
            Bounds = CursorJumpRing.WindowBounds(cursor);
            if (!Visible) Show();
            _timer.Start();
        }

        private void Step()
        {
            long elapsed = Environment.TickCount64 - _startMs;
            if (CursorJumpRing.IsFinished(elapsed))
            {
                _timer.Stop();
                Hide();
                return;
            }
            SetRing(CursorJumpRing.RadiusAt(elapsed));
        }

        /// <summary>Cut the window down to a ring of the given outer radius.</summary>
        internal void SetRing(int radius)
        {
            using var path = RingPath(radius);
            Region = new Region(path);
        }

        internal static GraphicsPath RingPath(int radius)
        {
            int c = CursorJumpRing.WindowSize / 2;
            int inner = Math.Max(0, radius - CursorJumpRing.Thickness);
            var path = new GraphicsPath(FillMode.Alternate);
            path.AddEllipse(c - radius, c - radius, radius * 2, radius * 2);
            path.AddEllipse(c - inner, c - inner, inner * 2, inner * 2);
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
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
