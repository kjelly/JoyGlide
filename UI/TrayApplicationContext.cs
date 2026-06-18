using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace JoyGlide
{
    public class TrayApplicationContext : ApplicationContext
    {
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _contextMenu;

        private ToolStripMenuItem _modeItem;
        private Form _messageWindow;

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x80;
        private const int WS_EX_APPWINDOW = 0x40000;

        internal static void HideFromAltTab(IntPtr hWnd)
        {
            int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
            // Add TOOLWINDOW (hides from Alt+Tab) and remove APPWINDOW (taskbar entry)
            exStyle |= WS_EX_TOOLWINDOW;
            exStyle &= ~WS_EX_APPWINDOW;
            SetWindowLong(hWnd, GWL_EXSTYLE, exStyle);
        }

        public TrayApplicationContext()
        {
            Program._trayContext = this;
            Program._uiSyncContext = SynchronizationContext.Current;

            _messageWindow = new Form
            {
                ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.None,
                Width = 0,
                Height = 0,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-10000, -10000)
            };
            _messageWindow.Show();
            Program.TrayWindowHandle = _messageWindow.Handle;
            HideFromAltTab(Program.TrayWindowHandle);

            // Create Context Menu
            _contextMenu = new ContextMenuStrip();

            _modeItem = new ToolStripMenuItem("按壓鍵: 方向鍵 (ArrowKeys)", null, ToggleMode);
            _contextMenu.Items.Add(_modeItem);

            _contextMenu.Items.Add(new ToolStripMenuItem("重載設定檔", null, (s, e) =>
            {
                Program.LoadConfiguration();
                UpdateTrayUI();
            }));
            _contextMenu.Items.Add(new ToolStripMenuItem("編輯設定檔", null, OpenConfigFile));

            _contextMenu.Items.Add(new ToolStripMenuItem("重新校正陀螺儀", null, (s, e) =>
            {
                // Hold the controller still; the next ~20 samples re-capture the rest bias.
                Program.RequestGyroRecalibration();
                try { Console.Beep(1200, 120); } catch { }
            }));

            _contextMenu.Items.Add(new ToolStripSeparator());

            _contextMenu.Items.Add(new ToolStripMenuItem("設定...", null, (s, e) =>
            {
                var form = new SettingsForm();
                form.ShowDialog();
            }));

            // Restart as admin (only shown when not already elevated)
            if (!Program.IsRunningAsAdmin())
            {
                _contextMenu.Items.Add(new ToolStripMenuItem("以系統管理員身分重新啟動", null, (s, e) =>
                {
                    Program.SaveConfiguration();
                    Program.RestartAsAdmin();
                }));
            }

            _contextMenu.Items.Add(new ToolStripSeparator());

            _contextMenu.Items.Add(new ToolStripMenuItem("結束程式", null, ExitApp));

            // Create Tray Icon
            _trayIcon = new NotifyIcon
            {
                ContextMenuStrip = _contextMenu,
                Text = "ROG Ally X Stick Snap Helper",
                Visible = true
            };

            UpdateTrayUI();
            _trayIcon.DoubleClick += ToggleMappingStatus;

            // Create a timer to check input pane visibility periodically on the UI thread (STA)
            var inputPaneTimer = new System.Windows.Forms.Timer();
            inputPaneTimer.Interval = 250; // check 4 times a second
            inputPaneTimer.Tick += (s, e) => {
                Program.UpdateInputPaneState();
            };
            inputPaneTimer.Start();
        }

        private void ToggleMappingStatus(object? sender, EventArgs e)
        {
            Program._manualSuspend = !Program._manualSuspend;

            // Release all simulated inputs immediately when suspending
            Program.TransitionTo(Direction.None);
            Program.ReleaseAllButtons();

            UpdateTrayUI();

            try
            {
                Console.Beep(Program._manualSuspend ? 800 : 1200, 200);
            }
            catch { }
        }

        public void SetBaseMode(HelperMode mode)
        {
            Program._baseMode = mode;
            Program.SaveConfiguration();
            Program.TransitionTo(Direction.None);
            Program.ReleaseAllButtons();
            UpdateTrayUI();

            try
            {
                Console.Beep(1000, 150);
            }
            catch { }
        }

        public void UpdateTrayUI()
        {
            var oldIcon = _trayIcon.Icon;
            _trayIcon.Icon = CreateDynamicIcon(Program._mappingActive, Program._baseMode, Program._lastResolvedMode);
            oldIcon?.Dispose();

            _modeItem.Text = $"按壓鍵: {Program._config.KeyMode}";

            // Set tooltip text
            string modeText = Program._baseMode switch
            {
                HelperMode.Mouse => "滑鼠 (Mouse)",
                HelperMode.Gamepad => "手把 (Gamepad)",
                HelperMode.Auto => "自動 (Auto)",
                _ => "未知"
            };

            string activeStateText = Program._mappingActive ? "映射中 (Active)" : (Program._manualSuspend ? "手動暫停 (Paused)" : "暫停映射 (Suspended)");
            string activeProc = Program.GetActiveProcessName();
            if (string.IsNullOrEmpty(activeProc)) activeProc = "無";

            _trayIcon.Text = $"Stick Snap Helper\n模式: {modeText}\n狀態: {activeStateText}\n前景: {activeProc}";
        }

        private Icon CreateDynamicIcon(bool active, HelperMode baseMode, HelperMode resolvedMode)
        {
            using (Bitmap bmp = new Bitmap(16, 16))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);

                Brush brush = active ? Brushes.DeepSkyBlue : Brushes.Gray;
                g.FillEllipse(brush, 1, 1, 14, 14);
                g.DrawEllipse(active ? Pens.White : Pens.DarkGray, 1, 1, 14, 14);

                string modeChar = baseMode switch
                {
                    HelperMode.Mouse => "M",
                    HelperMode.Gamepad => "G",
                    HelperMode.Auto => "A",
                    _ => "?"
                };

                using (Font font = new Font("Segoe UI", 8, FontStyle.Bold))
                {
                    g.DrawString(modeChar, font, Brushes.White, 2.5f, 0.5f);
                }

                IntPtr hIcon = bmp.GetHicon();
                using (Icon tempIcon = Icon.FromHandle(hIcon))
                {
                    Icon result = (Icon)tempIcon.Clone();
                    DestroyIcon(hIcon);
                    return result;
                }
            }
        }

        private void ToggleMode(object? sender, EventArgs e)
        {
            Program._config.KeyMode = Program._config.KeyMode.Equals("ArrowKeys", StringComparison.OrdinalIgnoreCase) ? "WASD" : "ArrowKeys";
            Program.ApplyModeMappings(Program._config);
            Program.SaveConfiguration();
            UpdateTrayUI();
        }

        private void OpenConfigFile(object? sender, EventArgs e)
        {
            try
            {
                // Open the unified per-user config (see Program.ConfigFilePath),
                // not an exe-local copy — those no longer take effect.
                System.Diagnostics.Process.Start("notepad.exe", Program.ConfigFilePath);
            }
            catch { }
        }

        private void ExitApp(object? sender, EventArgs e)
        {
            Program.Shutdown();
            _messageWindow.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            Application.Exit();
        }
    }
}
