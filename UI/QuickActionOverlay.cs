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

        private const int ITEM_H    = 36;
        private const int TITLE_H   = 40;
        private const int FOOTER_H  = 34;
        private const int PAD       = 14;
        private const int FORM_W    = 300;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOMOVE = 0x0002, SWP_NOSIZE = 0x0001;

        public QuickActionOverlay(List<ButtonAction> actions, Action<ButtonAction> onConfirm)
        {
            _actions  = actions;
            _onConfirm = onConfirm;

            FormBorderStyle = FormBorderStyle.None;
            BackColor       = Color.FromArgb(20, 20, 28);
            TopMost         = true;
            ShowInTaskbar   = false;
            StartPosition   = FormStartPosition.Manual;

            int h = TITLE_H + Math.Min(actions.Count, 12) * ITEM_H + FOOTER_H;
            Size = new Size(FORM_W, h);

            var screen = Screen.FromPoint(Cursor.Position);
            Location = new Point(
                screen.Bounds.X + (screen.Bounds.Width  - FORM_W) / 2,
                screen.Bounds.Y + (screen.Bounds.Height - h)      / 2);

            SetStyle(ControlStyles.UserPaint |
                     ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.DoubleBuffer, true);

            KeyPreview = true;
            KeyDown   += OnKeyDown;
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
                case Keys.Up:     MoveSelection(-1); e.Handled = true; break;
                case Keys.Down:   MoveSelection(1);  e.Handled = true; break;
                case Keys.Enter:  Confirm();          e.Handled = true; break;
                case Keys.Escape: Close();            e.Handled = true; break;
            }
        }

        public void MoveSelection(int delta)
        {
            if (_actions.Count == 0) return;
            _selectedIndex = (_selectedIndex + delta + _actions.Count) % _actions.Count;
            Invalidate();
        }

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

            // Title separator
            using var sepPen = new Pen(Color.FromArgb(55, 55, 80));
            g.DrawLine(sepPen, PAD, TITLE_H - 5, Width - PAD, TITLE_H - 5);

            // Items
            int visible = Math.Min(_actions.Count, 12);
            using var itemFont   = new Font("Segoe UI", 11F);
            using var selBgBrush = new SolidBrush(Color.FromArgb(0, 90, 190));
            using var normBrush  = new SolidBrush(Color.FromArgb(200, 200, 225));
            using var selBrush   = new SolidBrush(Color.White);

            for (int i = 0; i < visible; i++)
            {
                int y        = TITLE_H + i * ITEM_H;
                bool selected = i == _selectedIndex;

                if (selected)
                    g.FillRectangle(selBgBrush,
                        PAD - 4, y + 2, Width - (PAD - 4) * 2, ITEM_H - 4);

                string prefix = selected ? "▶ " : "  ";
                g.DrawString(prefix + _actions[i].Label, itemFont,
                    selected ? selBrush : normBrush,
                    PAD, y + (ITEM_H - itemFont.Height) / 2 + 1);
            }

            // Footer separator
            int footerY = Height - FOOTER_H;
            g.DrawLine(sepPen, PAD, footerY, Width - PAD, footerY);

            // Footer hint
            using var hintFont  = new Font("Segoe UI", 9F);
            using var hintBrush = new SolidBrush(Color.FromArgb(130, 130, 160));
            g.DrawString("[A/Enter] 執行    [B/Esc] 取消", hintFont, hintBrush, PAD, footerY + 9);

            // Outer border
            using var borderPen = new Pen(Color.FromArgb(65, 65, 95));
            g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
        }
    }
}
