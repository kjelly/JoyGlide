using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JoyGlide
{
    /// <summary>
    /// Base for the on-screen overlays (toast, key overview, menus, gesture
    /// pads…): a borderless, always-on-top window that stays out of the
    /// taskbar and is placed by its own code. By default it never takes focus,
    /// so the program underneath keeps receiving the keys JoyGlide sends.
    /// </summary>
    public class OverlayForm : Form
    {
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
            int X, int Y, int cx, int cy, uint uFlags);
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;

        public OverlayForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            TopMost = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
        }

        // These are read while the window handle is being created, which can
        // happen before a derived constructor has run: override them with
        // constants, not with values computed from instance fields.

        /// <summary>Create the window as one that clicks and keys cannot activate.</summary>
        protected virtual bool NoActivateStyle => true;

        /// <summary>Let mouse clicks fall through to whatever is underneath, and hide from Alt+Tab.</summary>
        protected virtual bool ClickThrough => false;

        /// <summary>Re-assert the top-most position once shown, above other top-most windows.</summary>
        protected virtual bool RaiseToTopOnShown => false;

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                if (NoActivateStyle) cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                if (ClickThrough) cp.ExStyle |= WS_EX_TOOLWINDOW | WS_EX_TRANSPARENT;
                return cp;
            }
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (RaiseToTopOnShown)
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE);
        }
    }
}
