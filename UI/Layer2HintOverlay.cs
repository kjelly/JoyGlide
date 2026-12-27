using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace JoyGlide
{
    public class Layer2HintOverlay : OverlayForm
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

        public Layer2HintOverlay()
        {
            BackColor       = Color.FromArgb(20, 20, 30);

            var resolver = new MappingResolver(Program._config, Program.GetActiveProcessName());

            // Layer 2 buttons
            var faceCol = new HintColumn { Title = "按鍵", KeyColor = Color.FromArgb(0, 160, 255), KeyGap = 34 };
            foreach (var btn in MappingResolver.Layer2Face)
            {
                var map = resolver.Button(btn, layer2: true, fallback: false).action;
                if (map != null && !string.IsNullOrEmpty(map.Label))
                {
                    faceCol.Items.Add(new HintItem { Key = btn, Label = map.Label });
                    // "Start" is wider than a single letter; make room for it.
                    if (btn.Length > 1) faceCol.KeyGap = 58;
                }
            }
            if (faceCol.Items.Count > 0) _columns.Add(faceCol);

            // ── Column 2: DPad ─────────────────────────────────────────────
            var dpadCol = new HintColumn { Title = "DPad", KeyColor = Color.FromArgb(0, 160, 255), KeyGap = 74 };
            foreach (var btn in MappingResolver.DPad)
            {
                var map = resolver.Button(btn, layer2: true, fallback: false).action;
                if (map != null && !string.IsNullOrEmpty(map.Label))
                    dpadCol.Items.Add(new HintItem { Key = GetDPadCleanName(btn), Label = map.Label });
            }
            if (dpadCol.Items.Count > 0) _columns.Add(dpadCol);

            // ── Column 3: Left-stick gestures ──────────────────────────────
            var lCol = new HintColumn { Title = "左搖桿手勢", KeyColor = Color.FromArgb(0, 200, 140), KeyGap = 52 };
            if (Program._config.EnableLetterWheel)
            {
                // The letter wheel owns the left stick while LB is held.
                lCol.Title = "左搖桿字母輪";
                lCol.Items.Add(new HintItem { Key = "推動", Label = "Y/X/B/A 輸入字母" });
                lCol.Items.Add(new HintItem { Key = "RB", Label = "數字與符號" });
                lCol.Items.Add(new HintItem { Key = "RT", Label = "大寫" });
            }
            else BuildStickColumn(lCol, resolver, left: true);
            if (lCol.Items.Count > 0) _columns.Add(lCol);

            // ── Column 4: Right-stick gestures ─────────────────────────────
            var rCol = new HintColumn { Title = "右搖桿手勢", KeyColor = Color.FromArgb(255, 150, 60), KeyGap = 52 };
            if (Program._config.EnableShortcutWheel)
            {
                // The shortcut wheel owns the right stick while LB is held.
                rCol.Title = "右搖桿快捷輪";
                rCol.KeyGap = 66;
                rCol.Items.Add(new HintItem { Key = "推動", Label = "顯示該方向的 4 個快捷鍵" });
                rCol.Items.Add(new HintItem { Key = "十字鍵", Label = "執行對應位置的快捷鍵" });
                rCol.Items.Add(new HintItem { Key = "RB", Label = "第 2 頁（功能鍵）" });
            }
            else BuildStickColumn(rCol, resolver, left: false);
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

        private static void BuildStickColumn(HintColumn col, MappingResolver resolver, bool left)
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
                var map = resolver.Gesture(d, left).action;
                if (map != null && !map.Action.Equals("None", StringComparison.OrdinalIgnoreCase))
                {
                    string label = string.IsNullOrEmpty(map.Label) ? map.Action : map.Label;
                    col.Items.Add(new HintItem { Key = arrow, Label = label });
                }
            }

            // Multi-segment sequences.
            foreach (var (seq, _) in resolver.Sequences(left))
            {
                if (seq?.Action == null) continue;
                if (string.IsNullOrEmpty(seq.Action.Action) ||
                    seq.Action.Action.Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
                string label = string.IsNullOrEmpty(seq.Action.Label) ? seq.Action.Action : seq.Action.Label;
                col.Items.Add(new HintItem { Key = SequenceArrows(seq.Sequence), Label = label });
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

        protected override bool RaiseToTopOnShown => true;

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
