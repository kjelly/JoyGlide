using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace JoyGlide
{
    public class Layer2HintOverlay : Form
    {
        private struct HintItem
        {
            public string Key;
            public string Label;
        }

        private class HintColumn
        {
            public string Title = "";
            public Color KeyColor = Color.FromArgb(0, 160, 255);
            public int KeyGap = 40;   // px offset of the label from the key text
            public readonly List<HintItem> Items = new();
        }

        private readonly List<HintColumn> _columns = new();

        // ── layout constants ────────────────────────────────────────────────
        private const int TitleH  = 34;
        private const int ColHeadH = 22;
        private const int ItemH   = 26;
        private const int Pad     = 15;
        private const int ColW    = 230;
        private const int GapAboveGesturePanel = 16;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOMOVE = 0x0002, SWP_NOSIZE = 0x0001;

        public Layer2HintOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            BackColor       = Color.FromArgb(20, 20, 30);
            TopMost         = true;
            ShowInTaskbar   = false;
            StartPosition   = FormStartPosition.Manual;

            string activeProcess = Program.GetActiveProcessName().ToLower();

            // ── Column 1: face buttons (A/B/X/Y) ───────────────────────────
            var faceCol = new HintColumn { Title = "按鍵", KeyColor = Color.FromArgb(0, 160, 255), KeyGap = 34 };
            foreach (var btn in new[] { "A", "B", "X", "Y" })
            {
                var map = GetLayer2Mapping(btn, activeProcess);
                if (map != null && !string.IsNullOrEmpty(map.Label))
                    faceCol.Items.Add(new HintItem { Key = btn, Label = map.Label });
            }
            if (faceCol.Items.Count > 0) _columns.Add(faceCol);

            // ── Column 2: DPad ─────────────────────────────────────────────
            var dpadCol = new HintColumn { Title = "DPad", KeyColor = Color.FromArgb(0, 160, 255), KeyGap = 74 };
            foreach (var btn in new[] { "DPadUp", "DPadDown", "DPadLeft", "DPadRight",
                                        "DPadLeftUp", "DPadRightUp", "DPadLeftDown", "DPadRightDown" })
            {
                var map = GetLayer2Mapping(btn, activeProcess);
                if (map != null && !string.IsNullOrEmpty(map.Label))
                    dpadCol.Items.Add(new HintItem { Key = GetDPadCleanName(btn), Label = map.Label });
            }
            if (dpadCol.Items.Count > 0) _columns.Add(dpadCol);

            // ── Column 3: Left-stick gestures ──────────────────────────────
            var lCol = new HintColumn { Title = "左搖桿手勢", KeyColor = Color.FromArgb(0, 200, 140), KeyGap = 52 };
            BuildStickColumn(lCol, StickGestureOverlay.Stick.Left, activeProcess);
            if (lCol.Items.Count > 0) _columns.Add(lCol);

            // ── Column 4: Right-stick gestures ─────────────────────────────
            var rCol = new HintColumn { Title = "右搖桿手勢", KeyColor = Color.FromArgb(255, 150, 60), KeyGap = 52 };
            BuildStickColumn(rCol, StickGestureOverlay.Stick.Right, activeProcess);
            if (rCol.Items.Count > 0) _columns.Add(rCol);

            // ── Layout math ────────────────────────────────────────────────
            int numCols = Math.Max(1, _columns.Count);
            int maxItems = 1;
            foreach (var c in _columns) maxItems = Math.Max(maxItems, c.Items.Count);

            int formWidth  = numCols * ColW + (numCols + 1) * Pad;
            int formHeight = TitleH + ColHeadH + maxItems * ItemH + Pad * 2;
            Size = new Size(formWidth, formHeight);

            // Position bottom-centre, stacked ABOVE the gesture panel so the two
            // overlays never overlap.  Use the same screen the gesture panel uses.
            var screen = Screen.PrimaryScreen ?? Screen.FromPoint(Cursor.Position);
            bool gesturePanelVisible = Program._config.EnableStickGestures &&
                                       Program._config.ShowStickGestureOverlay;
            int bottomReserve = gesturePanelVisible
                ? StickGestureOverlay.ReservedBottomHeight + GapAboveGesturePanel
                : 80; // plain bottom margin when there is no gesture panel below

            int x = screen.Bounds.X + (screen.Bounds.Width - formWidth) / 2;
            int y = screen.Bounds.Y + screen.Bounds.Height - bottomReserve - formHeight;
            if (y < screen.Bounds.Y + 10) y = screen.Bounds.Y + 10; // clamp to screen top
            Location = new Point(x, y);

            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.DoubleBuffer, true);
        }

        // ── content builders ────────────────────────────────────────────────

        private static void BuildStickColumn(HintColumn col, StickGestureOverlay.Stick stick, string activeProcess)
        {
            // Single-direction gestures, in a fixed up/down/left/right order.
            var dirs = new (Direction d, string arrow)[]
            {
                (Direction.Up,    "↑"),
                (Direction.Down,  "↓"),
                (Direction.Left,  "←"),
                (Direction.Right, "→"),
            };
            foreach (var (d, arrow) in dirs)
            {
                var map = GetStickGesture(stick, d, activeProcess);
                if (map != null && !map.Action.Equals("None", StringComparison.OrdinalIgnoreCase))
                {
                    string label = string.IsNullOrEmpty(map.Label) ? map.Action : map.Label;
                    col.Items.Add(new HintItem { Key = arrow, Label = label });
                }
            }

            // Multi-segment sequences.
            foreach (var seq in GetStickSequences(stick, activeProcess))
            {
                if (seq?.Action == null) continue;
                if (string.IsNullOrEmpty(seq.Action.Action) ||
                    seq.Action.Action.Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
                string label = string.IsNullOrEmpty(seq.Action.Label) ? seq.Action.Action : seq.Action.Label;
                col.Items.Add(new HintItem { Key = SequenceArrows(seq.Sequence), Label = label });
            }
        }

        private static ButtonAction? GetLayer2Mapping(string btnName, string activeProcess)
        {
            // 1. App-specific Layer 2
            if (!string.IsNullOrEmpty(activeProcess) &&
                Program._config.AppSpecificLayer2Mappings.TryGetValue(activeProcess, out var appL2) &&
                appL2.TryGetValue(btnName, out var appL2Mapping))
                return appL2Mapping;

            // 2. Global Layer 2
            if (Program._config.Layer2Mappings.TryGetValue(btnName, out var l2Mapping))
                return l2Mapping;

            return null;
        }

        // Mirror Program.LookupGestureAction: app-specific overrides win over global.
        private static ButtonAction? GetStickGesture(StickGestureOverlay.Stick stick, Direction dir, string activeProcess)
        {
            if (stick == StickGestureOverlay.Stick.Left)
            {
                if (!string.IsNullOrEmpty(activeProcess) &&
                    Program._config.AppSpecificLeftStickGestures.TryGetValue(activeProcess, out var app) &&
                    app.TryGetValue(dir, out var a)) return a;
                if (Program._config.LeftStickGestures.TryGetValue(dir, out var g)) return g;
            }
            else
            {
                if (!string.IsNullOrEmpty(activeProcess) &&
                    Program._config.AppSpecificRightStickGestures.TryGetValue(activeProcess, out var app) &&
                    app.TryGetValue(dir, out var a)) return a;
                if (Program._config.RightStickGestures.TryGetValue(dir, out var g)) return g;
            }
            return null;
        }

        private static List<StickGestureSequence> GetStickSequences(StickGestureOverlay.Stick stick, string activeProcess)
        {
            if (stick == StickGestureOverlay.Stick.Left)
            {
                if (!string.IsNullOrEmpty(activeProcess) &&
                    Program._config.AppSpecificLeftStickGestureSequences.TryGetValue(activeProcess, out var app) &&
                    app.Count > 0) return app;
                return Program._config.LeftStickGestureSequences ?? new List<StickGestureSequence>();
            }
            else
            {
                if (!string.IsNullOrEmpty(activeProcess) &&
                    Program._config.AppSpecificRightStickGestureSequences.TryGetValue(activeProcess, out var app) &&
                    app.Count > 0) return app;
                return Program._config.RightStickGestureSequences ?? new List<StickGestureSequence>();
            }
        }

        private static string SequenceArrows(List<Direction> seq)
        {
            if (seq == null || seq.Count == 0) return "·";
            var sb = new StringBuilder();
            foreach (var d in seq) sb.Append(DirArrow(d));
            return sb.ToString();
        }

        private static string DirArrow(Direction d) => d switch
        {
            Direction.Up    => "↑",
            Direction.Down  => "↓",
            Direction.Left  => "←",
            Direction.Right => "→",
            _               => "·",
        };

        private static string GetDPadCleanName(string name) => name switch
        {
            "DPadUp"        => "DPad ↑",
            "DPadDown"      => "DPad ↓",
            "DPadLeft"      => "DPad ←",
            "DPadRight"     => "DPad →",
            "DPadLeftUp"    => "DPad ↖",
            "DPadRightUp"   => "DPad ↗",
            "DPadLeftDown"  => "DPad ↙",
            "DPadRightDown" => "DPad ↘",
            _               => name
        };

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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.FromArgb(20, 20, 30));
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            using var borderPen = new Pen(Color.FromArgb(70, 70, 95), 1.5f);
            g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);

            using var titleFont = new Font("Segoe UI", 11F, FontStyle.Bold);
            using var titleBrush = new SolidBrush(Color.FromArgb(180, 180, 240));
            g.DrawString("🎮 Layer 2 提示", titleFont, titleBrush, Pad, 8);

            using var sepPen = new Pen(Color.FromArgb(50, 50, 75));
            g.DrawLine(sepPen, Pad, TitleH - 2, Width - Pad, TitleH - 2);

            using var colHeadFont = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            using var colHeadBrush = new SolidBrush(Color.FromArgb(150, 150, 185));
            using var keyFont = new Font("Segoe UI", 10F, FontStyle.Bold);
            using var valFont = new Font("Segoe UI", 9.5F);
            using var valBrush = new SolidBrush(Color.FromArgb(210, 210, 230));

            int headerY = TitleH + 2;
            int itemStartY = headerY + ColHeadH;

            for (int c = 0; c < _columns.Count; c++)
            {
                var col = _columns[c];
                int x = Pad + c * (ColW + Pad);

                g.DrawString(col.Title, colHeadFont, colHeadBrush, x, headerY);

                using var keyBrush = new SolidBrush(col.KeyColor);
                for (int i = 0; i < col.Items.Count; i++)
                {
                    int y = itemStartY + i * ItemH;
                    g.DrawString(col.Items[i].Key, keyFont, keyBrush, x, y);
                    g.DrawString(col.Items[i].Label, valFont, valBrush, x + col.KeyGap, y);
                }
            }
        }
    }
}
