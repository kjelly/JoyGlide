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
    #region P/Invoke Definitions

    public static class XInputNative
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct XINPUT_GAMEPAD
        {
            public ushort wButtons;
            public byte bLeftTrigger;
            public byte bRightTrigger;
            public short sThumbLX;
            public short sThumbLY;
            public short sThumbRX;
            public short sThumbRY;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct XINPUT_STATE
        {
            public uint dwPacketNumber;
            public XINPUT_GAMEPAD Gamepad;
        }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
        public static extern uint XInputGetState(uint dwUserIndex, out XINPUT_STATE pState);
    }

    public static class InputSimulator
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public uint type;
            public UINPUT u;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct UINPUT
        {
            [FieldOffset(0)]
            public MOUSEINPUT mi;
            [FieldOffset(0)]
            public KEYBDINPUT ki;
            [FieldOffset(0)]
            public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        public const uint INPUT_MOUSE = 0;
        public const uint INPUT_KEYBOARD = 1;
        
        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        
        public const uint MOUSEEVENTF_MOVE = 0x0001;
        public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        public const uint MOUSEEVENTF_LEFTUP = 0x0004;
        public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        public const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        public const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        public const uint MOUSEEVENTF_WHEEL = 0x0800;

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        public static void SendKeyDown(ushort vk, bool isExtended)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0] = new INPUT
            {
                type = INPUT_KEYBOARD,
                u = new UINPUT
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = 0,
                        dwFlags = isExtended ? KEYEVENTF_EXTENDEDKEY : 0,
                        time = 0,
                        dwExtraInfo = UIntPtr.Zero
                    }
                }
            };
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void SendKeyUp(ushort vk, bool isExtended)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0] = new INPUT
            {
                type = INPUT_KEYBOARD,
                u = new UINPUT
                {
                    ki = new KEYBDINPUT
                    {
                        wVk = vk,
                        wScan = 0,
                        dwFlags = KEYEVENTF_KEYUP | (isExtended ? KEYEVENTF_EXTENDEDKEY : 0),
                        time = 0,
                        dwExtraInfo = UIntPtr.Zero
                    }
                }
            };
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void MoveMouse(int deltaX, int deltaY)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0] = new INPUT
            {
                type = INPUT_MOUSE,
                u = new UINPUT
                {
                    mi = new MOUSEINPUT
                    {
                        dx = deltaX,
                        dy = deltaY,
                        mouseData = 0,
                        dwFlags = MOUSEEVENTF_MOVE,
                        time = 0,
                        dwExtraInfo = UIntPtr.Zero
                    }
                }
            };
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void SendMouseButton(uint mouseFlags)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0] = new INPUT
            {
                type = INPUT_MOUSE,
                u = new UINPUT
                {
                    mi = new MOUSEINPUT
                    {
                        dx = 0,
                        dy = 0,
                        mouseData = 0,
                        dwFlags = mouseFlags,
                        time = 0,
                        dwExtraInfo = UIntPtr.Zero
                    }
                }
            };
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        public static void SendMouseScroll(int scrollAmount)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0] = new INPUT
            {
                type = INPUT_MOUSE,
                u = new UINPUT
                {
                    mi = new MOUSEINPUT
                    {
                        dx = 0,
                        dy = 0,
                        mouseData = unchecked((uint)scrollAmount),
                        dwFlags = MOUSEEVENTF_WHEEL,
                        time = 0,
                        dwExtraInfo = UIntPtr.Zero
                    }
                }
            };
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        public const uint MOUSEEVENTF_HWHEEL = 0x1000;
        public static void SendMouseScrollH(int scrollAmount)
        {
            INPUT[] inputs = new INPUT[1];
            inputs[0] = new INPUT { type = INPUT_MOUSE, u = new UINPUT { mi = new MOUSEINPUT {
                mouseData = unchecked((uint)scrollAmount), dwFlags = MOUSEEVENTF_HWHEEL,
                dwExtraInfo = UIntPtr.Zero } } };
            SendInput(1, inputs, Marshal.SizeOf(typeof(INPUT)));
        }
    }

    [ComImport, Guid("4ce576fa-83dc-4F88-951c-9d0782b4e376")]
    public class UIHostNoLaunch
    {
    }

    [ComImport, Guid("37c994e7-432b-4834-a2f7-dce1f13b834b")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface ITipInvocation
    {
        void Toggle(IntPtr hwnd);
    }

    #endregion

    #region Configuration Data Models

    public enum Direction
    {
        None,
        Up,
        Down,
        Left,
        Right
    }

    public enum HelperMode
    {
        Mouse,
        Gamepad,
        Auto
    }

    public class KeyMapping
    {
        public ushort VirtualKey { get; set; }
        public bool IsExtended { get; set; }
        public string Label { get; set; } = "";
    }

    public class ButtonAction
    {
        public string Action { get; set; } = "None"; // KeyPress, ComboPress, MouseLeftClick, MouseRightClick, MouseMiddleClick, MouseScrollDown, MouseScrollUp, ShowOSK, RunProcess, None
        
        // Human-readable key names in JSON config
        [JsonConverter(typeof(StringOrIntConverter))]
        public string VirtualKey { get; set; } = "";

        [JsonConverter(typeof(StringOrIntListConverter))]
        public List<string> VirtualKeys { get; set; } = new();
        
        public bool IsExtended { get; set; }
        public bool Turbo { get; set; } = false; // Key repeat enabled
        public string Label { get; set; } = "";
        
        // Executable running support
        public string Path { get; set; } = "";
        public string Arguments { get; set; } = "";

        // Optional action triggered when this button is double-tapped (< 400 ms between presses).
        // If null, double-tap behaves the same as single press.
        public ButtonAction? DoubleTapAction { get; set; } = null;

        // Runtime parsed values (ignored during JSON serialization)
        [JsonIgnore]
        public ushort ParsedVirtualKey { get; set; }

        [JsonIgnore]
        public List<ushort> ParsedVirtualKeys { get; set; } = new();
    }

    public class StringOrIntConverter : JsonConverter<string>
    {
        public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number)
            {
                return reader.GetInt32().ToString();
            }
            if (reader.TokenType == JsonTokenType.String)
            {
                return reader.GetString() ?? "";
            }
            return "";
        }

        public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value);
        }
    }

    public class StringOrIntListConverter : JsonConverter<List<string>>
    {
        public override List<string> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var list = new List<string>();
            if (reader.TokenType == JsonTokenType.StartArray)
            {
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    if (reader.TokenType == JsonTokenType.Number)
                    {
                        list.Add(reader.GetInt32().ToString());
                    }
                    else if (reader.TokenType == JsonTokenType.String)
                    {
                        list.Add(reader.GetString() ?? "");
                    }
                }
            }
            else if (reader.TokenType == JsonTokenType.Number)
            {
                list.Add(reader.GetInt32().ToString());
            }
            else if (reader.TokenType == JsonTokenType.String)
            {
                list.Add(reader.GetString() ?? "");
            }
            return list;
        }

        public override void Write(Utf8JsonWriter writer, List<string> value, JsonSerializerOptions options)
        {
            writer.WriteStartArray();
            foreach (var item in value)
            {
                writer.WriteStringValue(item);
            }
            writer.WriteEndArray();
        }
    }

    public class GameModeComboMapping
    {
        public List<string> TriggerButtons { get; set; } = new();
        public ButtonAction Action { get; set; } = new ButtonAction();

        [JsonIgnore]
        public ushort ParsedTriggerMask { get; set; }
    }

    public class AppConfig
    {
        public int Deadzone { get; set; } = 8000;
        // Trigger analog zones: LT/RT light press fires between Light and Hard thresholds,
        // LT_Hard/RT_Hard fires above Hard threshold. Both are exclusive.
        public byte TriggerLightThreshold { get; set; } = 30;
        public byte TriggerHardThreshold  { get; set; } = 180;
        public double StartAngleThresholdDegrees { get; set; } = 25.0; // Narrow start angle to prevent accidental trigger
        public double KeepAngleThresholdDegrees { get; set; } = 65.0;  // Wide keep angle to prevent accidental release
        public int RepeatDelayMs { get; set; } = 400;
        public int RepeatIntervalMs { get; set; } = 50;
        public double MouseSpeed { get; set; } = 20.0;
        // Exponent for the stick-to-speed curve.
        // 1.0 = linear, 2.0 = quadratic (default), 3.0 = cubic (larger = slower at small deflections, faster at full push)
        public double MouseSpeedExponent { get; set; } = 2.5;
        public double PrecisionMouseMultiplier { get; set; } = 0.3;
        public Dictionary<string, double> AppSpecificMouseSpeed { get; set; } = new();

        // Stick drift calibration offsets
        public int RStickDriftOffsetX { get; set; } = 0;
        public int RStickDriftOffsetY { get; set; } = 0;
        public int LStickDriftOffsetX { get; set; } = 0;
        public int LStickDriftOffsetY { get; set; } = 0;

        // Modular mapping toggles
        public bool EnableLeftStickMapping { get; set; } = true;   // Snap locking Left Stick to Arrows
        public bool EnableRightStickMouse { get; set; } = true;    // Map Right Stick to Mouse Cursor (enabled for Joyxoff migration)
        public bool EnableButtonMappings { get; set; } = true;     // Map buttons to mouse clicks (enabled for Joyxoff migration)

        public bool AutoSuspendWithGHelper { get; set; } = true;  // Set true to cooperate with GHelper
        public bool EnableStartBackToggle { get; set; } = true;    // Press Start+Back to toggle active/inactive mapping
        public string KeyMode { get; set; } = "ArrowKeys";        // ArrowKeys, WASD, Custom
        
        public string BaseMode { get; set; } = "Auto";             // Mouse, Gamepad, Auto
        public bool ControlHardwareMode { get; set; } = true;
        public List<string> FullscreenWhitelist { get; set; } = new() { "chrome", "firefox" };
        public Dictionary<string, string> AppSpecificModes { get; set; } = new();

        public Dictionary<string, ButtonAction> ButtonMappings { get; set; } = new();
        public Dictionary<string, Dictionary<string, ButtonAction>> AppSpecificMappings { get; set; } = new();

        // Layer 2 mappings — active while LT (scroll/precision) is held.
        // Only A/B/X/Y and DPad are eligible; unset buttons fall back to normal mappings.
        public Dictionary<string, ButtonAction> Layer2Mappings { get; set; } = new();
        public Dictionary<string, Dictionary<string, ButtonAction>> AppSpecificLayer2Mappings { get; set; } = new();

        // Quick action overlay (shown when LB / ShowQuickActions button fires)
        public List<ButtonAction> QuickActions { get; set; } = new();
        public Dictionary<string, List<ButtonAction>> AppSpecificQuickActions { get; set; } = new();

        // VK codes for Library / Command Center buttons (decimal).
        // Set to 0 to leave in diagnostic-only mode (look for [KeyboardHook] lines in helper_log.txt).
        public uint LibraryButtonVK { get; set; } = 0;
        public uint CommandCenterButtonVK { get; set; } = 0;

        // Custom physical button actions for Library & Command Center
        // Long press fires after holding 800 ms. Set Action = "None" to leave the original ASUS driver behaviour untouched.
        public ButtonAction LongPressLibraryAction { get; set; } = new() { Action = "ShowOSK", Label = "Virtual Keyboard" };
        public ButtonAction LongPressControlCenterAction { get; set; } = new() { Action = "None" };

        public List<GameModeComboMapping> GameModeMappings { get; set; } = new();

        [JsonIgnore]
        public Dictionary<Direction, KeyMapping> ActiveKeys { get; set; } = new();
    }

    #endregion

    class Program
    {
        public const string ConfigFileName = "config.json";
        private static readonly string ConfigFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ConfigFileName);
        private static AppConfig _config = new AppConfig();
        
        // Snapping state (Left Stick)
        private static Direction _currentDir = Direction.None;
        private static DateTime _lastEventTime = DateTime.MinValue;
        private static bool _isRepeating = false;
        
        private static bool _running = true;
        private static bool _mappingActive = true; 
        private static HelperMode _baseMode = HelperMode.Auto;
        private static HelperMode _lastResolvedMode = HelperMode.Auto;
        private static string _lastActiveProcess = "";
        
        private static bool _manualSuspend = false;

        // Hotkey trigger variables
        private static int _hotkeyHoldTicks = 0;
        private static bool _hotkeyTriggered = false;

        // Button tracking
        private static readonly Dictionary<string, bool> _prevButtonStates = new();
        
        // Track which mapping was resolved on press to release it safely
        private static readonly Dictionary<string, ButtonAction> _activeButtonMappings = new();

        // Track last release time per button for double-tap detection
        private static readonly Dictionary<string, DateTime> _buttonLastReleaseTime = new();

        // Button repeating (Turbo / Scroll repeat)
        private static string? _repeatingButtonName = null;
        private static DateTime _buttonLastEventTime = DateTime.MinValue;
        private static bool _buttonIsRepeating = false;

        // UI Synchronization
        private static SynchronizationContext? _uiSyncContext;
        private static TrayApplicationContext? _trayContext;
        private static Thread? _pollingThread;
        private static System.Management.ManagementEventWatcher? _wmiWatcher;

        private static DateTime _lastOskLogTime = DateTime.MinValue;
        private static bool _lastLoggedOskState = false;
        private static bool _keyboardOverrideActive = false;
        private static byte _modeBeforeKeyboardOverride = 3;

        // Precision Mouse Mode
        private static bool _precisionMouseActive = false;
        private static bool _layer2Active         = false;

        private static readonly HashSet<string> _layer2Eligible = new()
        {
            "A", "B", "X", "Y",
            "DPadUp", "DPadDown", "DPadLeft", "DPadRight",
            "DPadLeftUp", "DPadLeftDown", "DPadRightUp", "DPadRightDown"
        };

        // Right Stick Scroll Mode
        private static bool _scrollModeActive = false;
        private static DateTime _scrollLastTime = DateTime.MinValue;

        // Stick calibration
        private static volatile bool _calibrating = false;
        private static int  _calibrateCount  = 0;
        private static long _calibrateSumRX = 0, _calibrateSumRY = 0;
        private static long _calibrateSumLX = 0, _calibrateSumLY = 0;

        // Quick Action Overlay state
        private static QuickActionOverlay? _quickActionOverlay;
        private static volatile bool _quickActionOverlayVisible = false;
        private static bool _ovPrevUp, _ovPrevDown, _ovPrevA, _ovPrevB;

        private static readonly object _logLock = new object();
        private static void Log(string message)
        {
            string formatted = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}";
            Console.WriteLine(formatted);
            try
            {
                lock (_logLock)
                {
                    File.AppendAllText("helper_log.txt", formatted + Environment.NewLine);
                }
            }
            catch { }
        }

        // Low-Level Keyboard Hook
        private delegate IntPtr LowLevelKeyboardProcDelegate(int nCode, IntPtr wParam, IntPtr lParam);
        private static LowLevelKeyboardProcDelegate? _keyboardProcDelegate;
        private static IntPtr _keyboardHook = IntPtr.Zero;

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
        private const int WM_KEYDOWN    = 0x0100;
        private const int WM_KEYUP      = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP   = 0x0105;

        // VK codes that map to Library / CC buttons (filled in after first diagnostic run)
        // 0 = not yet identified
        private static uint _libraryVK = 0;
        private static uint _ccVK      = 0;



        private static void InstallKeyboardHook()
        {
            _keyboardProcDelegate = KeyboardHookProc;
            using var process = System.Diagnostics.Process.GetCurrentProcess();
            using var module   = process.MainModule!;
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

            var kb    = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            int msg   = wParam.ToInt32();
            bool down = msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN;
            uint vk   = kb.vkCode;

            // --- Diagnostic: log every unusual VK so we can identify the Library/CC buttons ---
            // Special / media / browser / launch keys are 0xA0–0xBF and 0xFF
            if (vk >= 0xA0 && vk <= 0xBF || vk == 0xFF)
            {
                Log($"[KeyboardHook] VK=0x{vk:X2}({vk}) Scan=0x{kb.scanCode:X2} {(down ? "DOWN" : "UP ")}");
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
            bool isCC      = _ccVK      != 0 && vk == _ccVK      && isSynthetic;

            // Library/CC keyboard events are passed through unchanged so GHelper
            // can process them normally (e.g. Alt+Tab on Library single-tap).
            _ = isLibrary; _ = isCC;

            return CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetDesktopWindow();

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

        private static bool IsForegroundWindowFullscreen()
        {
            IntPtr hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return false;

            string procName = GetActiveProcessName().ToLower();
            if (procName == "explorer" || procName == "shellexperiencehost" || procName == "searchhost") return false;

            // Exception list: specified apps in FullscreenWhitelist
            if (_config.FullscreenWhitelist != null)
            {
                foreach (var app in _config.FullscreenWhitelist)
                {
                    if (procName.Equals(app.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        return false;
                    }
                }
            }

            // Exception list: any program configured with custom profiles
            if (_config.AppSpecificMappings.ContainsKey(procName) || _config.AppSpecificModes.ContainsKey(procName)) return false;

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

        private static readonly Dictionary<string, ushort> XInputButtons = new()
        {
            { "DPadUp", 0x0001 },
            { "DPadDown", 0x0002 },
            { "DPadLeft", 0x0004 },
            { "DPadRight", 0x0008 },
            { "Start", 0x0010 },
            { "Back", 0x0020 },
            { "LStickClick", 0x0040 },
            { "RStickClick", 0x0080 },
            { "LB", 0x0100 },
            { "RB", 0x0200 },
            { "A", 0x1000 },
            { "B", 0x2000 },
            { "X", 0x4000 },
            { "Y", 0x8000 }
        };

        // GHelper status tracking
        private static int _ghelperConfigMode = 3;   // Configured: 1 = Gamepad, 2 = Auto, 3 = Desktop
        private static int _ghelperPhysicalMode = 3; // Actual: 1 = Gamepad, 3 = Desktop

        static Program()
        {
            // Initialize button states
            foreach (var key in XInputButtons.Keys) _prevButtonStates[key] = false;
            _prevButtonStates["LT"]      = false;
            _prevButtonStates["LT_Hard"] = false;
            _prevButtonStates["RT"]      = false;
            _prevButtonStates["RT_Hard"] = false;
            // Diagonal DPad combinations
            _prevButtonStates["DPadLeftUp"]    = false;
            _prevButtonStates["DPadLeftDown"]  = false;
            _prevButtonStates["DPadRightUp"]   = false;
            _prevButtonStates["DPadRightDown"] = false;
        }

        [STAThread]
        static void Main()
        {
            // Avoid duplicate execution by terminating existing instances
            try
            {
                var current = System.Diagnostics.Process.GetCurrentProcess();
                var instances = System.Diagnostics.Process.GetProcessesByName(current.ProcessName);
                foreach (var instance in instances)
                {
                    if (instance.Id != current.Id)
                    {
                        try
                        {
                            instance.Kill();
                            instance.WaitForExit(2000); // Wait up to 2 seconds for it to shut down
                        }
                        catch { }
                    }
                }
            }
            catch { }

            Log("JoyGlide starting up...");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Install WinForms sync context so background threads can Post to UI
            // (must be done before TrayApplicationContext captures SynchronizationContext.Current)
            var winFormsSyncCtx = new System.Windows.Forms.WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(winFormsSyncCtx);
            _uiSyncContext = winFormsSyncCtx;

            // Load Configuration
            LoadConfiguration();
            Log("Configuration loaded successfully.");

            // Setup WMI event subscription for ASUS ACPI keys
            SetupAsusWmiEvents();

            // Setup process-wide exit hooks to release keys on shutdown
            AppDomain.CurrentDomain.ProcessExit += (sender, e) => Shutdown();

            // Install low-level keyboard hook (must be on the STA/UI thread)
            InstallKeyboardHook();

            // Start the background controller polling loop
            _pollingThread = new Thread(PollControllerLoop);
            _pollingThread.IsBackground = true;
            _pollingThread.Start();
            Log("Controller polling thread started.");

            // Start the background HID listener thread
            _hidListenerThread = new Thread(ListenAsusHidLoop);
            _hidListenerThread.IsBackground = true;
            _hidListenerThread.Start();
            Log("ASUS HID listener thread started.");

            // Run Windows Forms Application Context for System Tray
            var context = new TrayApplicationContext();
            Application.Run(context);
        }

        private static void Shutdown()
        {
            if (!_running) return;
            _running = false;

            if (_keyboardHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_keyboardHook);
                _keyboardHook = IntPtr.Zero;
            }

            if (_wmiWatcher != null)
            {
                try
                {
                    _wmiWatcher.Stop();
                    _wmiWatcher.Dispose();
                }
                catch { }
            }

            // Release active keys and buttons
            TransitionTo(Direction.None);
            ReleaseAllButtons();
        }

        private static void PollControllerLoop()
        {
            try
            {
                uint controllerIndex = 99;
                DateTime lastConfigWriteTime = File.Exists(ConfigFilePath) ? File.GetLastWriteTime(ConfigFilePath) : DateTime.MinValue;
                DateTime lastGHelperCheck = DateTime.MinValue;

                // Handled dynamically on keyboard show/hide to avoid GHelper conflicts

            while (_running)
            {
                // 1. Check if config file was modified externally
                if (File.Exists(ConfigFilePath))
                {
                    var writeTime = File.GetLastWriteTime(ConfigFilePath);
                    if (writeTime > lastConfigWriteTime)
                    {
                        LoadConfiguration();
                        lastConfigWriteTime = writeTime;
                        // Notify UI thread to update tray icon status
                        _uiSyncContext?.Post(o => _trayContext?.UpdateTrayUI(), null);
                    }
                }

                // 2. Poll GHelper mode and state (every 200ms)
                if ((DateTime.UtcNow - lastGHelperCheck).TotalMilliseconds >= 200)
                {
                    UpdateGHelperStatus();
                    lastGHelperCheck = DateTime.UtcNow;
                }

                // 3. Read Controller State
                XInputNative.XINPUT_STATE state = default;
                bool connected = false;

                if (controllerIndex == 99)
                {
                    for (uint i = 0; i < 4; i++)
                    {
                        if (XInputNative.XInputGetState(i, out state) == 0)
                        {
                            controllerIndex = i;
                            connected = true;
                            break;
                        }
                    }
                }
                else
                {
                    connected = (XInputNative.XInputGetState(controllerIndex, out state) == 0);
                    if (!connected)
                    {
                        controllerIndex = 99; // Reset search
                    }
                }


                // 4. Check Physical Hotkey Toggle (Start + Back held for 800ms) to toggle key mapping status
                if (connected && _config.EnableStartBackToggle)
                {
                    bool startPressed = (state.Gamepad.wButtons & 0x0010) != 0;
                    bool backPressed = (state.Gamepad.wButtons & 0x0020) != 0;

                    if (startPressed && backPressed)
                    {
                        _hotkeyHoldTicks++;
                        if (_hotkeyHoldTicks >= 80 && !_hotkeyTriggered) // 800ms (at 10ms poll)
                        {
                            _manualSuspend = !_manualSuspend;
                            _hotkeyTriggered = true;
                            
                            // Safe reset
                            TransitionTo(Direction.None);
                            ReleaseAllButtons();
                            
                            // Sound beep feedback
                            try
                            {
                                Console.Beep(_manualSuspend ? 800 : 1200, 250);
                            }
                            catch { }
                            
                            // Tell UI thread to update tray icon
                            _uiSyncContext?.Post(o => _trayContext?.UpdateTrayUI(), null);
                        }
                    }
                    else
                    {
                        _hotkeyHoldTicks = 0;
                        _hotkeyTriggered = false;
                    }
                }

                // Calibration sampling
                if (connected && _calibrating)
                {
                    _calibrateSumRX += state.Gamepad.sThumbRX;
                    _calibrateSumRY += state.Gamepad.sThumbRY;
                    _calibrateSumLX += state.Gamepad.sThumbLX;
                    _calibrateSumLY += state.Gamepad.sThumbLY;
                    _calibrateCount++;
                }

                // 5. Update Snapping State & Send Keyboard/Mouse Inputs
                if (connected)
                {
                    bool prevMappingActive = _mappingActive;
                    HelperMode prevLastResolvedMode = _lastResolvedMode;
                    string prevActiveProcess = _lastActiveProcess;
                    
                    string activeProcess = GetActiveProcessName().ToLower();
                    _lastActiveProcess = activeProcess;
                    
                    HelperMode resolvedMode = _baseMode;
                    bool isOskVisible = IsTouchKeyboardVisible();
                    if (isOskVisible)
                    {
                        resolvedMode = HelperMode.Gamepad;
                        _lastActiveProcess = "tabtip (osk)";
                    }
                    else if (!string.IsNullOrEmpty(activeProcess) && _config.AppSpecificModes.TryGetValue(activeProcess, out var appModeStr))
                    {
                        if (Enum.TryParse<HelperMode>(appModeStr, true, out var appMode))
                        {
                            resolvedMode = appMode;
                        }
                    }
                    _lastResolvedMode = resolvedMode;

                    // Evaluate actual state of mapping
                    if (_manualSuspend)
                    {
                        _mappingActive = false;
                    }
                    else if (resolvedMode == HelperMode.Gamepad)
                    {
                        _mappingActive = false;
                    }
                    else
                    {
                        // Decide whether to send keyboard/mouse signals or directly send gamepad signals
                        // based on GHelper's auto mode logic and fullscreen detection.
                        bool isGame = IsForegroundWindowFullscreen();
                        bool shouldSuspend = isGame;

                        if (_config.AutoSuspendWithGHelper)
                        {
                            // If GHelper is in Auto Mode, coordinate with GHelper's decision (Gamepad mode = game)
                            if (_ghelperConfigMode == 2 && _ghelperPhysicalMode == 1)
                            {
                                shouldSuspend = true;
                            }
                        }

                        if (shouldSuspend)
                        {
                            _mappingActive = false; // Directly send gamepad signals
                        }
                        else
                        {
                            _mappingActive = true; // Send corresponding keyboard/mouse signals
                        }
                    }

                    // If active state, process, or resolved mode changed, notify UI thread to redraw tray icon
                    if (_mappingActive != prevMappingActive || _lastResolvedMode != prevLastResolvedMode || activeProcess != prevActiveProcess)
                    {
                        Log($"[PollLoop] State changed: MappingActive={prevMappingActive}->{_mappingActive}, ResolvedMode={prevLastResolvedMode}->{_lastResolvedMode}, ActiveProcess='{prevActiveProcess}'->'{activeProcess}' (OskVisible={isOskVisible})");

                        _uiSyncContext?.Post(o => _trayContext?.UpdateTrayUI(), null);

                        // Transitioning INTO inactive (game/suspended): clear all mode state so
                        // no residual effects carry over into the game.
                        if (prevMappingActive && !_mappingActive)
                        {
                            _layer2Active         = false;
                            _precisionMouseActive = false;
                            _scrollModeActive     = false;
                            _scrollLastTime       = DateTime.MinValue;
                            // Close the quick-action overlay if it happens to be open
                            _uiSyncContext?.Post(_ => _quickActionOverlay?.Close(), null);
                        }
                    }

                    bool isGamepadOverrideApp = false;
                    if (!string.IsNullOrEmpty(activeProcess) && _config.AppSpecificModes.TryGetValue(activeProcess, out var overrideModeStr))
                    {
                        if (overrideModeStr.Equals("Gamepad", StringComparison.OrdinalIgnoreCase))
                        {
                            isGamepadOverrideApp = true;
                        }
                    }
                    bool keyboardOverrideTriggered = isOskVisible || isGamepadOverrideApp;

                    if (_config.ControlHardwareMode)
                    {
                        if (keyboardOverrideTriggered)
                        {
                            if (!_keyboardOverrideActive)
                            {
                                _keyboardOverrideActive = true;
                                _modeBeforeKeyboardOverride = _ghelperPhysicalMode == 1 ? (byte)1 : (byte)3;
                                
                                // Only send HID write if controller is not already in Gamepad Mode (1)
                                if (_ghelperPhysicalMode != 1)
                                {
                                    Log($"[PollLoop] Keyboard or override app became active (Osk={isOskVisible}, App={activeProcess}). Overriding hardware mode from {_ghelperPhysicalMode} to Gamepad (1). Mode to restore later: {_modeBeforeKeyboardOverride}");
                                    AsusHardwareController.SetMode(1);
                                }
                                else
                                {
                                    Log($"[PollLoop] Keyboard active, but controller is already in Gamepad Mode (1). Skipping redundant HID write.");
                                }
                            }
                        }
                        else
                        {
                            if (_keyboardOverrideActive)
                            {
                                _keyboardOverrideActive = false;
                                Log("[PollLoop] Keyboard or override app closed. Keeping controller in Gamepad Mode (1) per user request.");
                            }
                        }
                    }

                    // Process Game Mode Combination Mappings (Always processed to ensure release is caught)
                    ProcessGameModeCombos(state.Gamepad.wButtons);

                    if (_mappingActive)
                    {
                        // Process Left Stick -> Key Snapping
                        if (_config.EnableLeftStickMapping)
                        {
                            ProcessLeftStickInput(state.Gamepad.sThumbLX, state.Gamepad.sThumbLY);
                        }
                        else
                        {
                            TransitionTo(Direction.None);
                        }

                        // Process Right Stick -> Mouse movement
                        if (_config.EnableRightStickMouse)
                        {
                            ProcessRightStickInput(state.Gamepad.sThumbRX, state.Gamepad.sThumbRY);
                        }

                        // Process Buttons mapping
                        if (_config.EnableButtonMappings)
                        {
                            ProcessButtons(state.Gamepad.wButtons, state.Gamepad.bLeftTrigger, state.Gamepad.bRightTrigger, state.Gamepad.sThumbLY);
                            
                            // Handle repeating buttons
                            if (_repeatingButtonName != null)
                            {
                                if (_activeButtonMappings.TryGetValue(_repeatingButtonName, out var mapping))
                                {
                                    double elapsed = (DateTime.UtcNow - _buttonLastEventTime).TotalMilliseconds;
                                    if (!_buttonIsRepeating)
                                    {
                                        if (elapsed >= _config.RepeatDelayMs)
                                        {
                                            ExecuteButtonAction(mapping, true);
                                            _buttonLastEventTime = DateTime.UtcNow;
                                            _buttonIsRepeating = true;
                                        }
                                    }
                                    else
                                    {
                                        if (elapsed >= _config.RepeatIntervalMs)
                                        {
                                            ExecuteButtonAction(mapping, true);
                                            _buttonLastEventTime = DateTime.UtcNow;
                                        }
                                    }
                                }
                            }
                        }
                        else
                        {
                            ReleaseAllButtons();
                        }
                    }
                    else
                    {
                        TransitionTo(Direction.None);
                        ReleaseAllButtons();
                    }
                }
                else
                {
                    TransitionTo(Direction.None);
                    ReleaseAllButtons();
                }

                // Always-on button processing: runs regardless of _mappingActive or GHelper mode.
                // Any button mapped to ShowQuickActions fires even in Gamepad/suspended mode.
                if (connected)
                {
                    foreach (var kvp in _config.ButtonMappings)
                    {
                        if (!kvp.Value.Action.Equals("ShowQuickActions", StringComparison.OrdinalIgnoreCase))
                            continue;
                        if (!XInputButtons.TryGetValue(kvp.Key, out ushort mask)) continue;

                        bool nowPressed = (state.Gamepad.wButtons & mask) != 0;
                        string alwaysKey = kvp.Key + "_always";
                        _prevButtonStates.TryGetValue(alwaysKey, out bool wasPressed);

                        if (nowPressed != wasPressed)
                            Log($"[AlwaysOn] {kvp.Key} pressed={nowPressed} mappingActive={_mappingActive}");
                        if (nowPressed && !wasPressed && !_mappingActive)
                        {
                            // Suppress in game context: GHelper auto-mode switched to Gamepad (= game running)
                            // or fullscreen app detected. Only show overlay in desktop/suspended contexts.
                            bool isGameContext = (_ghelperConfigMode == 2 && _ghelperPhysicalMode == 1)
                                                 || IsForegroundWindowFullscreen();
                            if (!isGameContext)
                                ShowQuickActionOverlay();
                        }
                        _prevButtonStates[alwaysKey] = nowPressed;
                    }
                }

                // Slow down polling if disconnected or inactive to preserve battery
                // Use 50ms (not 200ms) so always-on buttons stay responsive even in Gamepad mode
                Thread.Sleep((connected && _mappingActive) ? 10 : 50);
            }
            }
            catch (Exception ex)
            {
                Log($"FATAL exception in PollControllerLoop: {ex}");
            }
        }

        #region Active Window Detection

        private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags, StringBuilder lpExeName, ref int lpdwSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        private static string GetActiveProcessName()
        {
            try
            {
                IntPtr hwnd = GetForegroundWindow();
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
                            string fullPath = buffer.ToString();
                            return Path.GetFileNameWithoutExtension(fullPath).ToLower();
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
                    return process.ProcessName; // e.g. "chrome", "firefox", "cmd"
                }
            }
            catch
            {
                return "";
            }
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
            bool logThisTick = (DateTime.UtcNow - _lastOskLogTime).TotalMilliseconds >= 2000;
            try
            {
                if (logThisTick)
                {
                    _lastOskLogTime = DateTime.UtcNow;
                }

                // 1. Check legacy/TabTip main window
                IntPtr hwndTip = FindWindow("IPTip_Main_Window", null);
                if (hwndTip != IntPtr.Zero)
                {
                    bool isVis = IsWindowReallyVisible(hwndTip, "IPTip_Main_Window", logThisTick);
                    if (isVis)
                    {
                        if (!_lastLoggedOskState)
                        {
                            Log("[KeyboardDetect] Touch Keyboard (legacy) became visible");
                            _lastLoggedOskState = true;
                        }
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
                        if (IsTextInputHostWindow(child))
                        {
                            bool isVis = IsWindowReallyVisible(child, "Microsoft Text Input Application (child of ApplicationFrameWindow)", logThisTick);
                            if (isVis)
                            {
                                if (!_lastLoggedOskState)
                                {
                                    Log("[KeyboardDetect] Touch Keyboard (UWP child) became visible");
                                    _lastLoggedOskState = true;
                                }
                                return true;
                            }
                        }
                    }
                }

                // 3. Check if it's a top-level Windows.UI.Core.CoreWindow directly
                IntPtr hwndDirect = IntPtr.Zero;
                while ((hwndDirect = FindWindowEx(IntPtr.Zero, hwndDirect, "Windows.UI.Core.CoreWindow", null)) != IntPtr.Zero)
                {
                    if (IsTextInputHostWindow(hwndDirect))
                    {
                        bool isVis = IsWindowReallyVisible(hwndDirect, "Microsoft Text Input Application (Direct)", logThisTick);
                        if (isVis)
                        {
                            if (!_lastLoggedOskState)
                            {
                                Log("[KeyboardDetect] Touch Keyboard (UWP direct) became visible");
                                _lastLoggedOskState = true;
                            }
                            return true;
                        }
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

        private static ButtonAction? GetActiveMapping(string btnName)
        {
            string activeProcess = GetActiveProcessName().ToLower();

            // --- Layer 2 lookup (only when LT held and button is eligible) ---
            if (_layer2Active && _layer2Eligible.Contains(btnName))
            {
                // 1. App-specific Layer 2
                if (!string.IsNullOrEmpty(activeProcess) &&
                    _config.AppSpecificLayer2Mappings.TryGetValue(activeProcess, out var appL2) &&
                    appL2.TryGetValue(btnName, out var appL2Mapping))
                    return appL2Mapping;

                // 2. Global Layer 2
                if (_config.Layer2Mappings.TryGetValue(btnName, out var l2Mapping))
                    return l2Mapping;

                // 3. No Layer 2 defined → fall through to normal lookup below
            }

            // --- Normal lookup ---
            // App-specific mapping
            if (!string.IsNullOrEmpty(activeProcess) &&
                _config.AppSpecificMappings.TryGetValue(activeProcess, out var appMappings) &&
                appMappings.TryGetValue(btnName, out var appMapping))
                return appMapping;

            // Global default mapping
            if (_config.ButtonMappings.TryGetValue(btnName, out var defaultMapping))
                return defaultMapping;

            return null;
        }

        #endregion

        #region ASUS Hardware Controller Control

        public static class AsusHardwareController
        {
            private const int ASUS_VID = 0x0B05;
            private const byte INPUT_REPORT_ID = 0x5A;
            private static readonly int[] GamepadPIDs = { 0x1ABE, 0x1B4C }; // Original Ally and Ally X

            public static void SetMode(byte mode)
            {
                try
                {
                    Log($"[HardwareController] Attempting to set hardware mode to: {mode} (1=Gamepad, 3=Desktop)");
                    var devices = DeviceList.Local.GetHidDevices(ASUS_VID);
                    int count = 0;
                    foreach (var device in devices)
                    {
                        if (Array.IndexOf(GamepadPIDs, device.ProductID) >= 0)
                        {
                            count++;
                            int featLen = 0;
                            try { featLen = device.GetMaxFeatureReportLength(); } catch { }
                            Log($"[HardwareController] Found ASUS device PID: 0x{device.ProductID:X4}, MaxFeatureReportLen: {featLen}");
                            if (featLen <= 0) continue;

                            bool hasReport = false;
                            try
                            {
                                hasReport = device.GetReportDescriptor().TryGetReport(ReportType.Feature, INPUT_REPORT_ID, out _);
                            }
                            catch (Exception ex)
                            {
                                Log($"[HardwareController] Error checking report descriptor: {ex.Message}");
                            }

                            Log($"[HardwareController] Has feature report ID 0x5A: {hasReport}");

                            if (hasReport)
                            {
                                using (var stream = device.Open())
                                {
                                    byte[] payload = new byte[featLen];
                                    payload[0] = INPUT_REPORT_ID;
                                    payload[1] = 0xD1;
                                    payload[2] = 0x01;
                                    payload[3] = 0x01;
                                    payload[4] = mode; // 1 = Gamepad, 3 = Desktop (Mouse)
                                    
                                    stream.SetFeature(payload);
                                    Log($"[HardwareController] Successfully sent feature report to set mode to {mode}");
                                }
                            }
                        }
                    }
                    if (count == 0)
                    {
                        Log("[HardwareController] No matching ASUS PID (0x1ABE or 0x1B4C) devices found!");
                    }
                }
                catch (Exception ex)
                {
                    Log($"[HardwareController] Exception setting mode: {ex.ToString()}");
                }
            }
        }

        #endregion

        #region Key Parsing Engine (Human-Readable Key Names Support)

        private static ushort ParseKeyName(string keyName)
        {
            if (string.IsNullOrWhiteSpace(keyName)) return 0;
            
            // Normalize key name strings
            string normalized = keyName.Trim().ToLower();
            
            switch (normalized)
            {
                case "ctrl":
                case "control":
                    return (ushort)Keys.ControlKey;
                case "lctrl":
                case "leftctrl":
                    return (ushort)Keys.LControlKey;
                case "rctrl":
                case "rightctrl":
                    return (ushort)Keys.RControlKey;
                case "esc":
                case "escape":
                    return (ushort)Keys.Escape;
                case "enter":
                case "return":
                    return (ushort)Keys.Enter;
                case "space":
                case "空格":
                    return (ushort)Keys.Space;
                case "backspace":
                case "back":
                    return (ushort)Keys.Back;
                case "left":
                case "leftarrow":
                    return (ushort)Keys.Left;
                case "right":
                case "rightarrow":
                    return (ushort)Keys.Right;
                case "up":
                case "uparrow":
                    return (ushort)Keys.Up;
                case "down":
                case "downarrow":
                    return (ushort)Keys.Down;
                case "alt":
                case "menu":
                    return (ushort)Keys.Menu;
                case "lalt":
                    return (ushort)Keys.LMenu;
                case "ralt":
                    return (ushort)Keys.RMenu;
                case "shift":
                    return (ushort)Keys.ShiftKey;
                case "lshift":
                    return (ushort)Keys.LShiftKey;
                case "rshift":
                    return (ushort)Keys.RShiftKey;
                case "win":
                case "lwin":
                    return (ushort)Keys.LWin;
                case "rwin":
                    return (ushort)Keys.RWin;
                case "tab":
                    return (ushort)Keys.Tab;
                case "caps":
                case "capslock":
                    return (ushort)Keys.Capital;
                case "delete":
                case "del":
                    return (ushort)Keys.Delete;
                case "insert":
                case "ins":
                    return (ushort)Keys.Insert;
                case "home":
                    return (ushort)Keys.Home;
                case "end":
                    return (ushort)Keys.End;
                case "pageup":
                case "pgup":
                    return (ushort)Keys.PageUp;
                case "pagedown":
                case "pgdn":
                    return (ushort)Keys.PageDown;
            }

            // Fallback directly to the WinForms Keys Enum
            if (Enum.TryParse<Keys>(keyName, true, out var parsedKey))
            {
                return (ushort)parsedKey;
            }

            return 0;
        }

        private static void ParseConfigurationKeys(AppConfig config)
        {
            // 1. Parse global button mappings
            foreach (var kvp in config.ButtonMappings)
            {
                ParseButtonAction(kvp.Value);
            }

            // 2. Parse app-specific profile mappings
            foreach (var appKvp in config.AppSpecificMappings)
            {
                foreach (var buttonKvp in appKvp.Value)
                {
                    ParseButtonAction(buttonKvp.Value);
                }
            }

            // 3. Parse Layer 2 mappings
            foreach (var kvp in config.Layer2Mappings)
                ParseButtonAction(kvp.Value);
            foreach (var appKvp in config.AppSpecificLayer2Mappings)
                foreach (var btnKvp in appKvp.Value)
                    ParseButtonAction(btnKvp.Value);

            // 4. Parse custom physical button actions
            if (config.LongPressLibraryAction != null)
                ParseButtonAction(config.LongPressLibraryAction);
            if (config.LongPressControlCenterAction != null)
                ParseButtonAction(config.LongPressControlCenterAction);

            // 4. Parse quick action lists
            foreach (var qa in config.QuickActions)
                ParseButtonAction(qa);
            foreach (var appList in config.AppSpecificQuickActions.Values)
                foreach (var qa in appList)
                    ParseButtonAction(qa);

            // 5. Parse Game Mode combination mappings
            if (config.GameModeMappings != null)
            {
                foreach (var mapping in config.GameModeMappings)
                {
                    ushort mask = 0;
                    if (mapping.TriggerButtons != null)
                    {
                        foreach (var btn in mapping.TriggerButtons)
                        {
                            if (XInputButtons.TryGetValue(btn, out var val))
                            {
                                mask |= val;
                            }
                        }
                    }
                    mapping.ParsedTriggerMask = mask;
                    if (mapping.Action != null)
                    {
                        ParseButtonAction(mapping.Action);
                    }
                }
            }
        }

        private static void ParseButtonAction(ButtonAction action)
        {
            // Parse Key string to VirtualKey
            if (!string.IsNullOrEmpty(action.VirtualKey))
            {
                action.ParsedVirtualKey = ParseKeyName(action.VirtualKey);
            }

            // Parse Keys array to list of VirtualKeys
            action.ParsedVirtualKeys.Clear();
            if (action.VirtualKeys != null)
            {
                foreach (var keyName in action.VirtualKeys)
                {
                    ushort vk = ParseKeyName(keyName);
                    if (vk != 0)
                    {
                        action.ParsedVirtualKeys.Add(vk);
                    }
                }
            }

            // Recursively parse nested double-tap action
            if (action.DoubleTapAction != null)
                ParseButtonAction(action.DoubleTapAction);
        }

        #endregion

        #region Snapping Engine (Left Stick)

        private static void ProcessLeftStickInput(short sThumbLX, short sThumbLY)
        {
            double x = Math.Clamp(sThumbLX - _config.LStickDriftOffsetX, -32767, 32767) / 32767.0;
            double y = Math.Clamp(sThumbLY - _config.LStickDriftOffsetY, -32767, 32767) / 32767.0;
            double magnitude = Math.Sqrt(x * x + y * y) * 32767.0;

            if (magnitude < _config.Deadzone)
            {
                TransitionTo(Direction.None);
                return;
            }

            // Calculate angle in degrees [0, 360)
            double angle = Math.Atan2(y, x) * 180.0 / Math.PI;
            if (angle < 0) angle += 360.0;

            Direction targetDir = EvaluateDirection(angle);

            // Snapping State Machine with Hysteresis
            if (_currentDir == Direction.None)
            {
                if (targetDir != Direction.None)
                {
                    double diff = GetAngleDifference(angle, GetTargetAngle(targetDir));
                    if (diff <= _config.StartAngleThresholdDegrees)
                    {
                        TransitionTo(targetDir);
                    }
                }
            }
            else
            {
                double diff = GetAngleDifference(angle, GetTargetAngle(_currentDir));
                if (diff > _config.KeepAngleThresholdDegrees)
                {
                    TransitionTo(Direction.None);

                    // Immediately re-evaluate in the same tick
                    if (targetDir != Direction.None)
                    {
                        double newDiff = GetAngleDifference(angle, GetTargetAngle(targetDir));
                        if (newDiff <= _config.StartAngleThresholdDegrees)
                        {
                            TransitionTo(targetDir);
                        }
                    }
                }
            }

            // Handle Key Auto-Repeat
            if (_currentDir != Direction.None)
            {
                var mapping = _config.ActiveKeys[_currentDir];
                double elapsed = (DateTime.UtcNow - _lastEventTime).TotalMilliseconds;

                if (!_isRepeating)
                {
                    if (elapsed >= _config.RepeatDelayMs)
                    {
                        InputSimulator.SendKeyDown(mapping.VirtualKey, mapping.IsExtended);
                        _lastEventTime = DateTime.UtcNow;
                        _isRepeating = true;
                    }
                }
                else
                {
                    if (elapsed >= _config.RepeatIntervalMs)
                    {
                        InputSimulator.SendKeyDown(mapping.VirtualKey, mapping.IsExtended);
                        _lastEventTime = DateTime.UtcNow;
                    }
                }
            }
        }

        private static Direction EvaluateDirection(double angle)
        {
            if (GetAngleDifference(angle, 0.0) < 45.0 || GetAngleDifference(angle, 360.0) < 45.0) return Direction.Right;
            if (GetAngleDifference(angle, 90.0) < 45.0) return Direction.Up;
            if (GetAngleDifference(angle, 180.0) < 45.0) return Direction.Left;
            if (GetAngleDifference(angle, 270.0) < 45.0) return Direction.Down;
            return Direction.None;
        }

        private static double GetTargetAngle(Direction dir)
        {
            return dir switch
            {
                Direction.Right => 0.0,
                Direction.Up => 90.0,
                Direction.Left => 180.0,
                Direction.Down => 270.0,
                _ => 0.0
            };
        }

        private static double GetAngleDifference(double a, double b)
        {
            double diff = Math.Abs(a - b);
            if (diff > 180.0)
            {
                diff = 360.0 - diff;
            }
            return diff;
        }

        private static void TransitionTo(Direction newDir)
        {
            if (_currentDir == newDir) return;

            // Release previous key
            if (_currentDir != Direction.None)
            {
                if (_config.ActiveKeys.TryGetValue(_currentDir, out var mapping))
                {
                    InputSimulator.SendKeyUp(mapping.VirtualKey, mapping.IsExtended);
                }
            }

            // Press new key
            _currentDir = newDir;
            _lastEventTime = DateTime.UtcNow;
            _isRepeating = false;

            if (_currentDir != Direction.None)
            {
                if (_config.ActiveKeys.TryGetValue(_currentDir, out var mapping))
                {
                    InputSimulator.SendKeyDown(mapping.VirtualKey, mapping.IsExtended);
                }
            }
        }

        #endregion

        #region Mouse Emulation (Right Stick)

        private static void ProcessRightStickInput(short sThumbRX, short sThumbRY)
        {
            double x = Math.Clamp(sThumbRX - _config.RStickDriftOffsetX, -32767, 32767) / 32767.0;
            double y = Math.Clamp(sThumbRY - _config.RStickDriftOffsetY, -32767, 32767) / 32767.0;
            double magnitude = Math.Sqrt(x * x + y * y);

            if (magnitude * 32767.0 < _config.Deadzone) return;

            double adjustedMag = (magnitude * 32767.0 - _config.Deadzone) / (32767.0 - _config.Deadzone);
            double speed = Math.Pow(adjustedMag, _config.MouseSpeedExponent) * _config.MouseSpeed;

            // Per-app mouse speed override
            string activeProc = GetActiveProcessName().ToLower();
            if (!string.IsNullOrEmpty(activeProc) && _config.AppSpecificMouseSpeed.TryGetValue(activeProc, out double appSpd))
                speed = appSpd;

            // Precision mouse mode multiplier (applied after per-app speed)
            if (_precisionMouseActive)
                speed *= _config.PrecisionMouseMultiplier;

            // Scroll mode (precision mode takes priority: if LT_Hard is held, LT also fires
            // but we want precision mouse movement, not scrolling)
            if (_scrollModeActive && !_precisionMouseActive)
            {
                ProcessScrollMode(x, y, magnitude);
                return;
            }

            int moveX = (int)Math.Round((x / magnitude) * speed);
            int moveY = (int)Math.Round((-y / magnitude) * speed);

            if (moveX != 0 || moveY != 0)
            {
                InputSimulator.MoveMouse(moveX, moveY);
            }
        }

        private static void ProcessScrollMode(double x, double y, double magnitude)
        {
            double elapsed = (DateTime.UtcNow - _scrollLastTime).TotalMilliseconds;
            if (elapsed < 50) return;
            _scrollLastTime = DateTime.UtcNow;
            double adj = (magnitude * 32767.0 - _config.Deadzone) / (32767.0 - _config.Deadzone);
            double speed = Math.Pow(adj, 1.5) * 3.0;
            int scrollV = (int)Math.Round((-y / magnitude) * speed * 120);
            int scrollH = (int)Math.Round(( x / magnitude) * speed * 120);
            if (scrollV != 0) InputSimulator.SendMouseScroll(scrollV);
            if (scrollH != 0) InputSimulator.SendMouseScrollH(scrollH);
        }

        #endregion

        #region Button Remapping Engine

        private static void ProcessButtons(ushort wButtons, byte lt, byte rt, short thumbLY = 0)
        {
            // If quick action overlay is open, redirect input and skip normal processing
            if (_quickActionOverlayVisible)
            {
                HandleOverlayInput(wButtons, thumbLY);
                return;
            }

            // --- Non-DPad buttons ---
            foreach (var kvp in XInputButtons)
            {
                string btnName = kvp.Key;
                if (btnName.StartsWith("DPad")) continue; // handled separately below

                bool isPressed = (wButtons & kvp.Value) != 0;

                // Skip Start and Back mappings if they are held together for the toggle
                if (_config.EnableStartBackToggle && (btnName == "Start" || btnName == "Back"))
                {
                    if ((wButtons & 0x0010) != 0 && (wButtons & 0x0020) != 0)
                        continue;
                }

                ProcessButtonState(btnName, isPressed);
            }

            // --- DPad: detect diagonals first, then suppress conflicting cardinals ---
            bool dUp    = (wButtons & 0x0001) != 0;
            bool dDown  = (wButtons & 0x0002) != 0;
            bool dLeft  = (wButtons & 0x0004) != 0;
            bool dRight = (wButtons & 0x0008) != 0;

            bool diagLU = dLeft  && dUp;
            bool diagLD = dLeft  && dDown;
            bool diagRU = dRight && dUp;
            bool diagRD = dRight && dDown;
            bool anyDiag = diagLU || diagLD || diagRU || diagRD;

            ProcessButtonState("DPadLeftUp",    diagLU);
            ProcessButtonState("DPadLeftDown",  diagLD);
            ProcessButtonState("DPadRightUp",   diagRU);
            ProcessButtonState("DPadRightDown", diagRD);

            // When a diagonal is active, suppress both its cardinal components so they
            // don't also fire their own mappings (e.g. DPadLeft alone).
            ProcessButtonState("DPadUp",    anyDiag ? false : dUp);
            ProcessButtonState("DPadDown",  anyDiag ? false : dDown);
            ProcessButtonState("DPadLeft",  anyDiag ? false : dLeft);
            ProcessButtonState("DPadRight", anyDiag ? false : dRight);

            // Analog trigger zones (exclusive: only one fires at a time)
            byte ltLight = _config.TriggerLightThreshold;
            byte ltHard  = _config.TriggerHardThreshold;
            // Hard zone fires as an additional event on top of the light zone.
            // Do NOT use mutually-exclusive ranges — that would cause a spurious
            // release + re-press of the light-zone action when crossing the threshold.
            ProcessButtonState("LT_Hard", lt >= ltHard);
            ProcessButtonState("LT",      lt >= ltLight);
            ProcessButtonState("RT_Hard", rt >= ltHard);
            ProcessButtonState("RT",      rt >= ltLight);

            LogTriggerValue("LT", lt);
            LogTriggerValue("RT", rt);
        }

        private static readonly Dictionary<string, byte> _lastTriggerValue = new();
        private static void LogTriggerValue(string name, byte value)
        {
            if (_lastTriggerValue.TryGetValue(name, out byte prev) && prev == value) return;
            _lastTriggerValue[name] = value;
            if (value > 0 || (prev > 0))   // log press and release
                Log($"[Trigger] {name} = {value}");
        }

        private static void ProcessButtonState(string btnName, bool isPressed)
        {
            if (!_prevButtonStates.TryGetValue(btnName, out bool prevPressed))
            {
                _prevButtonStates[btnName] = false;
                prevPressed = false;
            }

            if (isPressed == prevPressed) return; // No change

            _prevButtonStates[btnName] = isPressed;

            if (isPressed)
            {
                var mapping = GetActiveMapping(btnName);
                if (mapping != null)
                {
                    // Double-tap detection: if button was released within 400 ms and
                    // the mapping has a DoubleTapAction, use that instead.
                    ButtonAction effectiveMapping = mapping;
                    if (mapping.DoubleTapAction != null &&
                        _buttonLastReleaseTime.TryGetValue(btnName, out var lastRelease) &&
                        (DateTime.UtcNow - lastRelease).TotalMilliseconds < 400)
                    {
                        effectiveMapping = mapping.DoubleTapAction;
                        _buttonLastReleaseTime.Remove(btnName); // reset so next is single
                        Log($"[Buttons] Double-tap: {btnName} → {effectiveMapping.Action} ({effectiveMapping.Label})");
                    }

                    _activeButtonMappings[btnName] = effectiveMapping;
                    ExecuteButtonAction(effectiveMapping, true);

                    // Handle repeating trigger (KeyPress with Turbo, or MouseScroll actions)
                    bool isRepeatable = (effectiveMapping.Action.Equals("KeyPress", StringComparison.OrdinalIgnoreCase) && effectiveMapping.Turbo) ||
                                        (effectiveMapping.Action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase) && effectiveMapping.Turbo) ||
                                        effectiveMapping.Action.Equals("MouseScrollDown", StringComparison.OrdinalIgnoreCase) ||
                                        effectiveMapping.Action.Equals("MouseScrollUp", StringComparison.OrdinalIgnoreCase);

                    if (isRepeatable)
                    {
                        _repeatingButtonName = btnName;
                        _buttonLastEventTime = DateTime.UtcNow;
                        _buttonIsRepeating = false;
                    }
                }
            }
            else
            {
                // Record release time for double-tap detection
                _buttonLastReleaseTime[btnName] = DateTime.UtcNow;

                // Retrieve the exact mapping that was resolved on press to ensure clean key release
                if (_activeButtonMappings.TryGetValue(btnName, out var mapping))
                {
                    ExecuteButtonAction(mapping, false);
                    _activeButtonMappings.Remove(btnName);
                }

                if (_repeatingButtonName == btnName)
                {
                    _repeatingButtonName = null;
                }
            }
        }

        private static readonly Dictionary<int, bool> _prevGameModeComboStates = new();

        private static void ProcessGameModeCombos(ushort wButtons)
        {
            if (_config.GameModeMappings == null) return;

            for (int i = 0; i < _config.GameModeMappings.Count; i++)
            {
                var mapping = _config.GameModeMappings[i];
                if (mapping.ParsedTriggerMask == 0) continue;

                // Check if all buttons in the trigger mask are pressed
                bool isPressed = (wButtons & mapping.ParsedTriggerMask) == mapping.ParsedTriggerMask;

                if (!_prevGameModeComboStates.TryGetValue(i, out bool prevPressed))
                {
                    _prevGameModeComboStates[i] = false;
                    prevPressed = false;
                }

                if (isPressed != prevPressed)
                {
                    _prevGameModeComboStates[i] = isPressed;
                    Log($"[GameModeCombo] Combo {i} ({mapping.Action.Label}) state changed: {isPressed}");
                    ExecuteButtonAction(mapping.Action, isPressed);
                }
            }
        }

        private static void ExecuteButtonAction(ButtonAction mapping, bool isPressed)
        {
            if (mapping.Action.Equals("KeyPress", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed) InputSimulator.SendKeyDown(mapping.ParsedVirtualKey, IsKeyExtended(mapping.ParsedVirtualKey));
                else InputSimulator.SendKeyUp(mapping.ParsedVirtualKey, IsKeyExtended(mapping.ParsedVirtualKey));
            }
            else if (mapping.Action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase))
            {
                if (mapping.ParsedVirtualKeys != null && mapping.ParsedVirtualKeys.Count > 0)
                {
                    if (isPressed)
                    {
                        for (int i = 0; i < mapping.ParsedVirtualKeys.Count; i++)
                        {
                            InputSimulator.SendKeyDown(mapping.ParsedVirtualKeys[i], IsKeyExtended(mapping.ParsedVirtualKeys[i]));
                        }
                    }
                    else
                    {
                        for (int i = mapping.ParsedVirtualKeys.Count - 1; i >= 0; i--)
                        {
                            InputSimulator.SendKeyUp(mapping.ParsedVirtualKeys[i], IsKeyExtended(mapping.ParsedVirtualKeys[i]));
                        }
                    }
                }
            }
            else if (mapping.Action.Equals("MouseLeftClick", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed) InputSimulator.SendMouseButton(InputSimulator.MOUSEEVENTF_LEFTDOWN);
                else InputSimulator.SendMouseButton(InputSimulator.MOUSEEVENTF_LEFTUP);
            }
            else if (mapping.Action.Equals("MouseRightClick", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed) InputSimulator.SendMouseButton(InputSimulator.MOUSEEVENTF_RIGHTDOWN);
                else InputSimulator.SendMouseButton(InputSimulator.MOUSEEVENTF_RIGHTUP);
            }
            else if (mapping.Action.Equals("MouseMiddleClick", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed) InputSimulator.SendMouseButton(InputSimulator.MOUSEEVENTF_MIDDLEDOWN);
                else InputSimulator.SendMouseButton(InputSimulator.MOUSEEVENTF_MIDDLEUP);
            }
            else if (mapping.Action.Equals("MouseScrollDown", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed) InputSimulator.SendMouseScroll(-120); // Scroll down (backward)
            }
            else if (mapping.Action.Equals("MouseScrollUp", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed) InputSimulator.SendMouseScroll(120); // Scroll up (forward)
            }
            else if (mapping.Action.Equals("ShowQuickActions", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed)
                {
                    Log($"[QuickAction] ShowQuickActions triggered, uiCtx={_uiSyncContext != null}, actions={_config.QuickActions.Count}");
                    ShowQuickActionOverlay();
                }
            }
            else if (mapping.Action.Equals("ShowOSK", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed)
                {
                    ShowTouchKeyboard();
                }
            }
            else if (mapping.Action.Equals("RunProcess", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed && !string.IsNullOrWhiteSpace(mapping.Path))
                {
                    try
                    {
                        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = mapping.Path,
                            Arguments = mapping.Arguments ?? "",
                            UseShellExecute = true
                        });
                        Log($"[ExecuteAction] Successfully launched process: {mapping.Path}");
                    }
                    catch (Exception ex)
                    {
                        Log($"[ExecuteAction] Failed to launch process {mapping.Path}: {ex.Message}");
                    }
                }
            }
            else if (mapping.Action.Equals("PrecisionMouseHold", StringComparison.OrdinalIgnoreCase))
            {
                _precisionMouseActive = isPressed;
                _layer2Active = _precisionMouseActive || _scrollModeActive;
            }
            else if (mapping.Action.Equals("PrecisionMouseToggle", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed) { _precisionMouseActive = !_precisionMouseActive; _layer2Active = _precisionMouseActive || _scrollModeActive; }
            }
            else if (mapping.Action.Equals("ScrollModeHold", StringComparison.OrdinalIgnoreCase))
            {
                _scrollModeActive = isPressed;
                _layer2Active = _precisionMouseActive || _scrollModeActive;
            }
            else if (mapping.Action.Equals("ScrollModeToggle", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed) { _scrollModeActive = !_scrollModeActive; _layer2Active = _precisionMouseActive || _scrollModeActive; }
            }
            else if (mapping.Action.Equals("CalibrateStick", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed) StartStickCalibration();
            }
        }

        private static bool IsKeyExtended(ushort vk)
        {
            // Standard extended keys in Windows
            return (vk >= 33 && vk <= 46) || (vk == 91 || vk == 92);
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

            try
            {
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

        private static void StartStickCalibration()
        {
            if (_calibrating) return;
            Log("[Calibration] Starting — keep both sticks at rest for 2 seconds...");
            _calibrateCount = 0;
            _calibrateSumRX = _calibrateSumRY = _calibrateSumLX = _calibrateSumLY = 0;
            _calibrating = true;
            try { Console.Beep(1000, 200); } catch { }

            var t = new System.Threading.Timer(_ =>
            {
                _calibrating = false;
                if (_calibrateCount > 0)
                {
                    _config.RStickDriftOffsetX = (int)(_calibrateSumRX / _calibrateCount);
                    _config.RStickDriftOffsetY = (int)(_calibrateSumRY / _calibrateCount);
                    _config.LStickDriftOffsetX = (int)(_calibrateSumLX / _calibrateCount);
                    _config.LStickDriftOffsetY = (int)(_calibrateSumLY / _calibrateCount);
                    SaveConfiguration();
                    Log($"[Calibration] Done! R=({_config.RStickDriftOffsetX},{_config.RStickDriftOffsetY}) L=({_config.LStickDriftOffsetX},{_config.LStickDriftOffsetY})");
                    try { Console.Beep(1200, 300); } catch { }
                }
            }, null, 2000, System.Threading.Timeout.Infinite);
        }

        private static void ShowQuickActionOverlay()
        {
            string activeProcess = GetActiveProcessName().ToLower();

            var actions = new List<ButtonAction>(_config.QuickActions);
            if (!string.IsNullOrEmpty(activeProcess) &&
                _config.AppSpecificQuickActions.TryGetValue(activeProcess, out var appActions))
            {
                actions.AddRange(appActions);
            }

            if (actions.Count == 0) return;

            foreach (var a in actions) ParseButtonAction(a);

            // Release all inputs before showing overlay
            TransitionTo(Direction.None);
            ReleaseAllButtons();
            _ovPrevUp = _ovPrevDown = _ovPrevA = _ovPrevB = false;

            _uiSyncContext?.Post(_ =>
            {
                _quickActionOverlay?.Close();
                _quickActionOverlay = new QuickActionOverlay(actions, action =>
                {
                    ExecuteButtonAction(action, true);
                    ExecuteButtonAction(action, false);
                    Log($"[QuickAction] Executed: {action.Action} ({action.Label})");
                });
                _quickActionOverlay.FormClosed += (s, e) =>
                {
                    _quickActionOverlayVisible = false;
                    _quickActionOverlay = null;
                };
                _quickActionOverlay.Show();
                _quickActionOverlayVisible = true;
            }, null);
        }

        private static DateTime _ovStickLastMove = DateTime.MinValue;
        private const int OV_STICK_DEADZONE  = 8000;
        private const int OV_STICK_REPEAT_MS = 150;

        private static void HandleOverlayInput(ushort wButtons, short thumbLY = 0)
        {
            bool dUp   = (wButtons & 0x0001) != 0;
            bool dDown = (wButtons & 0x0002) != 0;
            bool a     = (wButtons & 0x1000) != 0;
            bool b     = (wButtons & 0x2000) != 0;

            // DPad edge-trigger navigation
            if (dUp   && !_ovPrevUp)   _uiSyncContext?.Post(_ => _quickActionOverlay?.MoveSelection(-1), null);
            if (dDown && !_ovPrevDown) _uiSyncContext?.Post(_ => _quickActionOverlay?.MoveSelection(1),  null);
            if (a     && !_ovPrevA)    _uiSyncContext?.Post(_ => _quickActionOverlay?.Confirm(), null);
            if (b     && !_ovPrevB)    _uiSyncContext?.Post(_ => _quickActionOverlay?.Close(),  null);

            _ovPrevUp = dUp; _ovPrevDown = dDown; _ovPrevA = a; _ovPrevB = b;

            // Left stick navigation with auto-repeat
            bool stickUp   = thumbLY >  OV_STICK_DEADZONE;
            bool stickDown = thumbLY < -OV_STICK_DEADZONE;

            if (stickUp || stickDown)
            {
                double ms = (DateTime.UtcNow - _ovStickLastMove).TotalMilliseconds;
                if (_ovStickLastMove == DateTime.MinValue || ms >= OV_STICK_REPEAT_MS)
                {
                    _ovStickLastMove = DateTime.UtcNow;
                    int delta = stickUp ? -1 : 1;
                    _uiSyncContext?.Post(_ => _quickActionOverlay?.MoveSelection(delta), null);
                }
            }
            else
            {
                _ovStickLastMove = DateTime.MinValue;
            }
        }

        private static void ReleaseAllButtons()
        {
            foreach (var key in _prevButtonStates.Keys)
            {
                if (_prevButtonStates[key])
                {
                    _prevButtonStates[key] = false;
                    if (_activeButtonMappings.TryGetValue(key, out var mapping))
                    {
                        ExecuteButtonAction(mapping, false);
                    }
                }
            }
            _activeButtonMappings.Clear();
            _repeatingButtonName = null;
        }

        #endregion

        #region GHelper Detection

        private static void UpdateGHelperStatus()
        {
            _ghelperConfigMode = GetGHelperControllerMode();
            var result = GetActiveHardwareModeFromLog();
            if (result != -1) _ghelperPhysicalMode = result;
        }

        private static int GetGHelperControllerMode()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string ghelperConfigPath = Path.Combine(appData, "GHelper", "config.json");
            if (!File.Exists(ghelperConfigPath)) return 3;

            try
            {
                using (var stream = new FileStream(ghelperConfigPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream))
                {
                    string json = reader.ReadToEnd();
                    using (var doc = JsonDocument.Parse(json))
                    {
                        if (doc.RootElement.TryGetProperty("controller_mode", out var prop))
                        {
                            return prop.GetInt32();
                        }
                    }
                }
            }
            catch { }
            return _ghelperConfigMode;
        }

        private static int GetActiveHardwareModeFromLog()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string logPath = Path.Combine(appData, "GHelper", "log.txt");
            if (!File.Exists(logPath)) return -1;

            try
            {
                using (var stream = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(stream))
                {
                    long fileLength = stream.Length;
                    long seekPosition = Math.Max(0, fileLength - 4096);
                    stream.Seek(seekPosition, SeekOrigin.Begin);

                    string content = reader.ReadToEnd();
                    string[] lines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);

                    for (int i = lines.Length - 1; i >= 0; i--)
                    {
                        string line = lines[i];
                        if (line.Contains("Controller 1B4C|64:"))
                        {
                            if (line.Contains("5A-D1-01-01-03")) return 3;
                            if (line.Contains("5A-D1-01-01-01")) return 1;
                        }
                    }
                }
            }
            catch { }
            return -1;
        }

        #endregion

        #region Configuration Loader

        private static void InitializeDefaultConfiguration()
        {
            _config = new AppConfig();
            _config.BaseMode = "Auto";
            _config.ControlHardwareMode = true;
            _config.AutoSuspendWithGHelper = true;
            
            _config.AppSpecificModes["tabtip"] = "Gamepad";
            _config.AppSpecificModes["textinputhost"] = "Gamepad";
            _config.AppSpecificModes["osk"] = "Gamepad";
            
            _config.FullscreenWhitelist = new List<string> { "chrome", "firefox" };
            
            _config.ButtonMappings["A"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Enter", Turbo = true, Label = "Enter" };
            _config.ButtonMappings["B"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Esc", Turbo = true, Label = "Escape" };
            _config.ButtonMappings["X"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Backspace", Turbo = true, Label = "Backspace" };
            _config.ButtonMappings["Y"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Space", Turbo = false, Label = "Space" };

            _config.ButtonMappings["LB"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Ctrl", Turbo = false, Label = "Ctrl" };
            _config.ButtonMappings["LT"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Ctrl", Turbo = false, Label = "Ctrl" };

            _config.ButtonMappings["RB"] = new ButtonAction { Action = "MouseLeftClick", Label = "Mouse L-Click" };
            _config.ButtonMappings["RT"] = new ButtonAction { Action = "MouseRightClick", Label = "Mouse R-Click" };

            _config.ButtonMappings["DPadLeft"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Left", Turbo = true, Label = "Left Arrow" };
            _config.ButtonMappings["DPadRight"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Right", Turbo = true, Label = "Right Arrow" };
            _config.ButtonMappings["DPadUp"] = new ButtonAction { Action = "MouseScrollUp", Label = "Scroll Up" };
            _config.ButtonMappings["DPadDown"] = new ButtonAction { Action = "MouseScrollDown", Label = "Scroll Down" };

            _config.ButtonMappings["LStickClick"] = new ButtonAction { Action = "ShowOSK", Label = "Virtual Keyboard" };
            _config.ButtonMappings["RStickClick"] = new ButtonAction { Action = "MouseMiddleClick", Label = "Mouse M-Click" };

            // Add app-specific mapping examples (Chrome & Firefox -> DPadRight: Ctrl + T)
            var browserSpecificMappings = new Dictionary<string, ButtonAction>
            {
                {
                    "DPadRight", 
                    new ButtonAction 
                    { 
                        Action = "ComboPress", 
                        VirtualKeys = new List<string> { "Ctrl", "T" },
                        Label = "Ctrl + T" 
                    }
                }
            };
            
            _config.AppSpecificMappings["chrome"] = browserSpecificMappings;
            _config.AppSpecificMappings["firefox"] = new Dictionary<string, ButtonAction>(browserSpecificMappings);

            _config.QuickActions = new List<ButtonAction>
            {
                new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "A" }, Label = "全選 (Ctrl+A)" },
                new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "X" }, Label = "剪下 (Ctrl+X)" },
                new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "C" }, Label = "複製 (Ctrl+C)" },
                new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "V" }, Label = "貼上 (Ctrl+V)" },
                new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "Z" }, Label = "復原 (Ctrl+Z)" },
                new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "R" }, Label = "重做 (Ctrl+R)" },
            };
            _config.AppSpecificQuickActions = new();
            _config.ButtonMappings["LB"] = new ButtonAction { Action = "ShowQuickActions", Label = "快速鍵選單" };

            _config.LongPressLibraryAction = new ButtonAction { Action = "KeyPress", VirtualKey = "Win", Label = "Windows Key" };
            _config.LongPressControlCenterAction = new ButtonAction { Action = "KeyPress", VirtualKey = "Win", Label = "Windows Key" };

            // Default GameModeMappings (e.g. Back + LB -> Alt + R, Back + RB -> Alt + Z)
            _config.GameModeMappings = new List<GameModeComboMapping>
            {
                new()
                {
                    TriggerButtons = new List<string> { "Back", "LB" },
                    Action = new ButtonAction
                    {
                        Action = "ComboPress",
                        VirtualKeys = new List<string> { "Alt", "R" },
                        Label = "Alt+R"
                    }
                },
                new()
                {
                    TriggerButtons = new List<string> { "Back", "RB" },
                    Action = new ButtonAction
                    {
                        Action = "ComboPress",
                        VirtualKeys = new List<string> { "Alt", "Z" },
                        Label = "Alt+Z"
                    }
                }
            };
        }

        private static void MergeConfiguration(AppConfig source)
        {
            // Override simple properties if they are present or not default
            _config.Deadzone = source.Deadzone;
            _config.StartAngleThresholdDegrees = source.StartAngleThresholdDegrees;
            _config.KeepAngleThresholdDegrees = source.KeepAngleThresholdDegrees;
            _config.RepeatDelayMs = source.RepeatDelayMs;
            _config.RepeatIntervalMs = source.RepeatIntervalMs;
            _config.MouseSpeed         = source.MouseSpeed;
            _config.MouseSpeedExponent = source.MouseSpeedExponent;
            _config.TriggerLightThreshold = source.TriggerLightThreshold;
            _config.TriggerHardThreshold  = source.TriggerHardThreshold;
            
            _config.EnableLeftStickMapping = source.EnableLeftStickMapping;
            _config.EnableRightStickMouse = source.EnableRightStickMouse;
            _config.EnableButtonMappings = source.EnableButtonMappings;
            
            _config.AutoSuspendWithGHelper = source.AutoSuspendWithGHelper;
            _config.EnableStartBackToggle = source.EnableStartBackToggle;
            
            if (!string.IsNullOrEmpty(source.KeyMode))
                _config.KeyMode = source.KeyMode;
                
            if (!string.IsNullOrEmpty(source.BaseMode))
                _config.BaseMode = source.BaseMode;
                
            _config.ControlHardwareMode = source.ControlHardwareMode;

            // Merge FullscreenWhitelist
            if (source.FullscreenWhitelist != null)
            {
                _config.FullscreenWhitelist = new List<string>(source.FullscreenWhitelist);
            }

            // Merge AppSpecificModes
            if (source.AppSpecificModes != null)
            {
                foreach (var kvp in source.AppSpecificModes)
                {
                    _config.AppSpecificModes[kvp.Key] = kvp.Value;
                }
            }

            // Merge AppSpecificMouseSpeed
            if (source.AppSpecificMouseSpeed != null)
                foreach (var kvp in source.AppSpecificMouseSpeed)
                    _config.AppSpecificMouseSpeed[kvp.Key] = kvp.Value;

            // Merge drift calibration offsets
            _config.RStickDriftOffsetX = source.RStickDriftOffsetX;
            _config.RStickDriftOffsetY = source.RStickDriftOffsetY;
            _config.LStickDriftOffsetX = source.LStickDriftOffsetX;
            _config.LStickDriftOffsetY = source.LStickDriftOffsetY;

            // Merge ButtonMappings
            if (source.ButtonMappings != null)
            {
                foreach (var kvp in source.ButtonMappings)
                {
                    _config.ButtonMappings[kvp.Key] = kvp.Value;
                }
            }

            // Merge AppSpecificMappings
            if (source.AppSpecificMappings != null)
            {
                foreach (var kvp in source.AppSpecificMappings)
                {
                    if (!_config.AppSpecificMappings.TryGetValue(kvp.Key, out var destAppMappings))
                    {
                        destAppMappings = new Dictionary<string, ButtonAction>();
                        _config.AppSpecificMappings[kvp.Key] = destAppMappings;
                    }
                    
                    foreach (var btnKvp in kvp.Value)
                    {
                        destAppMappings[btnKvp.Key] = btnKvp.Value;
                    }
                }
            }

            // Merge Layer2Mappings
            if (source.Layer2Mappings != null)
                foreach (var kvp in source.Layer2Mappings)
                    _config.Layer2Mappings[kvp.Key] = kvp.Value;

            // Merge AppSpecificLayer2Mappings
            if (source.AppSpecificLayer2Mappings != null)
            {
                foreach (var kvp in source.AppSpecificLayer2Mappings)
                {
                    if (!_config.AppSpecificLayer2Mappings.TryGetValue(kvp.Key, out var dest))
                    {
                        dest = new Dictionary<string, ButtonAction>();
                        _config.AppSpecificLayer2Mappings[kvp.Key] = dest;
                    }
                    foreach (var btnKvp in kvp.Value)
                        dest[btnKvp.Key] = btnKvp.Value;
                }
            }

            _config.LibraryButtonVK      = source.LibraryButtonVK;
            _config.CommandCenterButtonVK = source.CommandCenterButtonVK;

            if (source.QuickActions != null && source.QuickActions.Count > 0)
                _config.QuickActions = new List<ButtonAction>(source.QuickActions);
            if (source.AppSpecificQuickActions != null)
                foreach (var kvp in source.AppSpecificQuickActions)
                    _config.AppSpecificQuickActions[kvp.Key] = new List<ButtonAction>(kvp.Value);

            if (source.LongPressLibraryAction != null)
                _config.LongPressLibraryAction = source.LongPressLibraryAction;
            if (source.LongPressControlCenterAction != null)
                _config.LongPressControlCenterAction = source.LongPressControlCenterAction;

            if (source.GameModeMappings != null && source.GameModeMappings.Count > 0)
            {
                _config.GameModeMappings = new List<GameModeComboMapping>(source.GameModeMappings);
            }
        }

        private static void LoadConfiguration()
        {
            // Initialize default values first
            InitializeDefaultConfiguration();

            try
            {
                if (File.Exists(ConfigFilePath))
                {
                    string json = File.ReadAllText(ConfigFilePath);
                    var config = JsonSerializer.Deserialize<AppConfig>(json);
                    if (config != null)
                    {
                        MergeConfiguration(config);
                        ParseConfigurationKeys(_config); // Parse string names to VirtualKey codes
                        ApplyModeMappings(_config);

                        // Parse BaseMode
                        if (Enum.TryParse<HelperMode>(_config.BaseMode, true, out var baseMode))
                        {
                            _baseMode = baseMode;
                        }
                        else
                        {
                            _baseMode = HelperMode.Auto;
                        }

                        _libraryVK = _config.LibraryButtonVK;
                        _ccVK      = _config.CommandCenterButtonVK;
                        return;
                    }
                }
            }
            catch { }

            // If file does not exist, save the default config to config.json
            ParseConfigurationKeys(_config);
            ApplyModeMappings(_config);
            SaveConfiguration();
        }

        private static void SaveConfiguration()
        {
            try
            {
                _config.BaseMode = _baseMode.ToString();
                var options = new JsonSerializerOptions { WriteIndented = true };
                string json = JsonSerializer.Serialize(_config, options);
                File.WriteAllText(ConfigFilePath, json);
            }
            catch { }
        }

        private static void ApplyModeMappings(AppConfig config)
        {
            config.ActiveKeys.Clear();
            if (config.KeyMode.Equals("WASD", StringComparison.OrdinalIgnoreCase))
            {
                config.ActiveKeys[Direction.Up] = new KeyMapping { VirtualKey = (ushort)Keys.W, IsExtended = false, Label = "W" };
                config.ActiveKeys[Direction.Down] = new KeyMapping { VirtualKey = (ushort)Keys.S, IsExtended = false, Label = "S" };
                config.ActiveKeys[Direction.Left] = new KeyMapping { VirtualKey = (ushort)Keys.A, IsExtended = false, Label = "A" };
                config.ActiveKeys[Direction.Right] = new KeyMapping { VirtualKey = (ushort)Keys.D, IsExtended = false, Label = "D" };
            }
            else // Default to ArrowKeys
            {
                config.KeyMode = "ArrowKeys";
                config.ActiveKeys[Direction.Up] = new KeyMapping { VirtualKey = (ushort)Keys.Up, IsExtended = true, Label = "UP (▲)" };
                config.ActiveKeys[Direction.Down] = new KeyMapping { VirtualKey = (ushort)Keys.Down, IsExtended = true, Label = "DOWN (▼)" };
                config.ActiveKeys[Direction.Left] = new KeyMapping { VirtualKey = (ushort)Keys.Left, IsExtended = true, Label = "LEFT (◀)" };
                config.ActiveKeys[Direction.Right] = new KeyMapping { VirtualKey = (ushort)Keys.Right, IsExtended = true, Label = "RIGHT (▶)" };
            }
        }

        #endregion

        #region ASUS WMI Event Handlers

        private static void SetupAsusWmiEvents()
        {
            try
            {
                var scope = new System.Management.ManagementScope(@"\\.\root\wmi");
                scope.Connect();
                var query = new System.Management.EventQuery("SELECT * FROM AsusAtkWmiEvent");
                _wmiWatcher = new System.Management.ManagementEventWatcher(scope, query);
                _wmiWatcher.EventArrived += WmiWatcher_EventArrived;
                _wmiWatcher.Start();
                Log("[WMI] Successfully started listening to AsusAtkWmiEvent");
            }
            catch (Exception ex)
            {
                Log($"[WMI] Failed to setup WMI watcher: {ex.Message}");
            }
        }

        private static void WmiWatcher_EventArrived(object sender, System.Management.EventArrivedEventArgs e)
        {
            try
            {
                var eventID = e.NewEvent.Properties["EventID"]?.Value;
                var detail = e.NewEvent.Properties["Detail"]?.Value;
                if (eventID != null)
                {
                    int id = Convert.ToInt32(eventID);
                    int det = detail != null ? Convert.ToInt32(detail) : 0;
                    Log($"[WMI Event Received] EventID = {id} (0x{id:X2}), Detail = {det} (0x{det:X2})");
                    HandleAsusWmiEvent(id, det);
                }
            }
            catch (Exception ex)
            {
                Log($"[WMI Event Error] {ex.Message}");
            }
        }

        private static void HandleAsusWmiEvent(int eventID, int detail)
        {
            try
            {
                string logLine = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] EventID={eventID} (0x{eventID:X2}), Detail={detail} (0x{detail:X2}){Environment.NewLine}";
                File.AppendAllText("wmi_log.txt", logLine);
            }
            catch { }

            // WMI events on this device are unreliable (EventID namespace differs from HID).
            // The HID listener handles all button events directly; no forwarding needed.
        }

        #endregion

        #region ASUS HID Event Listener

        private static Thread? _hidListenerThread;
        private static int _lastHidPressedButton = 0;
        private static DateTime _lastHidPressTime = DateTime.MinValue;
        private static bool _longPressTriggered = false;
        private static System.Threading.Timer? _longPressTimer;
        private static readonly object _hidLock = new object();

        private static void ListenAsusHidLoop()
        {
            Log("[HID Listener] Thread started.");
            while (_running)
            {
                HidDevice? targetDevice = null;
                try
                {
                    var devices = DeviceList.Local.GetHidDevices(0x0B05);
                    int deviceCount = 0;
                    foreach (var d in devices) deviceCount++;
                    Log($"[HID Listener] Enumerating {deviceCount} ASUS HID devices...");

                    HidDevice? bestDevice = null;
                    foreach (var device in devices)
                    {
                        if (device.ProductID == 0x1ABE || device.ProductID == 0x1B4C)
                        {
                            int featLen = 0;
                            try { featLen = device.GetMaxFeatureReportLength(); } catch { }
                            if (featLen <= 0) continue;

                            bool hasReport = false;
                            try
                            {
                                hasReport = device.GetReportDescriptor().TryGetReport(ReportType.Feature, 0x5A, out _);
                            }
                            catch { }

                            string path = device.DevicePath?.ToLower() ?? "";
                            Log($"[HID Listener] Candidate device: {path} | PID=0x{device.ProductID:X4} | MaxFeatLen={featLen} | Has0x5A={hasReport}");

                            // Interface 2 (mi_02) and Collection 1 (col01) is the standard hotkey/key events endpoint
                            if (path.Contains("mi_02") && path.Contains("col01"))
                            {
                                bestDevice = device;
                                Log($"[HID Listener] Found perfect target device: {device.DevicePath}");
                                break;
                            }
                            else if (path.Contains("mi_02") && bestDevice == null)
                            {
                                bestDevice = device;
                                Log($"[HID Listener] Interface 2 candidate stored: {device.DevicePath}");
                            }
                            else if (bestDevice == null && hasReport)
                            {
                                bestDevice = device;
                                Log($"[HID Listener] Fallback candidate (has 0x5A) stored: {device.DevicePath}");
                            }
                        }
                    }
                    targetDevice = bestDevice;
                }
                catch (Exception ex)
                {
                    Log($"[HID Listener] Error enumerating devices: {ex.Message}");
                }

                if (targetDevice == null)
                {
                    Log("[HID Listener] Target device not found. Retrying in 2s...");
                    Thread.Sleep(2000);
                    continue;
                }

                Log($"[HID Listener] Found target device PID: 0x{targetDevice.ProductID:X4}. Attempting to open read stream...");
                
                HidStream? readStream = null;
                try
                {
                    // 1. Open read stream first
                    readStream = targetDevice.Open();
                    Log("[HID Listener] Read stream opened successfully.");

                    // 2. Initialize input reports (on a temporary stream, while read stream is active)
                    try
                    {
                        using (var writeStream = targetDevice.Open())
                        {
                            byte[] initPayload = new byte[targetDevice.GetMaxFeatureReportLength()];
                            initPayload[0] = 0x5A;
                            byte[] nameBytes = Encoding.ASCII.GetBytes("ASUS Tech.Inc.");
                            Array.Copy(nameBytes, 0, initPayload, 1, nameBytes.Length);
                            writeStream.SetFeature(initPayload);
                            Log("[HID Listener] Sent ASUS Tech.Inc. feature report initialization (while read stream is active).");
                        }
                    }
                    catch (Exception ex)
                    {
                        Log($"[HID Listener] Initialization write failed: {ex.Message}");
                    }

                    // 3. Persistent read loop
                    while (_running)
                    {
                        readStream.ReadTimeout = int.MaxValue; // Wait indefinitely for data
                        byte[] data;
                        try
                        {
                            data = readStream.Read();
                        }
                        catch (Exception ex)
                        {
                            Log($"[HID Listener] Read error: {ex.Message}");
                            break;
                        }
                        
                        if (data.Length > 1 && data[0] == 0x5A)
                        {
                            int eventId = data[1];
                            if (eventId != 236) // Filter heartbeat
                            {
                                HandleAsusHidEvent(eventId);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log($"[HID Listener] Exception: {ex.Message}");
                }
                finally
                {
                    if (readStream != null)
                    {
                        try { readStream.Dispose(); } catch { }
                    }
                }

                if (_running)
                {
                    Thread.Sleep(2000);
                }
            }
            Log("[HID Listener] Thread finished.");
        }

        private static void HandleAsusHidEvent(int eventId)
        {
            lock (_hidLock)
            {
                if (eventId > 0)
                {
                    // Ignore repeats or overlapping button presses for hold timing
                    if (_lastHidPressedButton == eventId) return;

                    // A button was pressed down
                    _lastHidPressedButton = eventId;
                    _lastHidPressTime = DateTime.UtcNow;
                    _longPressTriggered = false;

                    Log($"[HID Event] Button pressed down: {eventId} (0x{eventId:X2})");

                    // Cancel existing timer
                    _longPressTimer?.Dispose();

                    // Command Center button (166) mapping removed — pass through to ASUS system.
                    if (eventId == 166) return;
                }
                else
                {
                    // eventId == 0 (Button released)
                    int releasedButton = _lastHidPressedButton;
                    if (releasedButton != 0)
                    {
                        double heldMs = (DateTime.UtcNow - _lastHidPressTime).TotalMilliseconds;
                        Log($"[HID Event] Button released: {releasedButton} (0x{releasedButton:X2}). HeldMs={heldMs:F0} LongPressed={_longPressTriggered}");

                        // The ASUS driver sends release as an immediate pulse (~1 ms).
                        // Only cancel the long-press timer when this looks like a genuine
                        // early release (user let go before 800 ms but clearly after the pulse).
                        if (heldMs > 200)
                        {
                            _longPressTimer?.Dispose();
                            _longPressTimer = null;
                            _longPressTriggered = false;
                            _lastHidPressedButton = 0;
                        }
                        // If heldMs <= 200 (pulse), leave the timer running so it fires at 800 ms.
                    }
                }
            }
        }

        #endregion

        #region Quick Action Overlay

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

        #endregion

        #region Windows Forms System Tray Application Context

        public class TrayApplicationContext : ApplicationContext
        {
            private NotifyIcon _trayIcon;
            private ContextMenuStrip _contextMenu;
            
            private ToolStripMenuItem _modeItem;

            [DllImport("user32.dll", CharSet = CharSet.Auto)]
            private static extern bool DestroyIcon(IntPtr handle);

            public TrayApplicationContext()
            {
                _trayContext = this;
                _uiSyncContext = SynchronizationContext.Current;

                // Create Context Menu
                _contextMenu = new ContextMenuStrip();
                
                _modeItem = new ToolStripMenuItem("按壓鍵: 方向鍵 (ArrowKeys)", null, ToggleMode);
                _contextMenu.Items.Add(_modeItem);
                
                _contextMenu.Items.Add(new ToolStripMenuItem("重載設定檔", null, (s, e) => {
                    LoadConfiguration();
                    UpdateTrayUI();
                }));
                _contextMenu.Items.Add(new ToolStripMenuItem("編輯設定檔", null, OpenConfigFile));
                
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
            }

            private void ToggleMappingStatus(object? sender, EventArgs e)
            {
                _manualSuspend = !_manualSuspend;
                
                // Release all simulated inputs immediately when suspending
                TransitionTo(Direction.None);
                ReleaseAllButtons();
                
                UpdateTrayUI();
                
                try
                {
                    Console.Beep(_manualSuspend ? 800 : 1200, 200);
                }
                catch { }
            }

            public void SetBaseMode(HelperMode mode)
            {
                _baseMode = mode;
                SaveConfiguration();
                TransitionTo(Direction.None);
                ReleaseAllButtons();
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
                _trayIcon.Icon = CreateDynamicIcon(_mappingActive, _baseMode, _lastResolvedMode);
                oldIcon?.Dispose();

                _modeItem.Text = $"按壓鍵: {_config.KeyMode}";

                // Set tooltip text
                string modeText = _baseMode switch
                {
                    HelperMode.Mouse => "滑鼠 (Mouse)",
                    HelperMode.Gamepad => "手把 (Gamepad)",
                    HelperMode.Auto => "自動 (Auto)",
                    _ => "未知"
                };

                string activeStateText = _mappingActive ? "映射中 (Active)" : (_manualSuspend ? "手動暫停 (Paused)" : "暫停映射 (Suspended)");
                string activeProc = GetActiveProcessName();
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
                _config.KeyMode = _config.KeyMode.Equals("ArrowKeys", StringComparison.OrdinalIgnoreCase) ? "WASD" : "ArrowKeys";
                ApplyModeMappings(_config);
                SaveConfiguration();
                UpdateTrayUI();
            }

            private void OpenConfigFile(object? sender, EventArgs e)
            {
                try
                {
                    System.Diagnostics.Process.Start("notepad.exe", ConfigFilePath);
                }
                catch { }
            }

            private void ExitApp(object? sender, EventArgs e)
            {
                Shutdown();
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                Application.Exit();
            }
        }

        #endregion
    }
}
