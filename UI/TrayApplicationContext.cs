using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using HidSharp;

namespace JoyGlide
{
    public class TrayApplicationContext : ApplicationContext
    {
        private NotifyIcon _trayIcon;
        private ContextMenuStrip _contextMenu;

        private ToolStripMenuItem _modeItem;
        private ToolStripMenuItem _baseModeMenu;
        private ToolStripMenuItem _baseModeAutoItem;
        private ToolStripMenuItem _baseModeMouseItem;
        private ToolStripMenuItem _baseModeGamepadItem;
        internal AllyRawInput GamepadWindow { get; }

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

            GamepadWindow = new AllyRawInput
            {
                ShowInTaskbar = false,
                FormBorderStyle = FormBorderStyle.None,
                Width = 0,
                Height = 0,
                StartPosition = FormStartPosition.Manual,
                Location = new Point(-10000, -10000)
            };
            // DirectInput needs a top-level HWND. Showing this window can steal
            // focus from Xbox Home at login, even with an offscreen location.
            Program.TrayWindowHandle = GamepadWindow.Handle;
            HideFromAltTab(Program.TrayWindowHandle);

            // Create Context Menu
            _contextMenu = new ContextMenuStrip();

            _modeItem = new ToolStripMenuItem("按壓鍵: 方向鍵 (ArrowKeys)", null, ToggleMode);
            _contextMenu.Items.Add(_modeItem);

            // Base-mode switcher: pick Auto / Mouse / Gamepad directly from the tray.
            _baseModeAutoItem = new ToolStripMenuItem("自動 (Auto)", null, (s, e) => SetBaseMode(HelperMode.Auto));
            _baseModeMouseItem = new ToolStripMenuItem("滑鼠 (Mouse)", null, (s, e) => SetBaseMode(HelperMode.Mouse));
            _baseModeGamepadItem = new ToolStripMenuItem("手把 (Gamepad)", null, (s, e) => SetBaseMode(HelperMode.Gamepad));
            _baseModeMenu = new ToolStripMenuItem("模式");
            _baseModeMenu.DropDownItems.Add(_baseModeAutoItem);
            _baseModeMenu.DropDownItems.Add(_baseModeMouseItem);
            _baseModeMenu.DropDownItems.Add(_baseModeGamepadItem);
            _contextMenu.Items.Add(_baseModeMenu);

            // Active Gamepads Submenu
            var activeGamepadsMenu = new ToolStripMenuItem("生效手把");
            _contextMenu.Items.Add(activeGamepadsMenu);

            _contextMenu.Opening += (s, e) =>
            {
                RefreshActiveGamepadsSubmenu(activeGamepadsMenu);
            };

            _contextMenu.Items.Add(new ToolStripMenuItem("重載設定檔", null, (s, e) =>
            {
                Program.PostInputCommand(Program.Configuration.RequestReload);
            }));
            _contextMenu.Items.Add(new ToolStripMenuItem("編輯設定檔", null, OpenConfigFile));
            _contextMenu.Items.Add(new ToolStripMenuItem("開啟記錄檔", null, (s, e) =>
            {
                try { System.Diagnostics.Process.Start("notepad.exe", Program.LogFilePath); }
                catch (Exception ex) { Program.Log($"[Tray] Could not open log: {ex.Message}"); }
            }));

            _contextMenu.Items.Add(new ToolStripMenuItem("重新校正陀螺儀", null, (s, e) =>
            {
                // Hold the controller still; the next ~20 samples re-capture the rest bias.
                Program.PostInputCommand(Program.RequestGyroRecalibration);
                Program.Beeps.Enqueue(1200, 120);
            }));

            _contextMenu.Items.Add(new ToolStripMenuItem("重置搖桿範圍校準", null, (s, e) =>
            {
                Program.PostInputCommand(Program.ResetStickRangeCalibration);
                Program.Beeps.Enqueue(1000, 150);
            }));

            _contextMenu.Items.Add(new ToolStripSeparator());


            _contextMenu.Items.Add(new ToolStripSeparator());

            _contextMenu.Items.Add(new ToolStripMenuItem("按鍵一覽", null, (s, e) => Program.ToggleKeyOverviewFromTray()));

            _contextMenu.Items.Add(new ToolStripMenuItem("設定...", null, (s, e) =>
            {
                SettingsForm.ShowModal();
            }));

            // Start at sign-in: a shortcut in the user's Startup folder.
            var startupItem = new ToolStripMenuItem("登入 Windows 時自動啟動");
            startupItem.Click += (s, e) =>
            {
                string? exe = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exe)) return;
                bool enable = !startupItem.Checked;
                try
                {
                    StartupShortcut.SetForCurrentUser(exe, enable);
                    Program.Log($"[Tray] Start at sign-in {(enable ? "enabled" : "disabled")} for \"{exe}\".");
                }
                catch (Exception ex)
                {
                    Program.Log($"[Tray] Could not change start at sign-in: {ex.Message}");
                    _trayIcon?.ShowBalloonTip(4000, "JoyGlide", "無法變更自動啟動設定：" + ex.Message, ToolTipIcon.Warning);
                }
            };
            _contextMenu.Opening += (s, e) =>
            {
                string? exe = Environment.ProcessPath;
                try { startupItem.Checked = !string.IsNullOrEmpty(exe) && StartupShortcut.IsEnabledForCurrentUser(exe); }
                catch { startupItem.Checked = false; }
            };
            _contextMenu.Items.Add(startupItem);

            // Restart as admin (only shown when not already elevated)
            if (!Program.IsRunningAsAdmin())
            {
                _contextMenu.Items.Add(new ToolStripMenuItem("以系統管理員身分重新啟動", null, (s, e) =>
                {
                    Program.PostInputCommand(Program.RequestAdminRestart);
                }));
            }

            _contextMenu.Items.Add(new ToolStripSeparator());

            _contextMenu.Items.Add(new ToolStripMenuItem("結束程式", null, ExitApp));

            // Create Tray Icon
            _trayIcon = new NotifyIcon
            {
                ContextMenuStrip = _contextMenu,
                Text = "JoyGlide",
                Visible = true
            };

            UpdateTrayUI();
            _trayIcon.DoubleClick += ToggleMappingStatus;

            // Note: OSK / input pane visibility is polled on the background
            // PollControllerLoop in Program.cs, which already posts
            // UpdateTrayUI() to this UI sync context on every state change.
            // No additional UI-thread timer is needed here.
        }

        private void ToggleMappingStatus(object? sender, EventArgs e)
        {
            Program.PostInputCommand(() =>
            {
                Program._manualSuspend = !Program._manualSuspend;
                Program.TransitionTo(Direction.None);
                Program.ReleaseAllButtons();
                Program._uiSyncContext?.Post(_ => UpdateTrayUI(), null);
                if (Program._config.HapticStateToggle) Program.TriggerHapticRumble(35000, 35000, 200);
            });
        }

        public void SetBaseMode(HelperMode mode)
        {
            var candidate = new ConfigurationSnapshot(Program._config).Restore();
            candidate.BaseMode = mode.ToString();
            Program.QueueConfiguration(new ConfigurationSnapshot(candidate), save: true);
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

            // Reflect the current base mode in the switcher submenu.
            _baseModeMenu.Text = $"模式: {modeText}";
            _baseModeAutoItem.Checked = Program._baseMode == HelperMode.Auto;
            _baseModeMouseItem.Checked = Program._baseMode == HelperMode.Mouse;
            _baseModeGamepadItem.Checked = Program._baseMode == HelperMode.Gamepad;

            string activeProc = Program.GetActiveProcessName();
            string activeStateText = ForegroundPolicy.IsXboxApp(activeProc) ? "Xbox 原生手把" :
                Program._pointerOnly ? "Game Bar 滑鼠指標" :
                Program._mappingActive ? "映射中 (Active)" : (Program._manualSuspend ? "手動暫停 (Paused)" : "暫停映射 (Suspended)");
            if (string.IsNullOrEmpty(activeProc)) activeProc = "無";

            var battery = Program.GetCurrentBatteryStatus();
            string batText = "";
            if (battery.Connected)
            {
                batText = $"\n電量: {battery.Percentage}% ({battery.LevelText})";
                if (battery.IsCharging) batText += " [充電中]";
            }
            else
            {
                batText = "\n電量: 未連接";
            }

            _trayIcon.Text = BuildTooltip(modeText, activeStateText, activeProc, batText);
        }

        // NotifyIcon.Text throws ArgumentOutOfRangeException above 127 characters.
        private const int MaxTooltipLength = 127;

        internal static string BuildTooltip(string modeText, string stateText, string activeProc, string batText)
        {
            string Compose(string proc) => $"JoyGlide\n模式: {modeText}\n狀態: {stateText}\n前景: {proc}{batText}";

            string text = Compose(activeProc);
            if (text.Length > MaxTooltipLength)
            {
                // Shorten the only unbounded part (the process name) first.
                int keep = activeProc.Length - (text.Length - MaxTooltipLength) - 1;
                text = Compose(keep > 0 ? activeProc.Substring(0, keep) + "…" : "…");
            }
            return text.Length > MaxTooltipLength ? text.Substring(0, MaxTooltipLength) : text;
        }

        public void ShowLowBatteryNotification(string deviceName, string levelText, int percentage)
        {
            _trayIcon.ShowBalloonTip(
                3000,
                "JoyGlide 電量警示",
                $"控制器 [{deviceName}] 電量過低 ({levelText} - 約 {percentage}%)，請及時充電！",
                ToolTipIcon.Warning
            );
        }

        public void ShowConfigErrorNotification(string detail)
        {
            const int maxDetail = 180; // balloon text is limited to 255 characters
            if (detail.Length > maxDetail) detail = detail.Substring(0, maxDetail) + "…";
            _trayIcon.ShowBalloonTip(8000, "JoyGlide 設定檔有誤",
                $"config.json 無法讀取，已保留原本的設定。\n{detail}", ToolTipIcon.Error);
        }

        internal void ShowRestartSaveError() => _trayIcon.ShowBalloonTip(8000,
            "JoyGlide 設定尚未儲存", "無法完成設定儲存，已取消重新啟動。程式會繼續嘗試儲存。", ToolTipIcon.Error);

        public void ShowPollingStallNotification() => _trayIcon.ShowBalloonTip(5000,
            "JoyGlide 輸入暫時停滯", "控制器或系統操作超過 5 秒未回應；恢復後會自動清除按鍵狀態。", ToolTipIcon.Warning);

        private Icon CreateDynamicIcon(bool active, HelperMode baseMode, HelperMode resolvedMode)
        {
            string modeChar = baseMode switch
            {
                HelperMode.Mouse => "M",
                HelperMode.Gamepad => "G",
                HelperMode.Auto => "A",
                _ => "?"
            };

            // Same gamepad shape as the application icon: blue while mapping is
            // active, grey while suspended, with the base-mode letter on it.
            // Rendered at 32 px so Windows scales it down (sharp) rather than up.
            return AppIcon.CreateTrayIcon(32, active ? AppIcon.ActiveColor : AppIcon.InactiveColor, modeChar);
        }

        private void ToggleMode(object? sender, EventArgs e)
        {
            var candidate = new ConfigurationSnapshot(Program._config).Restore();
            candidate.KeyMode = candidate.KeyMode.Equals("ArrowKeys", StringComparison.OrdinalIgnoreCase) ? "WASD" : "ArrowKeys";
            Program.QueueConfiguration(new ConfigurationSnapshot(candidate), save: true);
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
            GamepadWindow.Dispose();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            Application.Exit();
        }

        private void RefreshActiveGamepadsSubmenu(ToolStripMenuItem parentMenu)
        {
            parentMenu.DropDownItems.Clear();

            var c = new ConfigurationSnapshot(Program._config).Restore();
            if (c.ActiveControllers == null)
            {
                c.ActiveControllers = new List<string> { "All" };
            }
            bool isAll = c.ActiveControllers.Count == 0 || c.ActiveControllers.Contains("All");

            // 1. "全部" (All)
            var allItem = new ToolStripMenuItem("全部 (All)", null, (s, e) =>
            {
                if (isAll) return;
                c.ActiveControllers = new List<string> { "All" };
                Program.QueueConfiguration(new ConfigurationSnapshot(c), save: true);
                RefreshActiveGamepadsSubmenu(parentMenu);
            });
            allItem.Checked = isAll;
            parentMenu.DropDownItems.Add(allItem);

            parentMenu.DropDownItems.Add(new ToolStripSeparator());

            // Helper to toggle a specific controller
            Action<string, bool> toggleController = (id, currentVal) =>
            {
                if (isAll)
                {
                    c.ActiveControllers = new List<string> { id };
                }
                else
                {
                    if (currentVal)
                    {
                        c.ActiveControllers.Remove(id);
                    }
                    else
                    {
                        if (!c.ActiveControllers.Contains(id))
                            c.ActiveControllers.Add(id);
                    }
                }
                Program.QueueConfiguration(new ConfigurationSnapshot(c), save: true);
                RefreshActiveGamepadsSubmenu(parentMenu);
            };

            // 2. XInput controllers 1-4
            for (uint i = 0; i < 4; i++)
            {
                string id = $"XInput #{i + 1}";
                bool isConnected = XInputNative.XInputGetState(i, out _) == 0;
                bool isChecked = !isAll && c.ActiveControllers.Contains(id);
                string displayText = $"XInput 手把 {i + 1}" + (isConnected ? "" : " (未連接)");

                var xiItem = new ToolStripMenuItem(displayText, null, (s, e) => toggleController(id, isChecked));
                xiItem.Checked = isChecked;
                xiItem.Enabled = !isAll;
                parentMenu.DropDownItems.Add(xiItem);
            }

            // 3. Switch Pro (HID)
            {
                string id = "Switch Pro (HID)";
                bool isConnected = Program._switchStateConnected || DeviceList.Local.GetHidDevices(0x057E).Any(d => d.ProductID == 0x2009);
                bool isChecked = !isAll && c.ActiveControllers.Contains(id);
                string displayText = "Switch Pro 手把 (HID)" + (isConnected ? "" : " (未連接)");

                var swItem = new ToolStripMenuItem(displayText, null, (s, e) => toggleController(id, isChecked));
                swItem.Checked = isChecked;
                swItem.Enabled = !isAll;
                parentMenu.DropDownItems.Add(swItem);
            }

            // 4. DInput controllers
            // Cached by the poll loop; enumerating here could freeze the menu.
            var connectedDInput = Program.KnownDInputDevices;
            if (connectedDInput.Count > 0 || (!isAll && c.ActiveControllers.Any(x => x.StartsWith("DInput: "))))
            {
                parentMenu.DropDownItems.Add(new ToolStripSeparator());

                var processedGuids = new HashSet<Guid>();

                foreach (var dev in connectedDInput)
                {
                    string guidStr = dev.Guid.ToString();
                    string id = $"DInput: {guidStr}|{dev.Name}";

                    bool isChecked = !isAll && c.ActiveControllers.Any(x => x.StartsWith($"DInput: {guidStr}", StringComparison.OrdinalIgnoreCase));

                    string actualId = isChecked
                        ? (c.ActiveControllers.FirstOrDefault(x => x.StartsWith($"DInput: {guidStr}", StringComparison.OrdinalIgnoreCase)) ?? id)
                        : id;

                    var diItem = new ToolStripMenuItem(dev.Name, null, (s, e) => toggleController(actualId, isChecked));
                    diItem.Checked = isChecked;
                    diItem.Enabled = !isAll;
                    parentMenu.DropDownItems.Add(diItem);

                    processedGuids.Add(dev.Guid);
                }

                // Add disconnected saved DInput controllers
                if (!isAll)
                {
                    foreach (var activeId in c.ActiveControllers)
                    {
                        if (activeId.StartsWith("DInput: ", StringComparison.OrdinalIgnoreCase))
                        {
                            var parts = activeId.Substring(8).Split('|');
                            if (parts.Length > 0 && Guid.TryParse(parts[0], out var guid))
                            {
                                if (!processedGuids.Contains(guid))
                                {
                                    string name = parts.Length > 1 ? parts[1] : "未知 DInput 手把";
                                    var diItem = new ToolStripMenuItem($"{name} (未連接)", null, (s, e) => toggleController(activeId, true));
                                    diItem.Checked = true;
                                    diItem.Enabled = !isAll;
                                    parentMenu.DropDownItems.Add(diItem);
                                }
                            }
                        }
                    }
                }
            }
        }
    }
}
