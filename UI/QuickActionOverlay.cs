using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JoyGlide
{
    public class QuickActionOverlay : Form
    {
        private readonly List<ButtonAction> _actions;
        private readonly Action<ButtonAction> _onConfirm;
        private int _selectedIndex = 0;

        // Grid layout
        private readonly int _columns;
        private readonly int _rows;

        private const int ITEM_W = 110;
        private const int ITEM_H = 44;
        private const int GAP = 6;
        private const int TITLE_H = 40;
        private const int FOOTER_H = 34;
        private const int PAD = 14;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOMOVE = 0x0002, SWP_NOSIZE = 0x0001;

        public QuickActionOverlay(List<ButtonAction> actions, Action<ButtonAction> onConfirm)
        {
            _actions = actions;
            _onConfirm = onConfirm;

            // Compute optimal grid: roughly square, between 2 and 5 columns
            _columns = Math.Max(2, Math.Min(5, (int)Math.Ceiling(Math.Sqrt(actions.Count))));
            _rows = (int)Math.Ceiling((double)actions.Count / _columns);

            FormBorderStyle = FormBorderStyle.None;
            BackColor = Color.FromArgb(20, 20, 28);
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;

            int formW = PAD * 2 + _columns * ITEM_W + (_columns - 1) * GAP;
            int formH = TITLE_H + _rows * ITEM_H + (_rows - 1) * GAP + FOOTER_H + 10;
            Size = new Size(formW, formH);

            var screen = Screen.FromPoint(Cursor.Position);
            Location = new Point(
                screen.Bounds.X + (screen.Bounds.Width - formW) / 2,
                screen.Bounds.Y + (screen.Bounds.Height - formH) / 2);

            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.DoubleBuffer, true);

            KeyPreview = true;
            KeyDown += OnKeyDown;
        }

        protected override bool ShowWithoutActivation => true;

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
        }

        private void OnKeyDown(object? sender, KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Up: MoveUp(); e.Handled = true; break;
                case Keys.Down: MoveDown(); e.Handled = true; break;
                case Keys.Left: MoveLeft(); e.Handled = true; break;
                case Keys.Right: MoveRight(); e.Handled = true; break;
                case Keys.Enter: Confirm(); e.Handled = true; break;
                case Keys.Escape: Close(); e.Handled = true; break;
            }
        }

        public void MoveSelection(int delta)
        {
            if (_actions.Count == 0) return;
            _selectedIndex = (_selectedIndex + delta + _actions.Count) % _actions.Count;
            Invalidate();
        }

        public void MoveUp() => MoveSelection(-_columns);
        public void MoveDown() => MoveSelection(_columns);
        public void MoveLeft() => MoveSelection(-1);
        public void MoveRight() => MoveSelection(1);

        public void Confirm()
        {
            if (_selectedIndex >= 0 && _selectedIndex < _actions.Count)
                _onConfirm(_actions[_selectedIndex]);
            Close();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            // Title
            using var titleFont = new Font("Segoe UI", 11F, FontStyle.Bold);
            using var titleBrush = new SolidBrush(Color.FromArgb(210, 210, 240));
            g.DrawString("⚡ 快速鍵", titleFont, titleBrush, PAD, 10);

            // Draw battery status on the top right
            var battery = Program.GetCurrentBatteryStatus();
            if (battery.Connected)
            {
                string batteryText = $"🔋 {battery.Percentage}% ({battery.LevelText})";
                if (battery.IsCharging) batteryText += " [⚡]";
                using var batFont = new Font("Segoe UI", 9F, FontStyle.Regular);
                using var batBrush = new SolidBrush(Color.FromArgb(140, 140, 170));
                var batSize = g.MeasureString(batteryText, batFont);
                g.DrawString(batteryText, batFont, batBrush, Width - PAD - batSize.Width, 12);
            }

            // Title separator
            using var sepPen = new Pen(Color.FromArgb(55, 55, 80));
            g.DrawLine(sepPen, PAD, TITLE_H - 5, Width - PAD, TITLE_H - 5);

            // Items grid
            using var itemFont = new Font("Segoe UI", 10F);
            using var selBgBrush = new SolidBrush(Color.FromArgb(0, 90, 190));
            using var normBgBrush = new SolidBrush(Color.FromArgb(35, 35, 48));
            using var normBorderPen = new Pen(Color.FromArgb(50, 50, 70));
            using var selBorderPen = new Pen(Color.FromArgb(0, 140, 255));
            using var normBrush = new SolidBrush(Color.FromArgb(200, 200, 225));
            using var selBrush = new SolidBrush(Color.White);

            for (int i = 0; i < _actions.Count; i++)
            {
                int row = i / _columns;
                int col = i % _columns;
                int x = PAD + col * (ITEM_W + GAP);
                int y = TITLE_H + row * (ITEM_H + GAP);

                bool selected = i == _selectedIndex;

                // Card background
                var bgRect = new Rectangle(x, y, ITEM_W, ITEM_H);
                g.FillRectangle(selected ? selBgBrush : normBgBrush, bgRect);
                g.DrawRectangle(selected ? selBorderPen : normBorderPen, bgRect);

                // Label
                string text = _actions[i].Label;
                var textSize = g.MeasureString(text, itemFont);
                float textX = x + (ITEM_W - textSize.Width) / 2;
                float textY = y + (ITEM_H - textSize.Height) / 2;
                g.DrawString(text, itemFont, selected ? selBrush : normBrush, textX, textY);
            }

            // Footer separator
            int footerY = Height - FOOTER_H;
            g.DrawLine(sepPen, PAD, footerY, Width - PAD, footerY);

            // Footer hint
            using var hintFont = new Font("Segoe UI", 9F);
            using var hintBrush = new SolidBrush(Color.FromArgb(130, 130, 160));
            g.DrawString("方向鍵 移動    [A/Enter] 執行    [B/Esc] 取消", hintFont, hintBrush, PAD, footerY + 9);

            // Outer border
            using var borderPen = new Pen(Color.FromArgb(65, 65, 95));
            g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
        }
    }
}
