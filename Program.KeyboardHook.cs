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
        // Low-Level Keyboard Hook
        private delegate IntPtr LowLevelKeyboardProcDelegate(int nCode, IntPtr wParam, IntPtr lParam);
        private static LowLevelKeyboardProcDelegate? _keyboardProcDelegate;
        internal static IntPtr _keyboardHook = IntPtr.Zero;

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProcDelegate lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string? lpModuleName);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        private const int WH_KEYBOARD_LL = 13;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;

        // VK codes that map to Library / CC buttons (filled in after first diagnostic run)
        // 0 = not yet identified
        private static uint _libraryVK = 0;
        private static uint _ccVK = 0;

        private static void InstallKeyboardHook()
        {
            _keyboardProcDelegate = KeyboardHookProc;
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            using var module = process.MainModule!;
            _keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardProcDelegate,
                GetModuleHandle(module.ModuleName), 0);
            if (_keyboardHook == IntPtr.Zero)
                Log($"[KeyboardHook] Failed to install hook (error {Marshal.GetLastWin32Error()})");
            else
                Log($"[KeyboardHook] Installed. LibraryVK=0x{_libraryVK:X2} CcVK=0x{_ccVK:X2}");
        }

        private static IntPtr KeyboardHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode < 0) return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);

            var kb = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            int msg = wParam.ToInt32();
            bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
            uint vk = kb.vkCode;

            // G-Helper's Alt+Tab button injects the LEFT Alt with the extended-key flag.
            // A window books that as the right Alt going down and, once the task
            // switcher has the focus, never sees it released; from then on every left
            // Alt leaves that window believing Alt is still held. Swallow the event and
            // send the same key again without the flag. The copy comes back through this
            // hook without the flag and is passed on.
            if (InputSimulator.IsMislabelledLeftModifier(vk, kb.flags))
            {
                LogVerbose($"[KeyboardHook] VK=0x{vk:X2} {(down ? "DOWN" : "UP ")} injected with the extended flag; resent without it");
                InputSimulator.ResendWithoutExtendedFlag((ushort)vk, (ushort)kb.scanCode, !down, kb.dwExtraInfo);
                return (IntPtr)1;
            }

            // --- Diagnostic: log every unusual VK so we can identify the Library/CC buttons ---
            // Special / media / browser / launch keys are 0xA0??xBF and 0xFF
            // Only synthetic keys (scan code 0, see below) are logged by default: the
            // same VK range also covers Shift/Ctrl/Alt and punctuation typed on a
            // physical keyboard, which must not end up in the log. Those are written
            // only when EnableVerboseLogging is on.
            if (vk >= 0xA0 && vk <= 0xBF || vk == 0xFF)
            {
                string line = $"[KeyboardHook] VK=0x{vk:X2}({vk}) Scan=0x{kb.scanCode:X2} {(down ? "DOWN" : "UP ")}";
                if (kb.scanCode == 0) Log(line); else LogVerbose(line);
            }

            // --- Intercept Library / CC once VK codes are known ---
            // Scan code 0x00 identifies synthetic keys injected by the ASUS driver.
            // Real keyboard keys always carry a non-zero scan code, so this check
            // prevents accidentally blocking a physical Alt key press.
            //
            // The ASUS driver sends DOWN+UP as a very short pulse (~13 ms) regardless
            // of how long the user physically holds the button.  Timing logic therefore
            // lives in the HID listener (HandleAsusHidEvent), which correctly receives
            // press/release events for the full hold duration.
            // This hook's sole job is to BLOCK the event so the Windows / ASUS overlay
            // never appears.
            bool isSynthetic = kb.scanCode == 0;
            bool isLibrary = _libraryVK != 0 && vk == _libraryVK && isSynthetic;
            bool isCC = _ccVK != 0 && vk == _ccVK && isSynthetic;

            // Library/CC keyboard events are passed through unchanged so GHelper
            // can process them normally (e.g. Alt+Tab on Library single-tap).
            _ = isLibrary; _ = isCC;

            return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
        }
    }
}
