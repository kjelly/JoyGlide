using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Windows.Forms;
using HidSharp;
using HidSharp.Reports;

namespace JoyGlide
{
    partial class Program
    {
        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT { public int X; public int Y; }

        [DllImport("user32.dll")]
        internal static extern IntPtr GetDesktopWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr FindWindow(string? lpClassName, string? lpWindowName);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string? lpszClass, string? lpszWindow);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        private const int GWL_STYLE = -16;
        private const int WS_CAPTION = 0x00C00000;
        private const int WS_MAXIMIZE = 0x01000000;

        [StructLayout(LayoutKind.Sequential)]
        public struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetCursorPos(int x, int y);

        /// <summary>
        /// Run a CursorTo* action: move the pointer to the centre of the focused
        /// window, or to a 3×3 grid zone of the monitor that window is on.
        /// </summary>
        private static void JumpCursor(string action)
        {
            IntPtr foreground = GetForegroundWindow();
            Rectangle? window = null;
            if (foreground != IntPtr.Zero && GetWindowRect(foreground, out RECT r))
                window = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);

            var screen = (foreground != IntPtr.Zero ? Screen.FromHandle(foreground) : Screen.PrimaryScreen)
                         ?? Screen.PrimaryScreen;
            if (screen == null || !CursorJump.TryResolve(action, screen.Bounds, window, out Point target))
                return;

            if (!SetCursorPos(target.X, target.Y))
            {
                Log($"[CursorJump] {action}: SetCursorPos failed (error {Marshal.GetLastWin32Error()})");
                return;
            }
            // The stick must continue from the new spot, not coast on old motion,
            // and the OSK slowdown needs the new position.
            _smoothedMoveX = 0.0;
            _smoothedMoveY = 0.0;
            _isInertiaActive = false;
            RefreshCursorPos();
            LogVerbose($"[CursorJump] {action} -> ({target.X}, {target.Y})");
            if (_config.ShowCursorJumpRing) ShowCursorJumpRing(target);
        }

        private static bool IsBorderlessFullscreen(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;

            int style = GetWindowLong(hwnd, GWL_STYLE);
            if ((style & WS_CAPTION) != 0)
            {
                return false; // Has a title bar/caption, so it is a standard maximized desktop window, not a game
            }

            if (GetWindowRect(hwnd, out RECT rect))
            {
                int width = rect.Right - rect.Left;
                int height = rect.Bottom - rect.Top;

                try
                {
                    var screen = Screen.FromHandle(hwnd);
                    if (width >= screen.Bounds.Width && height >= screen.Bounds.Height)
                    {
                        return true;
                    }
                }
                catch { }
            }
            return false;
        }

        internal static HelperMode ResolveForegroundMode(string activeProcess, bool oskVisible)
        {
            // OSK navigation requires the mouse/button translation even over a
            // fullscreen or Gamepad profile (AGENTS.md section 6).
            if (oskVisible) return HelperMode.Mouse;
            if (_config.AppSpecificModes.TryGetValue(activeProcess, out var mode) &&
                Enum.TryParse<HelperMode>(mode, true, out var parsed))
                return parsed;
            return _baseMode;
        }

        // Keep the actual process identity separate from OSK visibility. Replacing
        // it with "tabtip (osk)" made every stable OSK frame look like an app change,
        // causing synchronous log writes and tray icon redraws at the input rate.
        internal static void UpdateMappingStatus(string activeProcess, bool oskVisible,
            bool mappingActive, HelperMode resolvedMode, bool pointerOnly = false)
        {
            bool changed = _mappingActive != mappingActive || _lastResolvedMode != resolvedMode ||
                _lastActiveProcess != activeProcess || _lastOskVisible != oskVisible || _pointerOnly != pointerOnly;
            if (!changed) return;

            Log($"[PollLoop] State changed: MappingActive={_mappingActive}->{mappingActive}, ResolvedMode={_lastResolvedMode}->{resolvedMode}, ActiveProcess='{_lastActiveProcess}'->'{activeProcess}' (OskVisible={oskVisible}, PointerOnly={pointerOnly})");
            if (_lastActiveProcess != activeProcess) HideKeyOverviewIfStale(activeProcess);
            if (!KeyOverview.IsShellProcess(activeProcess)) _lastUserProcess = activeProcess.ToLowerInvariant();
            _pointerOnly = pointerOnly;
            _mappingActive = mappingActive;
            _lastResolvedMode = resolvedMode;
            _lastActiveProcess = activeProcess;
            _lastOskVisible = oskVisible;
            _uiSyncContext?.Post(o => _trayContext?.UpdateTrayUI(), null);
        }


        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        private static bool IsTerminalActive()
        {
            if (!_config.EnableTerminalStrictMode) return false;
            string activeProc = GetActiveProcessName();
            if (string.IsNullOrEmpty(activeProc)) return false;

            if (_config.TerminalProcesses != null)
            {
                foreach (var term in _config.TerminalProcesses)
                {
                    if (activeProc.Equals(term, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        /// <summary>True while Task View (Win+Tab) or the Alt+Tab switcher has the foreground.</summary>
        private static bool IsTaskSwitcherActive()
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return false;
            var cls = new StringBuilder(64);
            return GetClassName(hwnd, cls, cls.Capacity) > 0 && IsTaskSwitcherClass(cls.ToString());
        }

        // Windows 11 hosts both in XamlExplorerHostIslandWindow; the other two are Windows 10's.
        internal static bool IsTaskSwitcherClass(string className) =>
            className is "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame" or "TaskSwitcherWnd";

        internal static string GetActiveProcessName() => GetForegroundApp(GetForegroundWindow(), out _);

        private static string GetForegroundApp(IntPtr hwnd, out string? imagePath)
        {
            string name = GetWindowProcessName(hwnd, out imagePath);
            // Identify a hosted UWP app by its child, but measure the outer frame.
            if (name == "applicationframehost")
            {
                var child = FindWindowEx(hwnd, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                if (child != IntPtr.Zero)
                {
                    var childName = GetWindowProcessName(child, out var childPath);
                    if (childName.Length != 0)
                    {
                        imagePath = childPath;
                        return childName;
                    }
                }
            }
            return name;
        }

        private static string GetWindowProcessName(IntPtr hwnd, out string? imagePath)
        {
            imagePath = null;
            try
            {
                if (hwnd == IntPtr.Zero) return "";

                // Double protection: Check window class name first to detect touch keyboard instantly
                StringBuilder classBuilder = new StringBuilder(256);
                if (GetClassName(hwnd, classBuilder, classBuilder.Capacity) > 0)
                {
                    string className = classBuilder.ToString();
                    if (className.Equals("IPTip_Main_Window", StringComparison.OrdinalIgnoreCase))
                    {
                        return "tabtip";
                    }
                }

                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == 0) return "";

                // Try low-privilege OpenProcess query (works for elevated/UI containers like TextInputHost)
                IntPtr hProcess = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (int)pid);
                if (hProcess != IntPtr.Zero)
                {
                    try
                    {
                        StringBuilder buffer = new StringBuilder(1024);
                        int size = buffer.Capacity;
                        if (QueryFullProcessImageName(hProcess, 0, buffer, ref size))
                        {
                            imagePath = buffer.ToString();
                            return Path.GetFileNameWithoutExtension(imagePath).ToLowerInvariant();
                        }
                    }
                    finally
                    {
                        CloseHandle(hProcess);
                    }
                }

                // Fallback to standard diagnostics process
                using (var process = System.Diagnostics.Process.GetProcessById((int)pid))
                {
                    return process.ProcessName.ToLowerInvariant();
                }
            }
            catch
            {
                return "";
            }
        }
    }
}
