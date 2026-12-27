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
        // Best-effort cursor position tracker. JoyGlide itself never sets the
        // cursor (the OS does, after our MoveMouse input is delivered), so we
        // can only update this by reading GetCursorPos at strategic points
        // (controller tick + when the OSK appears/moves). Used by the OSK
        // cursor-precision slowdown to decide whether the mouse is currently
        // over the on-screen keyboard rect.
        private static int _cursorX = 0;
        private static int _cursorY = 0;
        private static bool _cursorPosKnown = false;

        // ── OSK cursor-precision state ──────────────────────────────────────────
        // IsTouchKeyboardVisible() is an expensive FindWindow loop; cache the
        // most recent result so the per-tick right-stick pipeline can apply the
        // slowdown multiplier without re-scanning every frame. _oskHitRect is
        // the screen-space rect of the on-screen keyboard (zeroed when hidden).
        // Both are refreshed once per PollControllerLoop tick.
        private static bool _oskVisibleCached = false;
        private static RECT _oskHitRect = new RECT { Left = 0, Top = 0, Right = 0, Bottom = 0 };
        private static IntPtr _oskHitRectHwnd = IntPtr.Zero;
        private static long _lastOskScanTickMs = long.MinValue;
        private const int OskScanIntervalMs = 100;

        /// <summary>
        /// Pure point-in-rect test with symmetric inward padding. Used by the
        /// OSK cursor-precision mode to decide whether the mouse cursor is
        /// currently sitting inside the on-screen keyboard, and therefore
        /// whether the right-stick / gyro mouse should be slowed down.
        /// Public for unit testing.
        /// </summary>
        public static bool IsPointInsidePaddedRect(int x, int y, RECT r, int padding)
        {
            if (padding < 0) padding = 0; // negative padding would only expand; clamp to 0
            int left = r.Left + padding;
            int top = r.Top + padding;
            int right = r.Right - padding;
            int bottom = r.Bottom - padding;
            // Degenerate rect (padding ate the whole region) — treat as empty.
            if (right < left || bottom < top) return false;
            return x >= left && x <= right && y >= top && y <= bottom;
        }

        private static bool IsWindowReallyVisible(IntPtr hwnd, string name, bool log)
        {
            if (hwnd == IntPtr.Zero) return false;
            bool visible = IsWindowVisible(hwnd);
            int cloaked = 0;
            int hr = DwmGetWindowAttribute(hwnd, 14, out cloaked, sizeof(int)); // 14 = DWMWA_CLOAKED

            if (log)
            {
                Log($"[KeyboardDetect] Checking '{name}' (HWND: 0x{hwnd.ToString("X")}): IsWindowVisible={visible}, Cloaked={cloaked} (hr=0x{hr:X})");
            }

            if (!visible) return false;
            if (hr == 0 && cloaked != 0)
            {
                return false;
            }
            return true;
        }

        private static bool IsTextInputHostWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return false;

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == 0) return false;

            string processName = "";
            IntPtr hProcess = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, (int)pid);
            if (hProcess != IntPtr.Zero)
            {
                try
                {
                    StringBuilder buffer = new StringBuilder(1024);
                    int size = buffer.Capacity;
                    if (QueryFullProcessImageName(hProcess, 0, buffer, ref size))
                    {
                        string fullPath = buffer.ToString();
                        processName = Path.GetFileNameWithoutExtension(fullPath).ToLower();
                    }
                }
                finally
                {
                    CloseHandle(hProcess);
                }
            }

            if (string.IsNullOrEmpty(processName))
            {
                try
                {
                    using (var process = System.Diagnostics.Process.GetProcessById((int)pid))
                    {
                        processName = process.ProcessName.ToLower();
                    }
                }
                catch { }
            }

            return processName == "textinputhost";
        }

        private static bool IsTouchKeyboardVisible()
        {
            // Thin wrapper — the heavy FindWindow / DwmGetWindowAttribute scan
            // lives in TryFindVisibleOskHwnd so PollControllerLoop can reuse the
            // same scan to also refresh the cached hit-rect (see RefreshOskState).
            return TryFindVisibleOskHwnd(out _);
        }

        /// <summary>
        /// Run the OSK detection scan and return the visible on-screen keyboard
        /// window handle (IntPtr.Zero if none). Single source of truth for
        /// "is the OSK up right now" — also used to refresh the cached
        /// hit-rect that powers cursor-precision slowdown.
        /// </summary>
        private static bool TryFindVisibleOskHwnd(out IntPtr hwnd)
        {
            hwnd = IntPtr.Zero;
            bool logThisTick = _config.EnableVerboseLogging
                && (DateTime.UtcNow - _lastOskLogTime).TotalMilliseconds >= 2000;
            try
            {
                if (logThisTick)
                {
                    _lastOskLogTime = DateTime.UtcNow;
                }

                // Classic osk.exe has a different window class from TabTip.
                IntPtr hwndClassic = FindWindow("OSKMainClass", null);
                if (IsWindowReallyVisible(hwndClassic, "OSKMainClass", logThisTick))
                {
                    if (!_lastLoggedOskState) Log("[KeyboardDetect] Classic OSK became visible");
                    _lastLoggedOskState = true;
                    hwnd = hwndClassic;
                    return true;
                }

                // 1. Check legacy/TabTip main window
                IntPtr hwndTip = FindWindow("IPTip_Main_Window", null);
                if (hwndTip != IntPtr.Zero)
                {
                    if (IsWindowReallyVisible(hwndTip, "IPTip_Main_Window", logThisTick))
                    {
                        if (!_lastLoggedOskState)
                        {
                            Log("[KeyboardDetect] Touch Keyboard (legacy) became visible");
                            _lastLoggedOskState = true;
                        }
                        hwnd = hwndTip;
                        return true;
                    }
                }

                // 2. Check modern Windows 10/11 touch keyboard hosted under ApplicationFrameWindow
                IntPtr parent = IntPtr.Zero;
                while ((parent = FindWindowEx(IntPtr.Zero, parent, "ApplicationFrameWindow", null)) != IntPtr.Zero)
                {
                    IntPtr child = FindWindowEx(parent, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null);
                    if (child != IntPtr.Zero)
                    {
                        if (IsTextInputHostWindow(child) &&
                            IsWindowReallyVisible(child, "Microsoft Text Input Application (child of ApplicationFrameWindow)", logThisTick))
                        {
                            if (!_lastLoggedOskState)
                            {
                                Log("[KeyboardDetect] Touch Keyboard (UWP child) became visible");
                                _lastLoggedOskState = true;
                            }
                            hwnd = child;
                            return true;
                        }
                    }
                }

                // 3. Check if it's a top-level Windows.UI.Core.CoreWindow directly
                IntPtr hwndDirect = IntPtr.Zero;
                while ((hwndDirect = FindWindowEx(IntPtr.Zero, hwndDirect, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero)
                {
                    if (IsTextInputHostWindow(hwndDirect) &&
                        IsWindowReallyVisible(hwndDirect, "Microsoft Text Input Application (Direct)", logThisTick))
                    {
                        if (!_lastLoggedOskState)
                        {
                            Log("[KeyboardDetect] Touch Keyboard (UWP direct) became visible");
                            _lastLoggedOskState = true;
                        }
                        hwnd = hwndDirect;
                        return true;
                    }
                }

                if (logThisTick)
                {
                    Log($"[KeyboardDetect] No visible touch keyboard detected. Handles - IPTip_Main_Window: {hwndTip}");
                }

                if (_lastLoggedOskState)
                {
                    Log("[KeyboardDetect] Touch Keyboard is no longer visible");
                    _lastLoggedOskState = false;
                }
            }
            catch (Exception ex)
            {
                if (logThisTick)
                {
                    Log($"[KeyboardDetect] Error checking touch keyboard: {ex.Message}");
                }
            }
            return false;
        }

        /// <summary>
        /// Refresh OSK discovery at most every 100 ms. Check a cached window's
        /// visibility at the input rate; RT still performs immediate discovery.
        /// </summary>
        internal static void RefreshOskState()
        {
            long nowMs = Environment.TickCount64;
            bool scanDue = _lastOskScanTickMs == long.MinValue || nowMs - _lastOskScanTickMs >= OskScanIntervalMs;
            IntPtr hwnd = _oskHitRectHwnd;
            bool visible = _oskVisibleCached;
            if (scanDue)
            {
                _lastOskScanTickMs = nowMs;
                visible = TryFindVisibleOskHwnd(out hwnd);
            }
            else if (visible && !IsWindowReallyVisible(hwnd, "cached OSK", false))
            {
                visible = false;
                // Discover a replacement window immediately on the next tick.
                _lastOskScanTickMs = long.MinValue;
            }
            if (visible)
            {
                if (_oskHitRectHwnd != hwnd || !_oskVisibleCached || scanDue)
                {
                    // OSK just appeared (or its window handle changed — e.g.
                    // host process restarted). Re-read the screen rect.
                    if (GetWindowRect(hwnd, out RECT r))
                    {
                        UpdateOskGeometry(hwnd, r);
                    }
                    else
                    {
                        // GetWindowRect failed — fall back to "visible" without a rect
                        // so other OSK code paths (RT input-method switch) still work,
                        // but the cursor-precision slowdown is disabled for this frame.
                        UpdateOskGeometry(hwnd, default);
                    }
                }
            }
            else if (_oskVisibleCached)
            {
                _oskVisibleCached = false;
                _oskHitRectHwnd = IntPtr.Zero;
                _oskHitRect = new RECT { Left = 0, Top = 0, Right = 0, Bottom = 0 };
            }
        }

        internal static bool UpdateOskGeometry(IntPtr hwnd, RECT rect)
        {
            bool changed = !_oskVisibleCached || _oskHitRectHwnd != hwnd ||
                _oskHitRect.Left != rect.Left || _oskHitRect.Top != rect.Top ||
                _oskHitRect.Right != rect.Right || _oskHitRect.Bottom != rect.Bottom;
            _oskHitRect = rect;
            _oskHitRectHwnd = hwnd;
            _oskVisibleCached = true;
            if (changed) Log($"[OskCursorPrecision] OSK hit-rect updated: L={rect.Left},T={rect.Top},R={rect.Right},B={rect.Bottom}");
            return changed;
        }

        /// <summary>
        /// Read the current cursor position from the OS. Called on demand
        /// (right before we evaluate OSK cursor-precision) so we don't pay
        /// the Win32 round-trip on every controller tick. Updates
        /// <see cref="_cursorX"/>, <see cref="_cursorY"/>, and
        /// <see cref="_cursorPosKnown"/>.
        /// </summary>
        internal static void RefreshCursorPos()
        {
            if (GetCursorPos(out POINT p))
            {
                _cursorX = p.X;
                _cursorY = p.Y;
                _cursorPosKnown = true;
            }
        }

        /// <summary>
        /// Compute the OSK cursor-precision slowdown multiplier for the
        /// current frame. Returns 1.0 (no change) when:
        ///   - the feature is disabled,
        ///   - the OSK isn't visible, or
        ///   - we don't yet know the cursor position.
        /// Otherwise returns <see cref="AppConfig.OskCursorSpeedMultiplier"/>
        /// (e.g. 0.40) if the cursor is currently inside the OSK hit-rect
        /// (with the configured inward padding), or 1.0 if it's outside.
        /// Public for unit testing.
        /// </summary>
        internal static double GetOskSpeedMultiplier()
        {
            if (!_config.EnableOskCursorPrecision) return 1.0;
            if (!_oskVisibleCached) return 1.0;
            // The caller is expected to have refreshed the cursor position
            // already (we don't do it here to keep this method pure for
            // unit testing — and to avoid a per-call GetCursorPos Win32
            // round-trip on the hot path).
            if (!_cursorPosKnown) return 1.0;
            // Degenerate rect — GetWindowRect failed earlier, or the OSK is
            // a 0x0 region. Treat as "not in OSK" so the multiplier stays 1.0.
            if (_oskHitRect.Right <= _oskHitRect.Left || _oskHitRect.Bottom <= _oskHitRect.Top)
                return 1.0;

            int padding = _config.OskCursorEdgePaddingPx;
            if (padding < 0) padding = 0;

            bool inside = IsPointInsidePaddedRect(_cursorX, _cursorY, _oskHitRect, padding);
            return inside ? _config.OskCursorSpeedMultiplier : 1.0;
        }

        /// <summary>
        /// Test-only helper: poke the cached OSK state directly so unit tests
        /// can exercise <see cref="GetOskSpeedMultiplier"/> without spinning
        /// up the real FindWindow / GetCursorPos scan (which is impossible
        /// in headless test runs). Not part of the public API — only
        /// JoyGlide.Tests is allowed to call this.
        /// </summary>
        internal static void SetOskStateForTest(bool visible, RECT rect, int cursorX, int cursorY)
        {
            _oskVisibleCached = visible;
            _oskHitRect = rect;
            _oskHitRectHwnd = visible ? new IntPtr(0x1) : IntPtr.Zero;
            _cursorX = cursorX;
            _cursorY = cursorY;
            _cursorPosKnown = true;
        }

        /// <summary>
        /// Cycle the input method by calling ActivateKeyboardLayout(HKL_NEXT) and then
        /// synthesising Win+Space via keybd_event. Win+Space alone is unreliable while
        /// the OSK is the foreground window because TabTip / TextInputHost intercept
        /// the hotkey before it reaches the shell — so we also flip the keyboard
        /// layout on the calling thread, which always succeeds regardless of the
        /// foreground window.
        ///
        /// This is the ONLY on-screen-keyboard-aware shortcut and the only situation
        /// in which RT does not behave as a mouse right-click (see AGENTS.md §3).
        /// </summary>
        private static void SwitchInputMethod(string source)
        {
            try
            {
                IntPtr prevHkl = InputSimulator.GetKeyboardLayout(0);
                IntPtr nextHkl = InputSimulator.ActivateKeyboardLayout(
                    InputSimulator.HKL_NEXT, InputSimulator.KLF_REPLACELANG);
                Log($"[OskRt] {source}: ActivateKeyboardLayout(HKL_NEXT) 0x{prevHkl.ToInt64():X} -> 0x{nextHkl.ToInt64():X}");

                // Also synthesize Win+Space as a belt-and-braces signal: some Windows
                // builds ignore the per-thread layout change for the OSK's input
                // surface and only react to the hotkey.
                InputSimulator.SendWinSpace();
                Log($"[OskRt] {source}: sent Win+Space");
            }
            catch (Exception ex)
            {
                Log($"[OskRt] {source}: switch input method failed: {ex.Message}");
            }
        }

        private static void ShowTouchKeyboard()
        {
            try
            {
                var uiHostNoLaunch = new UIHostNoLaunch();
                var host = (ITipInvocation)uiHostNoLaunch;
                host.Toggle(GetDesktopWindow());
                Marshal.ReleaseComObject(uiHostNoLaunch);
                Log("[Keyboard] Successfully toggled touch keyboard via ITipInvocation COM interface");
                return;
            }
            catch (Exception ex)
            {
                Log($"[Keyboard] COM ITipInvocation failed: {ex.Message}. Falling back to process launch.");
            }

            _ = Task.Run(LaunchKeyboardFallback);
        }

        private static void LaunchKeyboardFallback()
        {
            try
            {
                if (ForegroundPolicy.IsXboxApp(GetActiveProcessName())) return;
                string tabTipPath = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                    @"microsoft shared\ink\TabTip.exe"
                );

                if (File.Exists(tabTipPath))
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = tabTipPath,
                        UseShellExecute = true
                    });
                }
                else
                {
                    System.Diagnostics.Process.Start("osk.exe");
                }
            }
            catch (Exception ex)
            {
                Log($"[Keyboard] Fallback Process.Start failed: {ex.Message}");
            }
        }
    }
}
