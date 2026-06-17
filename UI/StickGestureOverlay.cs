using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JoyGlide
{
    /// <summary>
    /// On-screen visualisation for the Layer-2 "stick gesture" mode.
    /// Two pads (Left stick on the left, Right stick on the right) are shown
    /// whenever the Layer 2 modifier (LB) is held.  Each pad draws the
    /// current stroke path, the matched commit label, and a short
    /// "commit flash" when a gesture fires.
    ///
    /// All state is pushed in from the main thread via the
    /// <see cref="UpdateLeft"/> / <see cref="UpdateRight"/> / <see cref="Commit"/>
    /// methods, which marshal onto the UI thread internally.
    /// </summary>
    public class StickGestureOverlay : Form
    {
        // ── layout ──────────────────────────────────────────────────────────
        private const int PAD_SIZE     = 150;
        private const int LABEL_BAR_H  = 26;
        private const int MARGIN       = 30;
        private const int SCREEN_GUTTER = 60;

        /// <summary>
        /// Total vertical space (panel height + bottom gutter) this overlay
        /// reserves at the bottom of the screen.  Other overlays (e.g. the
        /// Layer 2 hint) use this to stack themselves ABOVE the gesture panel
        /// instead of overlapping it.
        /// </summary>
        public static int ReservedBottomHeight => PAD_SIZE + LABEL_BAR_H + 20 + SCREEN_GUTTER;

        // ── stick ids (for storage in dicts) ────────────────────────────────
        public enum Stick { Left, Right }

        // ── per-stick render model ──────────────────────────────────────────
        private class StickState
        {
            public string Title = "L Stick";
            // Current stroke: list of vertices in pad-local coordinates (origin = pad center).
            public List<PointF> Stroke = new();
            // Direction history (committed segments) for the current stroke.
            public List<Direction> History = new();
            // Current dominant direction while the stick is pushed.
            public Direction CurrentDir = Direction.None;
            // True if a commit just happened — overlay draws a flash and a label.
            public bool CommitFlash = false;
            public string CommitLabel = "";
            public DateTime CommitFlashUntil = DateTime.MinValue;
            // Status text (e.g. "L → D") for the live label bar.
            public string LiveLabel = "";
            public string PreviewLabel = "";
        }

        private readonly Dictionary<Stick, StickState> _sticks;

        // Win32 helpers (mirrors Layer2HintOverlay / QuickActionOverlay).
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOMOVE = 0x0001;
        private const uint SWP_NOSIZE = 0x0002;

        public StickGestureOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            BackColor       = Color.FromArgb(15, 15, 22);
            TopMost         = true;
            ShowInTaskbar   = false;
            StartPosition   = FormStartPosition.Manual;
            Opacity         = 0.92;

            _sticks = new Dictionary<Stick, StickState>
            {
                { Stick.Left,  new StickState { Title = "L Stick  手勢" } },
                { Stick.Right, new StickState { Title = "R Stick  手勢" } },
            };

            // Two pads side-by-side with a gap in the middle.
            int gap = 30;
            int totalW = PAD_SIZE * 2 + gap;
            int totalH = PAD_SIZE + LABEL_BAR_H + 20;
            Size = new Size(totalW, totalH);

            // Bottom-center of primary screen.
            var screen = Screen.PrimaryScreen ?? Screen.FromPoint(Cursor.Position);
            Location = new Point(
                screen.Bounds.X + (screen.Bounds.Width  - totalW) / 2,
                screen.Bounds.Y + screen.Bounds.Height - totalH - SCREEN_GUTTER);

            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.DoubleBuffer |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw, true);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000008; // WS_EX_NOACTIVATE | WS_EX_TOPMOST
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
        }

        // ── public API (must be called on UI thread) ────────────────────────

        /// <summary>Reset a single stick's stroke (used when the user releases LB mid-stroke).</summary>
        public void ResetStick(Stick stick)
        {
            if (!IsHandleCreated) return;
            if (_sticks.TryGetValue(stick, out var s))
            {
                s.Stroke.Clear();
                s.History.Clear();
                s.CurrentDir = Direction.None;
                s.LiveLabel = "";
                s.PreviewLabel = "";
            }
            Invalidate();
        }

        /// <summary>Reset both sticks (e.g. on mode change).</summary>
        public void ResetAll()
        {
            ResetStick(Stick.Left);
            ResetStick(Stick.Right);
        }

        /// <summary>
        /// Update the live stroke for a stick.  <paramref name="normalisedX"/> and
        /// <paramref name="normalisedY"/> are in [-1, 1] and represent the stick's
        /// current deflection; pass (0, 0) when the stick is at rest.
        /// </summary>
        public void UpdateStroke(Stick stick, float normalisedX, float normalisedY, Direction dir, string previewLabel = "")
        {
            if (!IsHandleCreated) return;
            if (!_sticks.TryGetValue(stick, out var s)) return;

            s.CurrentDir = dir;
            s.PreviewLabel = previewLabel;

            // Decide whether to extend the stroke with a new vertex, or just
            // move the last one (rubber-band effect).
            // Stick Y is positive-up (XInput convention), but screen Y is
            // positive-down — negate so an upward push draws upward on the pad.
            float vx =  normalisedX * (PAD_SIZE / 2f - 8f);
            float vy = -normalisedY * (PAD_SIZE / 2f - 8f);

            if (s.Stroke.Count == 0)
            {
                s.Stroke.Add(new PointF(vx, vy));
            }
            else
            {
                var last = s.Stroke[s.Stroke.Count - 1];
                var candidate = new PointF(vx, vy);
                if (Distance(last, candidate) < 6f)
                {
                    s.Stroke[s.Stroke.Count - 1] = candidate;
                }
                else
                {
                    s.Stroke.Add(candidate);
                }
            }

            // Build a human-readable live label, e.g. "↑ → ↓"
            s.LiveLabel = BuildArrowLabel(s.History, s.CurrentDir);

            Invalidate();
        }

        /// <summary>Push a new committed segment onto a stick's history.</summary>
        public void AppendSegment(Stick stick, Direction dir)
        {
            if (!IsHandleCreated) return;
            if (!_sticks.TryGetValue(stick, out var s)) return;
            if (dir == Direction.None) return;

            // Avoid pushing the same direction twice in a row when the user
            // wiggles within a single direction sector.
            if (s.History.Count > 0 && s.History[s.History.Count - 1] == dir) return;
            s.History.Add(dir);
            s.LiveLabel = BuildArrowLabel(s.History, s.CurrentDir);
            Invalidate();
        }

        /// <summary>Trigger a "commit flash" + show the action label for ~700 ms.</summary>
        public void ShowCommit(Stick stick, string label)
        {
            if (!IsHandleCreated) return;
            if (!_sticks.TryGetValue(stick, out var s)) return;
            s.CommitFlash = true;
            s.CommitLabel = string.IsNullOrEmpty(label) ? "(未綁定)" : label;
            s.CommitFlashUntil = DateTime.UtcNow.AddMilliseconds(700);
            // Clear stroke so the next gesture starts fresh.
            s.Stroke.Clear();
            s.History.Clear();
            s.LiveLabel = "";
            Invalidate();
        }

        // ── drawing ────────────────────────────────────────────────────────
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.FromArgb(15, 15, 22));

            int gap = 30;
            int padY = 10 + LABEL_BAR_H;

            Rectangle leftPad  = new Rectangle(0, padY, PAD_SIZE, PAD_SIZE);
            Rectangle rightPad = new Rectangle(PAD_SIZE + gap, padY, PAD_SIZE, PAD_SIZE);

            DrawPad(g, leftPad,  _sticks[Stick.Left]);
            DrawPad(g, rightPad, _sticks[Stick.Right]);

            // Title bars above each pad.
            using (var titleFont = new Font("Segoe UI", 9.5F, FontStyle.Bold))
            using (var titleBrush = new SolidBrush(Color.FromArgb(180, 180, 220)))
            {
                var leftTitle  = new RectangleF(leftPad.X + 6, 6,  leftPad.Width  - 12, LABEL_BAR_H - 6);
                var rightTitle = new RectangleF(rightPad.X + 6, 6, rightPad.Width - 12, LABEL_BAR_H - 6);
                g.DrawString(_sticks[Stick.Left].Title,  titleFont, titleBrush, leftTitle);
                g.DrawString(_sticks[Stick.Right].Title, titleFont, titleBrush, rightTitle);
            }

            // Outer border.
            using (var borderPen = new Pen(Color.FromArgb(55, 55, 80), 1.5f))
            {
                g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
            }
        }

        private void DrawPad(Graphics g, Rectangle padRect, StickState s)
        {
            // Pad background.
            using (var padBrush = new SolidBrush(Color.FromArgb(28, 28, 42)))
            using (var padPen = new Pen(Color.FromArgb(70, 70, 100), 1.5f))
            {
                g.FillRectangle(padBrush, padRect);
                g.DrawRectangle(padPen, padRect);
            }

            // Cross-hair guides.
            using (var guidePen = new Pen(Color.FromArgb(45, 45, 65), 1f))
            {
                int cx = padRect.X + padRect.Width  / 2;
                int cy = padRect.Y + padRect.Height / 2;
                g.DrawLine(guidePen, cx, padRect.Y + 6, cx, padRect.Bottom - 6);
                g.DrawLine(guidePen, padRect.X + 6, cy, padRect.Right - 6, cy);
            }

            // Stroke.
            if (s.Stroke.Count > 1)
            {
                using (var strokePen = new Pen(Color.FromArgb(255, 110, 60), 3.5f))
                {
                    strokePen.LineJoin = LineJoin.Round;
                    strokePen.StartCap = LineCap.Round;
                    strokePen.EndCap   = LineCap.Round;
                    var pts = s.Stroke.ToArray();
                    for (int i = 0; i < pts.Length - 1; i++)
                    {
                        var a = new PointF(pts[i].X   + padRect.X + padRect.Width  / 2f,
                                           pts[i].Y   + padRect.Y + padRect.Height / 2f);
                        var b = new PointF(pts[i+1].X + padRect.X + padRect.Width  / 2f,
                                           pts[i+1].Y + padRect.Y + padRect.Height / 2f);
                        g.DrawLine(strokePen, a, b);
                    }
                }
            }

            // Stroke vertex dots.
            using (var dotBrush = new SolidBrush(Color.FromArgb(255, 170, 90)))
            {
                foreach (var v in s.Stroke)
                {
                    float dx = v.X + padRect.X + padRect.Width  / 2f;
                    float dy = v.Y + padRect.Y + padRect.Height / 2f;
                    g.FillEllipse(dotBrush, dx - 2.5f, dy - 2.5f, 5, 5);
                }
            }

            bool flashActive = s.CommitFlash && DateTime.UtcNow < s.CommitFlashUntil;
            if (flashActive)
            {
                using (var flashBrush = new SolidBrush(Color.FromArgb(110, 0, 170, 255)))
                {
                    g.FillRectangle(flashBrush, padRect);
                }
                using (var labelFont = new Font("Segoe UI", 11F, FontStyle.Bold))
                using (var labelBrush = new SolidBrush(Color.White))
                {
                    var text = s.CommitLabel;
                    var size = g.MeasureString(text, labelFont);
                    g.DrawString(text, labelFont, labelBrush,
                        padRect.X + (padRect.Width  - size.Width)  / 2f,
                        padRect.Y + (padRect.Height - size.Height) / 2f);
                }
            }
            else
            {
                if (s.CommitFlash)
                {
                    // Auto-clear expired flash.
                    s.CommitFlash = false;
                }

                if (!string.IsNullOrEmpty(s.LiveLabel))
                {
                    // Show the live arrow sequence at the top of the pad.
                    using (var liveFont = new Font("Segoe UI Symbol", 12F, FontStyle.Bold))
                    using (var liveBrush = new SolidBrush(Color.FromArgb(220, 220, 245)))
                    {
                        var size = g.MeasureString(s.LiveLabel, liveFont);
                        g.DrawString(s.LiveLabel, liveFont, liveBrush,
                            padRect.X + (padRect.Width  - size.Width)  / 2f,
                            padRect.Y + 6);
                    }
                }

                if (!string.IsNullOrEmpty(s.PreviewLabel))
                {
                    // Show the live action preview in the center of the pad.
                    using (var previewFont = new Font("Segoe UI", 9.5F, FontStyle.Bold))
                    using (var previewBrush = new SolidBrush(Color.FromArgb(160, 150, 180, 220)))
                    {
                        var size = g.MeasureString(s.PreviewLabel, previewFont);
                        g.DrawString(s.PreviewLabel, previewFont, previewBrush,
                            padRect.X + (padRect.Width  - size.Width)  / 2f,
                            padRect.Y + (padRect.Height - size.Height) / 2f);
                    }
                }
            }
        }

        // ── helpers ────────────────────────────────────────────────────────
        private static float Distance(PointF a, PointF b)
        {
            float dx = a.X - b.X;
            float dy = a.Y - b.Y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }

        private static string BuildArrowLabel(IList<Direction> history, Direction current)
        {
            if (history == null || history.Count == 0) return "";
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < history.Count; i++)
                sb.Append(DirectionArrow(history[i])).Append(' ');
            if (current != Direction.None &&
                (history.Count == 0 || history[history.Count - 1] != current))
            {
                sb.Append(DirectionArrow(current));
            }
            return sb.ToString().Trim();
        }

        private static string DirectionArrow(Direction d) => d switch
        {
            Direction.Up    => "↑",
            Direction.Down  => "↓",
            Direction.Left  => "←",
            Direction.Right => "→",
            _               => "·",
        };
    }
}
