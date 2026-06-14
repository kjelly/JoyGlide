using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JoyGlide
{
    public class Layer2HintOverlay : Form
    {
        private struct HintItem
        {
            public string Button { get; set; }
            public string Label { get; set; }
        }
        private readonly List<HintItem> _leftCol = new();
        private readonly List<HintItem> _rightCol = new();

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

            // Load active Layer 2 mappings
            string activeProcess = Program.GetActiveProcessName().ToLower();
            var faceButtons = new[] { "A", "B", "X", "Y" };
            var dpadButtons = new[] { "DPadUp", "DPadDown", "DPadLeft", "DPadRight", "DPadLeftUp", "DPadRightUp", "DPadLeftDown", "DPadRightDown" };

            foreach (var btn in faceButtons)
            {
                var map = GetLayer2Mapping(btn, activeProcess);
                if (map != null && !string.IsNullOrEmpty(map.Label))
                {
                    _leftCol.Add(new HintItem { Button = btn, Label = map.Label });
                }
            }

            foreach (var btn in dpadButtons)
            {
                var map = GetLayer2Mapping(btn, activeProcess);
                if (map != null && !string.IsNullOrEmpty(map.Label))
                {
                    _rightCol.Add(new HintItem { Button = GetDPadCleanName(btn), Label = map.Label });
                }
            }

            // Layout math
            int rows = Math.Max(_leftCol.Count, _rightCol.Count);
            if (rows == 0) rows = 1; // Default min height
            
            int itemHeight = 28;
            int titleHeight = 40;
            int padding = 15;
            int colWidth = 240;
            int formWidth = colWidth * 2 + padding * 3;
            int formHeight = titleHeight + rows * itemHeight + padding * 2;

            Size = new Size(formWidth, formHeight);

            // Position at the bottom-center of the screen
            var screen = Screen.FromPoint(Cursor.Position);
            Location = new Point(
                screen.Bounds.X + (screen.Bounds.Width - formWidth) / 2,
                screen.Bounds.Y + screen.Bounds.Height - formHeight - 120
            );

            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.DoubleBuffer, true);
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

        private static string GetDPadCleanName(string name)
        {
            return name switch
            {
                "DPadUp" => "DPad ↑",
                "DPadDown" => "DPad ↓",
                "DPadLeft" => "DPad ←",
                "DPadRight" => "DPad →",
                "DPadLeftUp" => "DPad ↖",
                "DPadRightUp" => "DPad ↗",
                "DPadLeftDown" => "DPad ↙",
                "DPadRightDown" => "DPad ↘",
                _ => name
            };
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

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Color.FromArgb(20, 20, 30));
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // Draw background border
            using var borderPen = new Pen(Color.FromArgb(70, 70, 95), 1.5f);
            g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);

            // Draw Title
            using var titleFont = new Font("Segoe UI", 11F, FontStyle.Bold);
            using var titleBrush = new SolidBrush(Color.FromArgb(180, 180, 240));
            g.DrawString("🎮 Layer 2 組合鍵提示", titleFont, titleBrush, 15, 10);

            // Draw separator
            using var sepPen = new Pen(Color.FromArgb(50, 50, 75));
            g.DrawLine(sepPen, 15, 32, Width - 15, 32);

            using var btnFont = new Font("Segoe UI", 10F, FontStyle.Bold);
            using var valFont = new Font("Segoe UI", 10F);
            using var btnBrush = new SolidBrush(Color.FromArgb(0, 160, 255));
            using var valBrush = new SolidBrush(Color.FromArgb(210, 210, 230));

            int itemHeight = 28;
            int startY = 42;
            int padding = 15;
            int colWidth = 240;

            // Draw Left Column (Face buttons)
            for (int i = 0; i < _leftCol.Count; i++)
            {
                int y = startY + i * itemHeight;
                g.DrawString(_leftCol[i].Button + " :", btnFont, btnBrush, padding, y);
                g.DrawString(_leftCol[i].Label, valFont, valBrush, padding + 35, y);
            }

            // Draw Right Column (DPad buttons)
            int rightColX = padding + colWidth + padding;
            for (int i = 0; i < _rightCol.Count; i++)
            {
                int y = startY + i * itemHeight;
                g.DrawString(_rightCol[i].Button + " :", btnFont, btnBrush, rightColX, y);
                g.DrawString(_rightCol[i].Label, valFont, valBrush, rightColX + 75, y);
            }
        }
    }
}
