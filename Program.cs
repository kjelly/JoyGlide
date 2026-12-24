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
        public const string ConfigFileName = "config.json";
        public const string LearnedConfigFileName = "config.learned.json";

        // Unified per-user config location.  Previously the config lived next to
        // the executable, which meant every build/publish folder had its own copy
        // (bin/Debug, bin/Release, publish, …) and edits to one never reached the
        // others.  All reads/writes now go through a single canonical file so the
        // same settings apply no matter where the exe is launched from.
        private static readonly string ConfigDir =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "JoyGlide");
        internal static readonly string ConfigFilePath = Path.Combine(ConfigDir, ConfigFileName);
        internal static readonly string LearnedConfigFilePath = Path.Combine(ConfigDir, LearnedConfigFileName);
        private static bool _configLocationReady = false;
        internal static volatile AppConfig _config = new AppConfig();
        // Machine-learned values (stick drift offsets + per-source reach) live in their
        // own file so the user-editable config.json stays clean and reviewable in
        // version control.  See Config/LearnedConfig.cs.
        internal static LearnedConfig _learned = new LearnedConfig();

        // Snapping state (Left Stick)
        private static Direction _currentDir = Direction.None;
        private static AxisPreference _lockedAxis = AxisPreference.None;
        private static DateTime _lastEventTime = DateTime.MinValue;
        private static bool _isRepeating = false;

        internal static volatile bool _running = true;
        internal static volatile bool _mappingActive = true;
        internal static bool _pointerOnly;
        internal static HelperMode _baseMode = HelperMode.Auto;
        internal static HelperMode _lastResolvedMode = HelperMode.Auto;
        private static string _lastActiveProcess = "";
        private static bool _lastOskVisible;

        internal static bool _manualSuspend = false;

        // Hotkey trigger variables
        // TickCount64 when Start+Back were first seen held together; 0 = not held.
        private static long _hotkeyHoldStartMs = 0;
        private static bool _hotkeyTriggered = false;

        // Button tracking
        private static readonly Dictionary<string, bool> _prevButtonStates = new();

        // DPad debounce (filters transient diagonals — see DpadDebouncer / ProcessButtons).
        private static readonly DpadDebouncer _dpadDebouncer = new();

        // Track which mapping was resolved on press to release it safely
        private static readonly Dictionary<string, ButtonAction> _activeButtonMappings = new();

        // Track last release time per button for double-tap detection
        private static readonly Dictionary<string, DateTime> _buttonLastReleaseTime = new();
        private static ushort _dpadLockedDirection = 0;

        // Button repeating (Turbo / Scroll repeat)
        private static string? _repeatingButtonName = null;
        private static bool _repeatingButtonLayer2;
        private static DateTime _buttonLastEventTime = DateTime.MinValue;
        private static bool _buttonIsRepeating = false;

        // UI Synchronization
        internal static SynchronizationContext? _uiSyncContext;
        internal static TrayApplicationContext? _trayContext;
        private static Thread? _pollingThread;
        private static System.Management.ManagementEventWatcher? _wmiWatcher;

        // Coalesced config writes.  SaveConfiguration() (called from many places,
        // including the per-frame StickRangeCalibrator.LearnedMaxChanged event) only
        // marks the in-memory config as dirty; the actual disk write is performed by
        // FlushPendingConfigSave(), which PollControllerLoop invokes on a fixed cadence
        // (see ConfigFlushIntervalMs).  This collapses bursts of changes (e.g. a stick
        // calibration that climbs through several plateaus in a second) into a single
        // full-config rewrite, and stops the config file from being thrashed on disk
        // every time the calibrator learns a new reach.
        private static readonly object _configSaveLock = new();
        private static volatile bool _configDirty = false;
        private static long _configDirtySinceTickMs = 0;
        private const int ConfigFlushIntervalMs = 250;
        // The last mtime we observed for ConfigFilePath on disk, used by
        // PollControllerLoop to detect external modifications.  Promoted to a static
        // field so FlushPendingConfigSave can refresh it after a coalesced write and
        // avoid the loop re-reading the file we just wrote.
        internal static DateTime _lastConfigWriteTime = DateTime.MinValue;

        // Parallel coalesced-write state for the learned-config file.  Completely
        // independent of the user-config dirty flag above: writing the learned file
        // never marks the user config dirty, and vice-versa.  The two files are
        // flushed by the same PollControllerLoop tick.
        private static readonly object _learnedSaveLock = new();
        private static volatile bool _learnedDirty = false;
        private const int LearnedFlushIntervalMs = 250;
        internal static DateTime _lastLearnedConfigWriteTime = DateTime.MinValue;

        // Switch Pro Controller Native HID State
        private static Thread? _switchListenerThread;
        private static readonly object _switchStateLock = new();
        private static XInputNative.XINPUT_STATE _switchState = default;
        internal static bool _switchStateConnected = false;
        private static DateTime _lastSwitchActiveTime = DateTime.MinValue;
        private static byte _switchPacketNumber = 0;

        // Per-source gyro post-processing (acceleration, smoothing, sub-pixel).
        private static readonly GyroPipeline _switchGyroPipeline = new();
        private static readonly GyroPipeline _allyGyroPipeline = new();
        // Switch-Pro gyro raw LSB -> deg/s (default ±2000 dps over int16).
        private const double SwitchDpsPerLsb = 0.06103;
        // Raw-unit stillness window for continuous auto-calibration (~5 deg/s).
        private const double SwitchStillRaw = 80.0;
        // Set from the tray menu to force the Switch-Pro gyro to recalibrate its bias.
        private static volatile bool _switchGyroRecalibrate = false;

        /// <summary>Per-app gyro sensitivity multiplier for the focused process (1.0 if none).</summary>
        private static double GetGyroAppSensitivity()
        {
            if (_config.AppSpecificGyroSensitivity == null || _config.AppSpecificGyroSensitivity.Count == 0)
                return 1.0;
            string p = GetActiveProcessName().ToLower();
            return !string.IsNullOrEmpty(p) && _config.AppSpecificGyroSensitivity.TryGetValue(p, out double m) ? m : 1.0;
        }

        /// <summary>Force the Switch-Pro gyro to recapture its rest bias on the next samples.</summary>
        internal static void RequestGyroRecalibration()
        {
            _switchGyroRecalibrate = true;
            _switchGyroPipeline.Reset();
            _allyGyroPipeline.Reset();
            Log("[Gyro] Recalibration requested.");
        }

        private static DateTime _lastOskLogTime = DateTime.MinValue;
        private static bool _lastLoggedOskState = false;
        private static bool _keyboardOverrideActive = false;
        private static byte _modeBeforeKeyboardOverride = 3;
        private static byte _currentLtVal = 0;
        private static byte _currentRtVal = 0;
        // Which path is currently feeding controller input, so an XInput<->DInput
        // mode flip (e.g. the Ally dropping out of Gamepad mode) is visible in the log.
        private static string _lastInputSource = "";
        // Throttle for the heavy diagnostic snapshot taken on source transitions.
        private static long _lastCtrlDiagMs = -100000;
        // Per-trigger state that abstracts analog-vs-digital trigger hardware so LT
        // and RT behave identically across controllers (see TriggerState). On a
        // digital trigger (Switch ZL/ZR) intensity is graduated by hold-time and the
        // hard zone becomes a dwell.
        private static readonly TriggerState _ltTrigger = new();
        private static readonly TriggerState _rtTrigger = new();
        private const double LtAbsFloorMs = 8.0; // hard floor on any repeat interval

        // Layer 2 (held by LB) — switches button lookup to Layer2Mappings / AppSpecificLayer2Mappings.
        // Layer 2 activates after a 300 ms hold; a quicker tap triggers ShowQuickActions instead.
        private static bool _layer2Active = false;
        private static DateTime _lbPressStart = DateTime.MinValue;
        private static DateTime _lastLbReleaseTime = DateTime.MinValue;
        private static bool _lbComboTriggered = false;
        private static long _lbPressTickMs;
        private static bool _l2TaskSwitcherOpen = false;

        // Track modifier VKs held by Layer 2 combos so they stay down until LB is released
        private static readonly HashSet<ushort> _layer2HeldModifiers = new();

        private static readonly HashSet<string> _layer2Eligible = new()
        {
            "A", "B", "X", "Y", "RB",
            "DPadUp", "DPadDown", "DPadLeft", "DPadRight",
            "DPadLeftUp", "DPadLeftDown", "DPadRightUp", "DPadRightDown"
        };

        // Right Stick (Scroll/Precision modes removed ??Layer 2 flag is driven directly by LB hold)
        private static DateTime _rStickPushStartTime = DateTime.MinValue;
        private static double _smoothedMoveX = 0.0;
        private static double _smoothedMoveY = 0.0;
        // Per-source stick range normalizers. Each controller is rescaled to
        // the canonical ±32767 full-scale at the source (before MergeState), so the
        // downstream stick math is device-independent. See StickRangeCalibrator.
        private static readonly StickRangeCalibrator _xinputRStickCal = new();
        private static readonly StickRangeCalibrator _switchRStickCal = new();
        private static readonly Dictionary<Guid, StickRangeCalibrator> _dinputRStickCals = new();

        private static readonly StickRangeCalibrator _xinputLStickCal = new();
        private static readonly StickRangeCalibrator _switchLStickCal = new();
        private static readonly Dictionary<Guid, StickRangeCalibrator> _dinputLStickCals = new();
        private static DateTime _lastStickProcessTime = DateTime.MinValue;


        // Best-effort cursor position tracker. JoyGlide itself never sets the
        // cursor (the OS does, after our MoveMouse input is delivered), so we
        // can only update this by reading GetCursorPos at strategic points
        // (controller tick + when the OSK appears/moves). Used by the OSK
        // cursor-precision slowdown to decide whether the mouse is currently
        // over the on-screen keyboard rect.
        private static int _cursorX = 0;
        private static int _cursorY = 0;
        private static bool _cursorPosKnown = false;

        // ── Layer 2 Stick Gesture state (mouse-gesture style) ────────────────
        internal static StickGestureOverlay? _stickGestureOverlay = null;

        private enum GesturePhase { Idle, Active }
        private class StickGestureState
        {
            public readonly GestureReleaseGate ReleaseGate = new();
            public GesturePhase Phase = GesturePhase.Idle;
            public Direction CurrentDir = Direction.None;
            public Direction PrevDir = Direction.None; // last segment appended to history
            public float LastNx = 0f;                  // last normalised X (deadzone-corrected)
            public float LastNy = 0f;
            // Ordered direction sequence for the current stroke (no consecutive
            // duplicates) — matched against the multi-segment gesture maps on commit.
            public readonly List<Direction> Sequence = new();
            public float PeakNx = 0f;
            public float PeakNy = 0f;
            public double PeakMag = 0.0;
        }
        private static readonly StickGestureState _lStickGesture = new();
        private static readonly StickGestureState _rStickGesture = new();

        // Sub-pixel accumulation & Inertia state
        private static double _remainderX = 0.0;
        private static double _remainderY = 0.0;
        private static bool _isInertiaActive = false;
        private static double _inertiaVelocityX = 0.0;
        private static double _inertiaVelocityY = 0.0;
        private static DateTime _inertiaLastTime = DateTime.MinValue;

        // DInput fallback for Bluetooth controllers that don't speak XInput
        private static readonly List<DInputDevice> _diDevices = new();
        private static int _dinputDeadzone = 4000;
        private static DInputDevice.AxisSource _diMapLX = DInputDevice.AxisSource.X;
        private static DInputDevice.AxisSource _diMapLY = DInputDevice.AxisSource.Y;
        private static DInputDevice.AxisSource _diMapRX = DInputDevice.AxisSource.Z;
        private static DInputDevice.AxisSource _diMapRY = DInputDevice.AxisSource.Rz;
        private static DInputDevice.AxisSource _diMapLT = DInputDevice.AxisSource.None;
        private static DInputDevice.AxisSource _diMapRT = DInputDevice.AxisSource.None;
        private static bool _diTrigCombined = false;
        private static DateTime _lastDInputScanTime = DateTime.MinValue;
        private static readonly ControllerPollingPolicy ControllerPolling = new();

        // Stick calibration
        private static volatile bool _calibrating = false;
        private static int _calibrateCount = 0;
        private static long _calibrateSumRX = 0, _calibrateSumRY = 0;
        private static long _calibrateSumLX = 0, _calibrateSumLY = 0;

        // Quick Action Overlay state
        internal static QuickActionOverlay? _quickActionOverlay;
        internal static Layer2HintOverlay? _l2HintOverlay = null;
        internal static volatile bool _quickActionOverlayVisible = false;
        private static volatile bool _xboxLauncherOpen;
        public static IntPtr TrayWindowHandle = IntPtr.Zero;
        private static bool _ovPrevUp, _ovPrevDown, _ovPrevLeft, _ovPrevRight, _ovPrevA, _ovPrevB;

        // Custom Keyboard Overlay state
        internal static CustomKeyboardOverlay? _customKeyboardOverlay;
        internal static volatile bool _customKeyboardOverlayVisible = false;
        private static bool _ckPrevUp, _ckPrevDown, _ckPrevLeft, _ckPrevRight, _ckPrevA, _ckPrevB, _ckPrevX, _ckPrevY;
        private static DateTime _ckLastRepeatTime = DateTime.MinValue;
        private static string? _ckActiveRepeatKey = null;
        private static DateTime _ckRepeatStartTime = DateTime.MinValue;
        private static int _ckPrevRing = -1;
        private static int _ckPrevSector = -1;
        private static bool _ckPrevShiftActive = false;
        private static bool _ckRbReleased = true;


        // Live controller status (for visual monitor)
        internal static short LiveLX = 0;
        internal static short LiveLY = 0;
        internal static short LiveRX = 0;
        internal static short LiveRY = 0;
        internal static byte LiveLT = 0;
        internal static byte LiveRT = 0;
        internal static double LiveGyroPitch = 0.0;
        internal static double LiveGyroRoll = 0.0;
        internal static double LiveGyroYaw = 0.0;

        // Switch Pro Controller Battery tracking
        internal static int _switchBatteryPercentage = 100;
        internal static string _switchBatteryLevelText = "滿電量 (Full)";
        internal static bool _switchBatteryCharging = false;

        private static readonly object _logLock = new object();
        // Lives beside config.json in %APPDATA%\JoyGlide. It used to be relative to
        // the working directory, which scattered a separate log into every folder
        // the exe was started from (project root, bin\Release, ...).
        internal static readonly string LogFilePath = Path.Combine(ConfigDir, "helper_log.txt");
        private static bool _logDirReady = false;
        // Cap the active log at ~10 MB; when exceeded, roll it to helper_log.old.txt
        // (keeping one previous file) so the log can never grow without bound the
        // way it used to (the old file reached 160+ MB and slowed the hot loop).
        private const long MaxLogBytes = 10L * 1024 * 1024;
        private static readonly BackgroundLogWriter LogWriter = new(WriteLogLine);

        internal static void Log(string message)
        {
            string formatted = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}";
            // A closed redirected console/pipe must not terminate polling,
            // its watchdog, or a timer that is reporting an input failure.
            try { Console.WriteLine(formatted); } catch { }
            LogWriter.TryWrite(formatted);
        }

        private static void WriteLogLine(string formatted)
        {
            try
            {
                lock (_logLock)
                {
                    if (!_logDirReady)
                    {
                        Directory.CreateDirectory(ConfigDir);
                        _logDirReady = true;
                    }
                    RollLogIfNeeded();
                    File.AppendAllText(LogFilePath, formatted + Environment.NewLine);
                }
            }
            catch { }
        }

        /// <summary>
        /// Verbose/diagnostic logging — only written when EnableVerboseLogging is
        /// on. Use this for any message emitted on the polling hot path so a normal
        /// session does not flood the log or pay the disk-I/O cost every tick.
        /// </summary>
        internal static void LogVerbose(string message)
        {
            if (!_config.EnableVerboseLogging) return;
            Log(message);
        }

        // Must be called while holding _logLock.
        private static void RollLogIfNeeded()
        {
            try
            {
                var fi = new FileInfo(LogFilePath);
                if (!fi.Exists || fi.Length < MaxLogBytes) return;

                string old = Path.ChangeExtension(LogFilePath, ".old.txt");
                if (File.Exists(old)) File.Delete(old);
                File.Move(LogFilePath, old);
            }
            catch { /* best-effort: never let logging break the app */ }
        }

        /// <summary>
        /// Snapshot the system state around a controller input-source transition
        /// (XInput &lt;-&gt; DInput &lt;-&gt; none). Records the foreground app, the live
        /// XInput slots, the Ally's USB driver binding + whether its XInput interface
        /// (MI_05&amp;IG_00) is still present, and which controller-grabbing programs are
        /// running — so when the Ally drops out of XInput we can see exactly what took
        /// it. Runs off the poll thread (the WMI query can take ~1s).
        /// </summary>
        internal static void CaptureControllerDiagnostics(string transition)
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine($"[CtrlDiag] ===== source transition {transition} =====");

                // Foreground app (what was focused at the moment the source changed)
                IntPtr fg = GetForegroundWindow();
                GetWindowThreadProcessId(fg, out uint fgPid);
                string fgName = "";
                try { if (fgPid != 0) fgName = System.Diagnostics.Process.GetProcessById((int)fgPid).ProcessName; } catch { }
                var titleSb = new StringBuilder(256);
                GetWindowText(fg, titleSb, titleSb.Capacity);
                sb.AppendLine($"[CtrlDiag] Foreground: pid={fgPid} name={fgName} title='{titleSb}'");

                // Live XInput slots
                var slots = new List<string>();
                for (uint i = 0; i < 4; i++)
                    slots.Add(XInputNative.XInputGetState(i, out _) == 0 ? $"#{i}=ON" : $"#{i}=off");
                sb.AppendLine("[CtrlDiag] XInput slots: " + string.Join(" ", slots));

                // Controller-grabbing programs that may have claimed the pad
                string[] suspects = { "steam", "steamwebhelper", "GameBar", "GameBarFTServer",
                    "XboxPcApp", "GameInputSvc", "gamingservices", "ArmouryCrate.Service",
                    "ArmouryCrateSE", "ArmourySwAgent", "AsusAppService", "GHelper" };
                var running = new List<string>();
                foreach (var s in suspects)
                {
                    try { if (System.Diagnostics.Process.GetProcessesByName(s).Length > 0) running.Add(s); } catch { }
                }
                sb.AppendLine("[CtrlDiag] Controller-grabber processes running: " + string.Join(", ", running));

                // PnP state of the Ally: how many interfaces are present, whether the
                // XInput interface (IG_00) survived, and what driver is bound to MI_05.
                try
                {
                    int count = 0; bool ig00 = false;
                    using (var s = new System.Management.ManagementObjectSearcher(
                        "SELECT DeviceID FROM Win32_PnPEntity WHERE DeviceID LIKE '%VID_0B05&PID_1B4C%'"))
                    {
                        foreach (System.Management.ManagementObject mo in s.Get())
                        {
                            count++;
                            string did = (mo["DeviceID"] as string) ?? "";
                            if (did.Contains("IG_00")) ig00 = true;
                        }
                    }
                    sb.AppendLine($"[CtrlDiag] Ally PnP interfaces present: {count}, XInput interface (MI_05&IG_00) present: {ig00}");

                    using (var s = new System.Management.ManagementObjectSearcher(
                        "SELECT InfName, DriverProviderName, DriverVersion FROM Win32_PnPSignedDriver WHERE DeviceID LIKE '%VID_0B05&PID_1B4C&MI_05%'"))
                    {
                        foreach (System.Management.ManagementObject mo in s.Get())
                            sb.AppendLine($"[CtrlDiag] MI_05 driver: inf={mo["InfName"]} provider={mo["DriverProviderName"]} ver={mo["DriverVersion"]}");
                    }
                }
                catch (Exception ex) { sb.AppendLine($"[CtrlDiag] PnP/WMI query failed: {ex.Message}"); }

                Log(sb.ToString().TrimEnd());
            }
            catch (Exception ex)
            {
                Log($"[CtrlDiag] capture error: {ex.Message}");
            }
        }

        private static readonly object _rumbleLock = new object();
        private static DateTime _rumbleUntil = DateTime.MinValue;

        internal static void TriggerHapticRumble(ushort leftSpeed, ushort rightSpeed, int durationMs)
        {
            if (!_config.EnableHaptics) return;

            double intensity = Math.Clamp(_config.HapticIntensity, 0.0, 1.0);
            leftSpeed = (ushort)(leftSpeed * intensity);
            rightSpeed = (ushort)(rightSpeed * intensity);

            lock (_rumbleLock)
            {
                _rumbleUntil = DateTime.UtcNow.AddMilliseconds(durationMs);
            }

            for (uint i = 0; i < 4; i++)
            {
                if (IsControllerEnabled($"XInput #{i + 1}"))
                {
                    try
                    {
                        var vib = new XInputNative.XINPUT_VIBRATION
                        {
                            wLeftMotorSpeed = leftSpeed,
                            wRightMotorSpeed = rightSpeed
                        };
                        XInputNative.XInputSetState(i, ref vib);
                    }
                    catch { }
                }
            }

            System.Threading.Tasks.Task.Run(async () =>
            {
                await System.Threading.Tasks.Task.Delay(durationMs);
                lock (_rumbleLock)
                {
                    if (DateTime.UtcNow < _rumbleUntil)
                        return;
                }
                for (uint i = 0; i < 4; i++)
                {
                    try
                    {
                        var vib = new XInputNative.XINPUT_VIBRATION { wLeftMotorSpeed = 0, wRightMotorSpeed = 0 };
                        XInputNative.XInputSetState(i, ref vib);
                    }
                    catch { }
                }
            });
        }

        public struct BatteryStatusInfo
        {
            public bool Connected;
            public string DeviceName;
            public string LevelText;
            public int Percentage;
            public bool IsCharging;
        }

        internal static BatteryStatusInfo GetCurrentBatteryStatus()
        {
            for (uint i = 0; i < 4; i++)
            {
                if (IsControllerEnabled($"XInput #{i + 1}"))
                {
                    XInputNative.XINPUT_STATE xiState;
                    if (XInputNative.XInputGetState(i, out xiState) == 0)
                    {
                        XInputNative.XINPUT_BATTERY_INFORMATION batInfo;
                        if (XInputNative.XInputGetBatteryInformation(i, XInputNative.BATTERY_DEVTYPE_GAMEPAD, out batInfo) == 0)
                        {
                            if (batInfo.BatteryType == XInputNative.BATTERY_TYPE_DISCONNECTED)
                                continue;

                            var info = new BatteryStatusInfo
                            {
                                Connected = true,
                                DeviceName = $"XInput #{i + 1}"
                            };

                            if (batInfo.BatteryType == XInputNative.BATTERY_TYPE_WIRED)
                            {
                                info.LevelText = "有線連接";
                                info.Percentage = 100;
                                info.IsCharging = false;
                            }
                            else
                            {
                                info.Percentage = batInfo.BatteryLevel switch
                                {
                                    XInputNative.BATTERY_LEVEL_EMPTY => 5,
                                    XInputNative.BATTERY_LEVEL_LOW => 25,
                                    XInputNative.BATTERY_LEVEL_MEDIUM => 60,
                                    XInputNative.BATTERY_LEVEL_FULL => 95,
                                    _ => -1
                                };
                                info.LevelText = batInfo.BatteryLevel switch
                                {
                                    XInputNative.BATTERY_LEVEL_EMPTY => "電量空 (Empty)",
                                    XInputNative.BATTERY_LEVEL_LOW => "電量低 (Low)",
                                    XInputNative.BATTERY_LEVEL_MEDIUM => "中等 (Medium)",
                                    XInputNative.BATTERY_LEVEL_FULL => "滿電量 (Full)",
                                    _ => "未知"
                                };
                            }
                            return info;
                        }
                    }
                }
            }

            if (_switchStateConnected)
            {
                return new BatteryStatusInfo
                {
                    Connected = true,
                    DeviceName = "Switch Pro (HID)",
                    LevelText = _switchBatteryLevelText,
                    Percentage = _switchBatteryPercentage,
                    IsCharging = _switchBatteryCharging
                };
            }

            return new BatteryStatusInfo { Connected = false, DeviceName = "無控制器" };
        }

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

        internal static readonly Dictionary<string, ushort> XInputButtons = new()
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
            _prevButtonStates["LT"] = false;
            _prevButtonStates["LT_Hard"] = false;
            _prevButtonStates["RT"] = false;
            _prevButtonStates["RT_Hard"] = false;
            // Diagonal DPad combinations
            _prevButtonStates["DPadLeftUp"] = false;
            _prevButtonStates["DPadLeftDown"] = false;
            _prevButtonStates["DPadRightUp"] = false;
            _prevButtonStates["DPadRightDown"] = false;

            // Wire up static stick range calibrator events to auto-save learned reach values
            _xinputRStickCal.LearnedMaxChanged += val =>
            {
                if (_learned.RStickRangeXInput != val)
                {
                    _learned.RStickRangeXInput = val;
                    SaveLearnedConfiguration();
                }
            };
            _switchRStickCal.LearnedMaxChanged += val =>
            {
                if (_learned.RStickRangeSwitch != val)
                {
                    _learned.RStickRangeSwitch = val;
                    SaveLearnedConfiguration();
                }
            };
            _xinputLStickCal.LearnedMaxChanged += val =>
            {
                if (_learned.LStickRangeXInput != val)
                {
                    _learned.LStickRangeXInput = val;
                    SaveLearnedConfiguration();
                }
            };
            _switchLStickCal.LearnedMaxChanged += val =>
            {
                if (_learned.LStickRangeSwitch != val)
                {
                    _learned.LStickRangeSwitch = val;
                    SaveLearnedConfiguration();
                }
            };
        }


        [STAThread]
        static void Main(string[] args)
        {
            // An elevated replacement waits for the old poller to release keys
            // before the normal single-instance takeover can terminate it.
            if (args.Length == 2 && args[0] == "--wait-for-exit" && int.TryParse(args[1], out int previousPid) && previousPid != Environment.ProcessId)
            {
                try { using var previous = System.Diagnostics.Process.GetProcessById(previousPid); previous.WaitForExit(5000); }
                catch (ArgumentException) { /* The old instance already exited. */ }
            }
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

            // Load Configuration.  LoadConfiguration() internally also calls
            // LoadLearnedConfiguration() right before seeding the calibrators, so we
            // do NOT call it again here — that would just re-read the same file and
            // log twice.  Stick drift offsets + per-source reach plateaus therefore
            // live entirely in config.learned.json and never touch config.json.
            LoadConfiguration();
            Log("Configuration loaded successfully.");

            // Setup WMI event subscription for ASUS ACPI keys
            SetupAsusWmiEvents();

            // Setup process-wide exit hooks to release keys on shutdown
            AppDomain.CurrentDomain.ProcessExit += (sender, e) => Shutdown();

            // Install low-level keyboard hook (must be on the STA/UI thread)
            InstallKeyboardHook();

            // Run Windows Forms Application Context for System Tray
            var context = new TrayApplicationContext();
            _trayContext = context;

            // Start the background controller polling loop
            _pollingThread = new Thread(PollControllerLoop);
            _pollingThread.IsBackground = true;
            ShutdownFlow.PollingStarted();
            _pollingThread.Start();
            Log("Controller polling thread started.");

            // Watchdog: if the polling thread ever dies despite per-iteration
            // recovery, restart it automatically so key mapping comes back on its
            // own instead of forcing the user to restart the whole application.
            StartPollWatchdog();

            // Start the background HID listener thread
            _hidListenerThread = new Thread(ListenAsusHidLoop);
            _hidListenerThread.IsBackground = true;
            _hidListenerThread.Start();
            Log("ASUS HID listener thread started.");

            // Start the background Switch Pro HID listener thread
            _switchListenerThread = new Thread(ListenSwitchProHidLoop);
            _switchListenerThread.IsBackground = true;
            _switchListenerThread.Start();
            Log("Switch Pro HID listener thread started.");

            Application.Run(context);
            Shutdown();
        }

        private static short MergeAxis(short val1, short val2)
        {
            return Math.Abs((int)val1) >= Math.Abs((int)val2) ? val1 : val2;
        }

        private static byte MergeTrigger(byte val1, byte val2)
        {
            return Math.Max(val1, val2);
        }

        private static void MergeState(ref XInputNative.XINPUT_STATE target, in XInputNative.XINPUT_STATE source)
        {
            target.Gamepad.wButtons |= source.Gamepad.wButtons;
            target.Gamepad.bLeftTrigger = MergeTrigger(target.Gamepad.bLeftTrigger, source.Gamepad.bLeftTrigger);
            target.Gamepad.bRightTrigger = MergeTrigger(target.Gamepad.bRightTrigger, source.Gamepad.bRightTrigger);
            target.Gamepad.sThumbLX = MergeAxis(target.Gamepad.sThumbLX, source.Gamepad.sThumbLX);
            target.Gamepad.sThumbLY = MergeAxis(target.Gamepad.sThumbLY, source.Gamepad.sThumbLY);
            target.Gamepad.sThumbRX = MergeAxis(target.Gamepad.sThumbRX, source.Gamepad.sThumbRX);
            target.Gamepad.sThumbRY = MergeAxis(target.Gamepad.sThumbRY, source.Gamepad.sThumbRY);
        }

        /// <summary>
        /// Result of the poll loop's most recent background DInput scan (refreshed
        /// about every 5 s). The UI reads this instead of enumerating itself, because
        /// driver enumeration can stall during USB reconnect/resume and would freeze
        /// the tray menu or the settings window.
        /// </summary>
        internal static volatile IReadOnlyList<(Guid Guid, string Name)> KnownDInputDevices = Array.Empty<(Guid, string)>();

        private static Thread? _pollWatchdogThread;
        private static readonly PollingHeartbeat PollHeartbeat = new();
        internal static readonly PollingPerformance PollPerformance = new();

        /// <summary>
        /// Periodically verifies the controller polling thread is still alive and
        /// restarts it if it has died. Defence-in-depth on top of the per-iteration
        /// recovery inside PollControllerLoop: even a catastrophic failure can no
        /// longer leave key mapping permanently dead until an app restart.
        /// </summary>
        private static void StartPollWatchdog()
        {
            _pollWatchdogThread = new Thread(() =>
            {
                while (_running)
                {
                    try
                    {
                        Thread.Sleep(2000);
                        if (!_running || ShutdownFlow.IsRequested) break;

                        var t = _pollingThread;
                        if (t != null && !t.IsAlive)
                        {
                            Log("[Watchdog] Polling thread is not alive — restarting it.");
                            try { TransitionTo(Direction.None); } catch { }
                            try { ReleaseAllButtons(); } catch { }
                            var restarted = new Thread(PollControllerLoop) { IsBackground = true };
                            _pollingThread = restarted;
                            ShutdownFlow.PollingStarted();
                            restarted.Start();
                            Log("[Watchdog] Polling thread restarted.");
                        }
                        else if (t?.IsAlive == true && PollHeartbeat.TryReportStall(Environment.TickCount64, 5000) is { } stalled)
                        {
                            Log($"[Watchdog] Polling stalled ({stalled}). Queuing input reset on recovery.");
                            // Do not mutate collections or launch another polling thread
                            // while the original thread may still be inside a driver call.
                            PostInputCommand(() =>
                            {
                                TransitionTo(Direction.None);
                                ReleaseAllButtons();
                                Log("[Watchdog] Polling resumed; input state reset.");
                            });
                            _uiSyncContext?.Post(_ => _trayContext?.ShowPollingStallNotification(), null);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log($"[Watchdog] error: {ex.Message}");
                    }
                }
            })
            { IsBackground = true };
            _pollWatchdogThread.Start();
        }

        private static void PollControllerLoop()
        {
            try
            {
                // Initialise the mtime watermarks from disk; the flush helpers will
                // keep these up to date as they write.  Declared as fields so the
                // static flushes can refresh them.
                _lastConfigWriteTime = File.Exists(ConfigFilePath) ? File.GetLastWriteTime(ConfigFilePath) : DateTime.MinValue;
                _lastLearnedConfigWriteTime = File.Exists(LearnedConfigFilePath) ? File.GetLastWriteTime(LearnedConfigFilePath) : DateTime.MinValue;
                DateTime lastGHelperCheck = DateTime.MinValue;
                var xboxMode = new XboxModeMonitor(Log);
                using var composition = new XboxCursorComposition(new DesktopColorEffect(), Log);
                var inputGate = new XboxInputGate();
                bool rawRequested = false;
                DateTime lastBatteryCheck = DateTime.MinValue;
                bool lastLowBatteryNotified = false;
                long lastConfigFlushTickMs = 0;
                long lastLearnedFlushTickMs = 0;
                long lastConfigCheckTickMs = Environment.TickCount64 - ConfigFlushIntervalMs;
                System.Threading.Tasks.Task<List<(Guid Guid, string Name)>>? dinputScan = null;

                while (_running)
                {
                    long iterationStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    try
                    {
                    PollHeartbeat.Progress(Environment.TickCount64, "UI commands/configuration");
                    DrainInputCommands();
                    if (!_running) break;
                    // File metadata checks need not run at the controller's 100 Hz.
                    long pollTickMs = Environment.TickCount64;
                    bool xbox = xboxMode.Poll(pollTickMs);
                    if (xbox != rawRequested)
                    {
                        rawRequested = xbox;
                        _uiSyncContext?.Post(_ => _trayContext?.GamepadWindow.SetEnabled(xbox), null);
                    }
                    if (pollTickMs - lastConfigCheckTickMs >= ConfigFlushIntervalMs)
                    {
                        lastConfigCheckTickMs = pollTickMs;
                        // 1. Check if config file was modified externally
                        if (File.Exists(ConfigFilePath))
                        {
                            var writeTime = File.GetLastWriteTime(ConfigFilePath);
                            if (writeTime > _lastConfigWriteTime)
                            {
                                LoadConfiguration();
                                _lastConfigWriteTime = writeTime;
                                _uiSyncContext?.Post(o => _trayContext?.UpdateTrayUI(), null);
                            }
                        }

                        // Pick up external calibration edits independently.
                        if (File.Exists(LearnedConfigFilePath))
                        {
                            var writeTime = File.GetLastWriteTime(LearnedConfigFilePath);
                            if (writeTime > _lastLearnedConfigWriteTime)
                            {
                                LoadLearnedConfiguration();
                                _lastLearnedConfigWriteTime = writeTime;
                                ConfigureCalibrators();
                            }
                        }
                    }

                    // 2. Poll GHelper mode and state (every 200ms)
                    PollHeartbeat.Progress(Environment.TickCount64, "GHelper/battery");
                    if ((DateTime.UtcNow - lastGHelperCheck).TotalMilliseconds >= 200)
                    {
                        UpdateGHelperStatus();
                        lastGHelperCheck = DateTime.UtcNow;
                    }

                    // 2b. Poll battery status (every 30 seconds)
                    if ((DateTime.UtcNow - lastBatteryCheck).TotalSeconds >= 30)
                    {
                        lastBatteryCheck = DateTime.UtcNow;
                        var battery = GetCurrentBatteryStatus();
                        if (battery.Connected)
                        {
                            if (battery.Percentage > 0 && battery.Percentage <= 20 && !battery.IsCharging)
                            {
                                if (!lastLowBatteryNotified)
                                {
                                    lastLowBatteryNotified = true;
                                    _uiSyncContext?.Post(o => _trayContext?.ShowLowBatteryNotification(battery.DeviceName, battery.LevelText, battery.Percentage), null);
                                }
                            }
                            else
                            {
                                lastLowBatteryNotified = false;
                            }
                        }
                        else
                        {
                            lastLowBatteryNotified = false;
                        }
                        _uiSyncContext?.Post(o => _trayContext?.UpdateTrayUI(), null);
                    }

                    // 3. Read Controller State from all connected controllers
                    PollHeartbeat.Progress(Environment.TickCount64, "controller drivers");
                    XInputNative.XINPUT_STATE state = default;
                    bool connected = false;

                    // --- Read from all XInput controllers ---
                    for (uint i = 0; i < 4; i++)
                    {
                        if (IsControllerEnabled($"XInput #{i + 1}") && ControllerPolling.ShouldPoll(i, pollTickMs))
                        {
                            bool slotConnected = XInputNative.XInputGetState(i, out var xiState) == 0;
                            ControllerPolling.Record(i, slotConnected, pollTickMs);
                            if (slotConnected)
                            {
                                if (!connected)
                                {
                                    state = xiState;
                                    connected = true;
                                }
                                else
                                {
                                    MergeState(ref state, xiState);
                                }
                            }
                        }
                    }

                    // Xbox mode may keep XInput connected while returning only zeros
                    // to background apps. Substitute one report, never merge two
                    // copies of the same controller. All foreground gates run below.
                    bool allyRaw = false;
                    if (xbox && connected && IsControllerEnabled("XInput #1") &&
                        _trayContext?.GamepadWindow is { } gamepadWindow)
                    {
                        allyRaw = gamepadWindow.TrySubstitute(ref state.Gamepad);
                    }

                    // Normalize the XInput right stick to the canonical full-scale at
                    // the source, before any DInput/Switch state is merged in.
                    if (connected)
                    {
                        var (nlx, nly) = _xinputLStickCal.Normalize(state.Gamepad.sThumbLX, state.Gamepad.sThumbLY);
                        state.Gamepad.sThumbLX = nlx;
                        state.Gamepad.sThumbLY = nly;

                        var (nrx, nry) = _xinputRStickCal.Normalize(state.Gamepad.sThumbRX, state.Gamepad.sThumbRY);
                        state.Gamepad.sThumbRX = nrx;
                        state.Gamepad.sThumbRY = nry;
                    }

                    // Snapshot whether XInput supplied a controller this tick (before
                    // DInput/Switch can also set `connected`), plus a flag the DInput
                    // loop sets when it actually reads the Ally. Together they tell us
                    // which path is live so we can log XInput<->DInput source switches.
                    bool xinputConnected = connected;
                    bool allyViaDInput = false;

                    // --- Read from DInput controllers ---
                    if (dinputScan == null && (DateTime.UtcNow - _lastDInputScanTime).TotalSeconds >= 5)
                    {
                        _lastDInputScanTime = DateTime.UtcNow;
                        // Driver enumeration can stall during USB reconnect/resume.
                        // Keep polling existing controllers while it runs.
                        dinputScan = System.Threading.Tasks.Task.Run(DInputDevice.EnumerateDevices);
                    }
                    if (dinputScan?.IsCompleted == true)
                    {
                        var completedScan = dinputScan;
                        dinputScan = null;
                        var activeDInputDevices = completedScan.GetAwaiter().GetResult();
                        KnownDInputDevices = activeDInputDevices;
                        DInputDevice.ForgetPhantomsExcept(activeDInputDevices.Select(x => x.Guid));

                        lock (_diDevices)
                        {
                            // 1. Remove disconnected devices
                            for (int d = _diDevices.Count - 1; d >= 0; d--)
                            {
                                var dev = _diDevices[d];
                                if (!activeDInputDevices.Any(x => x.Guid == dev.Guid))
                                {
                                    Log($"[DInput] Device removed: \"{dev.ProductName}\" ({dev.Guid})");
                                    dev.Dispose();
                                    _diDevices.RemoveAt(d);
                                }
                            }

                            // 2. Add new devices (excluding ROG Ally built-in gamepad to avoid double-processing)
                            foreach (var info in activeDInputDevices)
                            {
                                if (_diDevices.Any(x => x.Guid == info.Guid))
                                    continue;

                                // The ROG Ally built-in gamepad normally arrives via
                                // XInput; when it does, it ALSO enumerates here as a
                                // DInput device, so we skip it to avoid double input.
                                // BUT when the Ally is in a mode where XInput sees nothing
                                // (every slot returns ERROR_DEVICE_NOT_CONNECTED), DInput
                                // is the ONLY way to read it — skipping unconditionally
                                // then leaves the controller completely dead and no key
                                // mapping fires. So only skip the Ally while an XInput
                                // controller is actually connected this tick; otherwise
                                // fall through and read it via DInput.
                                bool isAlly = info.Name.Contains("ROG Xbox Ally", StringComparison.OrdinalIgnoreCase) ||
                                              info.Name.Contains("Asus Xbox", StringComparison.OrdinalIgnoreCase);
                                if (isAlly && xinputConnected)
                                {
                                    continue;
                                }

                                // Skip Switch Pro Controller if native HID is active
                                if (_switchStateConnected &&
                                    (info.Name.Contains("Wireless Gamepad", StringComparison.OrdinalIgnoreCase) ||
                                     info.Name.Contains("Switch", StringComparison.OrdinalIgnoreCase) ||
                                     info.Name.Contains("Pro Controller", StringComparison.OrdinalIgnoreCase)))
                                {
                                    continue;
                                }

                                var newDev = new DInputDevice();
                                if (newDev.Initialize(info.Guid, info.Name))
                                {
                                    Log($"[DInput] Game controller \"{info.Name}\" successfully initialized.");
                                    _diDevices.Add(newDev);
                                }
                                else
                                {
                                    newDev.Dispose();
                                }
                            }
                        }
                    }

                    // Poll all active DInput devices and merge their state
                    lock (_diDevices)
                    {
                        for (int d = _diDevices.Count - 1; d >= 0; d--)
                        {
                            var dev = _diDevices[d];

                            // Skip and remove DInput representation of Switch Pro Controller if native HID is active
                            if (_switchStateConnected &&
                                (dev.ProductName.Contains("Wireless Gamepad", StringComparison.OrdinalIgnoreCase) ||
                                 dev.ProductName.Contains("Switch", StringComparison.OrdinalIgnoreCase) ||
                                 dev.ProductName.Contains("Pro Controller", StringComparison.OrdinalIgnoreCase)))
                            {
                                Log($"[DInput] Skipping and removing DInput device \"{dev.ProductName}\" ({dev.Guid}) because native Switch Pro HID is active.");
                                dev.Dispose();
                                _diDevices.RemoveAt(d);
                                continue;
                            }

                            if (!IsControllerEnabled($"DInput: {dev.Guid}"))
                            {
                                continue;
                            }

                            // If the Ally has (re)entered XInput/Gamepad mode this tick,
                            // it is already being read via XInput above. Don't also read
                            // its lingering DInput interfaces or every input doubles.
                            if (dev.IsAsusAllyController && xinputConnected)
                            {
                                continue;
                            }

                            var diState = dev.GetState(
                                _dinputDeadzone,
                                _diMapLX, _diMapLY,
                                _diMapRX, _diMapRY,
                                _diMapLT, _diMapRT,
                                _diTrigCombined);

                            if (diState.Connected)
                            {
                                if (dev.IsAsusAllyController) allyViaDInput = true;
                                XInputNative.XINPUT_STATE diStateConverted = default;
                                if (!_dinputLStickCals.TryGetValue(dev.Guid, out var diLCal))
                                {
                                    diLCal = new StickRangeCalibrator();
                                    ConfigureCalibrator(diLCal);
                                    string guidStr = dev.Guid.ToString();
                                    if (_learned.LStickRangeDInput.TryGetValue(guidStr, out double savedMax))
                                    {
                                        diLCal.Seed(savedMax);
                                    }
                                    diLCal.LearnedMaxChanged += val =>
                                    {
                                        // Symmetric with the XInput/Switch handlers above:
                                        // skip the write when the persisted value is already
                                        // up to date, so a coalesced/duplicate event does
                                        // not trigger a redundant learned-config rewrite.
                                        if (!_learned.LStickRangeDInput.TryGetValue(guidStr, out double cur) || cur != val)
                                        {
                                            _learned.LStickRangeDInput[guidStr] = val;
                                            SaveLearnedConfiguration();
                                        }
                                    };
                                    _dinputLStickCals[dev.Guid] = diLCal;
                                }
                                var (diNlx, diNly) = diLCal.Normalize(diState.sThumbLX, diState.sThumbLY);
                                diStateConverted.Gamepad.sThumbLX = diNlx;
                                diStateConverted.Gamepad.sThumbLY = diNly;

                                // Normalize this DInput pad's right stick to the canonical
                                // full-scale at the source (own calibrator per device GUID).
                                if (!_dinputRStickCals.TryGetValue(dev.Guid, out var diCal))
                                {
                                    diCal = new StickRangeCalibrator();
                                    ConfigureCalibrator(diCal);
                                    string guidStr = dev.Guid.ToString();
                                    if (_learned.RStickRangeDInput.TryGetValue(guidStr, out double savedMax))
                                    {
                                        diCal.Seed(savedMax);
                                    }
                                    diCal.LearnedMaxChanged += val =>
                                    {
                                        // Symmetric with the XInput/Switch handlers above:
                                        // skip the write when the persisted value is already
                                        // up to date, so a coalesced/duplicate event does
                                        // not trigger a redundant learned-config rewrite.
                                        if (!_learned.RStickRangeDInput.TryGetValue(guidStr, out double cur) || cur != val)
                                        {
                                            _learned.RStickRangeDInput[guidStr] = val;
                                            SaveLearnedConfiguration();
                                        }
                                    };
                                    _dinputRStickCals[dev.Guid] = diCal;
                                }
                                var (diNrx, diNry) = diCal.Normalize(diState.sThumbRX, diState.sThumbRY);
                                diStateConverted.Gamepad.sThumbRX = diNrx;
                                diStateConverted.Gamepad.sThumbRY = diNry;

                                diStateConverted.Gamepad.wButtons = diState.wButtons;
                                diStateConverted.Gamepad.bLeftTrigger = diState.bLeftTrigger;
                                diStateConverted.Gamepad.bRightTrigger = diState.bRightTrigger;

                                if (!connected)
                                {
                                    state = diStateConverted;
                                    connected = true;
                                }
                                else
                                {
                                    MergeState(ref state, diStateConverted);
                                }
                            }
                            else
                            {
                                Log($"[DInput] Device disconnected: \"{dev.ProductName}\" ({dev.Guid})");
                                dev.Dispose();
                                _diDevices.RemoveAt(d);
                                _lastDInputScanTime = DateTime.MinValue; // scan again on the next tick
                            }
                        }
                    }

                    // --- Read from Switch Pro Native HID ---
                    if (_switchStateConnected && IsControllerEnabled("Switch Pro (HID)"))
                    {
                        XInputNative.XINPUT_STATE switchStateCopy;
                        lock (_switchStateLock)
                        {
                            switchStateCopy = _switchState;
                        }

                        // Normalize the Switch Pro left and right sticks to the canonical full-scale
                        // at the source. This is what makes the Pro Controller's shorter
                        // 12-bit reach (~27000) drive the cursor at the same speed as the
                        // built-in pad's full 32767.
                        var (snlx, snly) = _switchLStickCal.Normalize(switchStateCopy.Gamepad.sThumbLX, switchStateCopy.Gamepad.sThumbLY);
                        switchStateCopy.Gamepad.sThumbLX = snlx;
                        switchStateCopy.Gamepad.sThumbLY = snly;

                        var (snrx, snry) = _switchRStickCal.Normalize(switchStateCopy.Gamepad.sThumbRX, switchStateCopy.Gamepad.sThumbRY);
                        switchStateCopy.Gamepad.sThumbRX = snrx;
                        switchStateCopy.Gamepad.sThumbRY = snry;


                        if (!connected)
                        {
                            state = switchStateCopy;
                            connected = true;
                        }
                        else
                        {
                            MergeState(ref state, switchStateCopy);
                        }
                    }

                    // Log when the live input source changes (XInput <-> DInput Ally
                    // <-> other <-> none). One line per transition, so a future mode
                    // flip is obvious in the log without flooding it every tick.
                    string inputSource = allyRaw ? "RawInput(Ally)"
                                       : xinputConnected ? "XInput"
                                       : allyViaDInput ? "DInput(Ally)"
                                       : connected ? "Other"
                                       : "None";
                    if (inputSource != _lastInputSource)
                    {
                        string transition = $"'{_lastInputSource}' -> '{inputSource}'";
                        Log($"[Source] Controller input source: {transition} (XInput={xinputConnected}, AllyDInput={allyViaDInput})");
                        _lastInputSource = inputSource;
                        // Capture a full diagnostic snapshot (foreground app, controller
                        // driver binding, suspect processes) off the poll thread so the
                        // slow PnP/WMI query never stalls input. Throttled so rapid
                        // flapping can't spam the log or the WMI subsystem.
                        long ctrlDiagNow = Environment.TickCount64;
                        if (ctrlDiagNow - _lastCtrlDiagMs >= 5000)
                        {
                            _lastCtrlDiagMs = ctrlDiagNow;
                            System.Threading.Tasks.Task.Run(() => CaptureControllerDiagnostics(transition));
                        }
                    }

                    _currentLtVal = connected ? state.Gamepad.bLeftTrigger : (byte)0;
                    _currentRtVal = connected ? state.Gamepad.bRightTrigger : (byte)0;
                    // Per-tick trigger bookkeeping (analog/digital classification +
                    // hold-time tracking) so LT and RT behave the same on every pad.
                    long triggerNowMs = Environment.TickCount64;
                    _ltTrigger.Update(_currentLtVal, _config.TriggerLightThreshold, triggerNowMs);
                    _rtTrigger.Update(_currentRtVal, _config.TriggerLightThreshold, triggerNowMs);

                    // Use the same foreground snapshot for system hotkeys and normal mappings.
                    IntPtr foreground = connected || xbox ? GetForegroundWindow() : IntPtr.Zero;
                    string activeProcess = GetForegroundApp(foreground, out var imagePath);
                    composition.Update(xbox, activeProcess, pollTickMs);
                    bool nativeXbox = ForegroundPolicy.IsXboxApp(activeProcess);

                    // 4. Check Physical Hotkey Toggle (Start + Back held for 800ms) to toggle key mapping status
                    if (connected && _config.EnableStartBackToggle)
                    {
                        bool startPressed = (state.Gamepad.wButtons & 0x0010) != 0;
                        bool backPressed = (state.Gamepad.wButtons & 0x0020) != 0;

                        if (nativeXbox)
                        {
                            _hotkeyHoldStartMs = 0;
                            _hotkeyTriggered = startPressed && backPressed;
                        }
                        else if (startPressed && backPressed)
                        {
                            // Measure wall-clock time, not loop iterations: the loop sleeps
                            // 50 ms while mapping is suspended, so a tick count made resuming
                            // take ~4 s instead of 800 ms.
                            if (_hotkeyHoldStartMs == 0) _hotkeyHoldStartMs = pollTickMs;
                            if (pollTickMs - _hotkeyHoldStartMs >= 800 && !_hotkeyTriggered)
                            {
                                _manualSuspend = !_manualSuspend;
                                _hotkeyTriggered = true;

                                // Safe reset
                                TransitionTo(Direction.None);
                                ReleaseAllButtons();

                                // Sound beep and haptic feedback
                                try
                                {
                                    Console.Beep(_manualSuspend ? 800 : 1200, 250);
                                }
                                catch { }
                                if (_config.HapticStateToggle)
                                {
                                    TriggerHapticRumble(35000, 35000, 200);
                                }

                                // Tell UI thread to update tray icon
                                _uiSyncContext?.Post(o => _trayContext?.UpdateTrayUI(), null);
                            }
                        }
                        else
                        {
                            _hotkeyHoldStartMs = 0;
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
                    PollHeartbeat.Progress(Environment.TickCount64, "mapping/output");
                    if (connected)
                    {
                        bool prevMappingActive = _mappingActive;

                        // Single OSK scan per tick. RefreshOskState() fills the
                        // cached _oskVisibleCached / _oskHitRect fields that
                        // ProcessRightStickInput / ProcessAllyGyroMouse consume
                        // for cursor-precision slowdown (AGENTS.md §1 — RStick
                        // is still the mouse, just slower over the OSK).
                        RefreshOskState();
                        // Refresh the cursor position too so the slowdown
                        // helper has a fresh sample to decide "are we over
                        // the OSK right now?". Cheap Win32 call, runs only
                        // when the OSK is actually visible (see early-out
                        // inside GetOskSpeedMultiplier).
                        if (_oskVisibleCached) RefreshCursorPos();
                        bool isOskVisible = _oskVisibleCached;
                        HelperMode resolvedMode = ResolveForegroundMode(activeProcess, isOskVisible);
                        MappingScope scope = ForegroundPolicy.Resolve(resolvedMode, _manualSuspend, xbox,
                            activeProcess, imagePath, _config, foreground, IsBorderlessFullscreen);
                        if (scope == MappingScope.Pointer && _customKeyboardOverlayVisible)
                            scope = MappingScope.Full;

                        // Check the global chord before Pointer filters out LB and View.
                        // Keep a distinct scope while the form itself has focus so a
                        // held A, LB or stick cannot spill into the launched app.
                        bool allowLauncher = xbox && scope.MapsInput() && !isOskVisible
                            && _config.EnableButtonMappings && !_customKeyboardOverlayVisible;
                        if (!allowLauncher)
                            CloseXboxLauncher();
                        else if (!_xboxLauncherOpen && !_quickActionOverlayVisible &&
                            inputGate.ShouldOpenLauncher(state.Gamepad.wButtons, scope, xbox))
                            ShowQuickActionOverlay(xboxLauncher: true);
                        if (_xboxLauncherOpen) scope = MappingScope.Launcher;

                        UpdateMappingStatus(activeProcess, isOskVisible, scope.MapsInput(),
                            resolvedMode, scope == MappingScope.Pointer);

                        // Close menus when entering game/suspended mode. Input
                        // and Layer 2 cleanup runs through ReleaseAllButtons below.
                        if (prevMappingActive && !_mappingActive && !nativeXbox)
                            _uiSyncContext?.Post(_ => _quickActionOverlay?.Close(), null);

                        bool isGamepadOverrideApp = false;
                        if (!string.IsNullOrEmpty(activeProcess) && _config.AppSpecificModes.TryGetValue(activeProcess, out var overrideModeStr))
                        {
                            if (overrideModeStr.Equals("Gamepad", StringComparison.OrdinalIgnoreCase))
                            {
                                isGamepadOverrideApp = true;
                            }
                        }
                        bool keyboardOverrideTriggered = isOskVisible || isGamepadOverrideApp;

                        if (_config.ControlHardwareMode && !nativeXbox)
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

                        LiveLX = state.Gamepad.sThumbLX;
                        LiveLY = state.Gamepad.sThumbLY;
                        LiveRX = state.Gamepad.sThumbRX;
                        LiveRY = state.Gamepad.sThumbRY;
                        LiveLT = state.Gamepad.bLeftTrigger;
                        LiveRT = state.Gamepad.bRightTrigger;

                        // Xbox owns the controller. Other games can still use global chords.
                        if (inputGate.Filter(ref state.Gamepad, _config.TriggerLightThreshold, scope, xbox))
                        {
                            TransitionTo(Direction.None);
                            ReleaseAllButtons();
                            _buttonLastReleaseTime.Clear();
                            if (nativeXbox)
                            {
                                _smoothedMoveX = _smoothedMoveY = _remainderX = _remainderY = 0;
                                _isInertiaActive = false;
                                _rStickPushStartTime = _lastStickProcessTime = DateTime.MinValue;
                                _uiSyncContext?.Post(_ =>
                                {
                                    _quickActionOverlay?.Close();
                                    _customKeyboardOverlay?.Close();
                                }, null);
                            }
                            if (_pointerOnly && _quickActionOverlayVisible)
                                _uiSyncContext?.Post(_ => _quickActionOverlay?.Close(), null);
                        }
                        bool launching = scope == MappingScope.Launcher;
                        ushort gameModeConsumedButtons = ProcessGameModeCombos(inputGate.GameButtons);

                        if (_pointerOnly || launching)
                        {
                            if (launching)
                                HandleOverlayInput(state.Gamepad.wButtons, state.Gamepad.sThumbLX, state.Gamepad.sThumbLY);
                            if (_config.EnableRightStickMouse)
                                ProcessRightStickInput(state.Gamepad.sThumbRX, state.Gamepad.sThumbRY, 0, 0);
                            if (_config.EnableButtonMappings)
                            {
                                ProcessButtonState("RB", (state.Gamepad.wButtons & XInputButtons["RB"]) != 0);
                                ProcessButtonState("RT", state.Gamepad.bRightTrigger >= _config.TriggerLightThreshold);
                            }
                            else ReleaseAllButtons();
                        }
                        else if (_mappingActive)
                        {
                            UpdateLayer2Hold(state.Gamepad.wButtons, Environment.TickCount64,
                                state.Gamepad.sThumbLX, state.Gamepad.sThumbLY,
                                state.Gamepad.sThumbRX, state.Gamepad.sThumbRY);

                            // When Layer 2 is active and stick gestures are enabled, the
                            // sticks are REPURPOSED for gesture input ??they no longer
                            // emit arrow keys or move the mouse.  ProcessStickGestures
                            // internally calls EnsureStickGestureOverlay() on first use.
                            if (_customKeyboardOverlayVisible)
                            {
                                TransitionTo(Direction.None);
                                if (_config.EnableRightStickMouse)
                                {
                                    ProcessRightStickInput(state.Gamepad.sThumbRX, state.Gamepad.sThumbRY, 0, 0);
                                }
                            }
                            else if (_layer2Active && _config.EnableStickGestures)
                            {
                                ProcessStickGestures(state.Gamepad.sThumbLX, state.Gamepad.sThumbLY,
                                                     state.Gamepad.sThumbRX, state.Gamepad.sThumbRY);
                            }
                            else
                            {
                                // Hide gesture overlay if it was previously shown.
                                if (_stickGestureOverlay != null) HideStickGestureOverlay();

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
                                    ProcessRightStickInput(state.Gamepad.sThumbRX, state.Gamepad.sThumbRY, state.Gamepad.sThumbLX, state.Gamepad.sThumbLY);
                                }
                            }

                            // ROG Ally built-in gyro fine-aim: hold LT to the bottom
                            // and tilt/turn the device to nudge the cursor. Composes
                            // on top of right-stick mouse movement.
                            ProcessAllyGyroMouse();

                            // Process Buttons mapping
                            if (_config.EnableButtonMappings)
                            {
                                ProcessButtons((ushort)(state.Gamepad.wButtons & ~gameModeConsumedButtons), state.Gamepad.bLeftTrigger, state.Gamepad.bRightTrigger, state.Gamepad.sThumbLX, state.Gamepad.sThumbLY);

                                // Handle repeating buttons
                                if (_repeatingButtonName != null)
                                {
                                    if (_activeButtonMappings.TryGetValue(_repeatingButtonName, out var mapping))
                                    {
                                        double elapsed = (DateTime.UtcNow - _buttonLastEventTime).TotalMilliseconds;
                                        double freqScale = GetLtFrequencyScale(_config.RepeatIntervalMs);
                                        double targetDelay = _config.RepeatDelayMs * freqScale;
                                        double targetInterval = _config.RepeatIntervalMs * freqScale;

                                        bool isComboRepeat = mapping.Action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase)
                                                             && mapping.ParsedVirtualKeys.Count > 0;

                                        if (isComboRepeat)
                                        {
                                            // Increase initial delay for combo presses to prevent accidental double-triggers
                                            // on quick taps (simulating standard OS keyboard auto-repeat delay ~400-500ms).
                                            targetDelay = Math.Max(targetDelay, 400);
                                            // Slightly slower interval for combos to prevent overshooting
                                            targetInterval = Math.Max(targetInterval, 100);
                                        }

                                        if (!_buttonIsRepeating)
                                        {
                                            if (elapsed >= targetDelay)
                                            {
                                                if (isComboRepeat)
                                                {
                                                    var lastVk = mapping.ParsedVirtualKeys[mapping.ParsedVirtualKeys.Count - 1];
                                                    if (_layer2Active)
                                                    {
                                                        // In Layer 2, the action key is tapped while modifiers are held down.
                                                        InputSimulator.SendKeyTap(lastVk, IsKeyExtended(lastVk));
                                                    }
                                                    else
                                                    {
                                                        // Re-press the key to trigger repeat
                                                        InputSimulator.SendKeyUp(lastVk, IsKeyExtended(lastVk));
                                                        InputSimulator.SendKeyDown(lastVk, IsKeyExtended(lastVk));
                                                    }
                                                }
                                                else
                                                {
                                                    ExecuteButtonAction(mapping, true, _repeatingButtonName ?? "");
                                                }
                                                _buttonLastEventTime = DateTime.UtcNow;
                                                _buttonIsRepeating = true;
                                            }
                                        }
                                        else
                                        {
                                            if (elapsed >= targetInterval)
                                            {
                                                if (isComboRepeat)
                                                {
                                                    var lastVk = mapping.ParsedVirtualKeys[mapping.ParsedVirtualKeys.Count - 1];
                                                    if (_layer2Active)
                                                    {
                                                        InputSimulator.SendKeyTap(lastVk, IsKeyExtended(lastVk));
                                                    }
                                                    else
                                                    {
                                                        InputSimulator.SendKeyUp(lastVk, IsKeyExtended(lastVk));
                                                        InputSimulator.SendKeyDown(lastVk, IsKeyExtended(lastVk));
                                                    }
                                                }
                                                else
                                                {
                                                    ExecuteButtonAction(mapping, true);
                                                }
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
                        CloseXboxLauncher();
                        TransitionTo(Direction.None);
                        ReleaseAllButtons();
                    }

                    // Suspended desktop profiles can still use ShowQuickActions.
                    // The Xbox app never participates in this fallback.
                    if (connected && !nativeXbox)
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
                                // Leave LB to the game or the native Xbox navigator.
                                var hwnd = GetForegroundWindow();
                                var name = GetForegroundApp(hwnd, out var path);
                                if (ForegroundPolicy.Resolve(HelperMode.Auto, false, xbox, name, path,
                                    _config, hwnd, IsBorderlessFullscreen) == MappingScope.Full)
                                    ShowQuickActionOverlay();
                            }
                            _prevButtonStates[alwaysKey] = nowPressed;
                        }
                    }

                    // Coalesced config flush: drain any pending SaveConfiguration() marks
                    // at a fixed cadence (ConfigFlushIntervalMs).  Doing it here on the
                    // polling thread keeps the writes off the input hot path and lets
                    // us collapse bursts of changes (calibrator learning, mapping edits)
                    // into a single atomic write per tick.
                    long nowMs = Environment.TickCount64;
                    if (_configDirty && nowMs - lastConfigFlushTickMs >= ConfigFlushIntervalMs)
                    {
                        FlushPendingConfigSave();
                        lastConfigFlushTickMs = nowMs;
                    }

                    // Parallel flush for the learned-config file.  Independent dirty
                    // flag, independent cadence (currently the same 250 ms).  The two
                    // files are never written by the same flush helper, so a calibrator
                    // event can never accidentally rewrite the user-edited config.json.
                    if (_learnedDirty && nowMs - lastLearnedFlushTickMs >= LearnedFlushIntervalMs)
                    {
                        FlushPendingLearnedSave();
                        lastLearnedFlushTickMs = nowMs;
                    }

                    // Slow down polling if disconnected or inactive to preserve battery
                    bool gyroActive = connected && _mappingActive &&
                        (!_config.AllyGyroRequireLtBottom || _currentLtVal >= _config.TriggerHardThreshold);
                    AllyGyro.Instance.UpdateActivity(_config.EnableAllyGyro, gyroActive);
                    PollPerformance.Record(System.Diagnostics.Stopwatch.GetElapsedTime(iterationStart).TotalMilliseconds);
                    PollHeartbeat.Progress(Environment.TickCount64, "poll wait");
                    // Use 50ms (not 200ms) so always-on buttons stay responsive even in Gamepad mode
                    Thread.Sleep((connected && _mappingActive) ? 10 : 50);
                    }
                    catch (Exception iterEx)
                    {
                        composition.Update(false, "", Environment.TickCount64);
                        // A single bad iteration — a transient P/Invoke / COM / IO
                        // failure (stale window handle, lost DInput device, slow disk,
                        // etc.) — must NOT kill the polling thread. Previously the
                        // try/catch wrapped the whole loop, so one throw ended the
                        // thread for good and key mapping silently died until the app
                        // was restarted. Recover this iteration and keep polling.
                        try { TransitionTo(Direction.None); ReleaseAllButtons(); } catch { }
                        Log($"[PollLoop] Recovered from iteration exception: {iterEx}");
                        PollPerformance.Record(System.Diagnostics.Stopwatch.GetElapsedTime(iterationStart).TotalMilliseconds);
                        try { Thread.Sleep(50); } catch { }
                    }
                }
            }
            catch (Exception ex)
            {
                // Last-resort backstop. With per-iteration recovery above this should
                // never fire, but if it does the watchdog (StartPollWatchdog) will
                // notice the dead thread and restart it instead of needing a restart.
                Log($"FATAL exception in PollControllerLoop: {ex}");
            }
            finally
            {
                if (!_running) CompletePollingShutdown();
            }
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
            _pointerOnly = pointerOnly;
            _mappingActive = mappingActive;
            _lastResolvedMode = resolvedMode;
            _lastActiveProcess = activeProcess;
            _lastOskVisible = oskVisible;
            _uiSyncContext?.Post(o => _trayContext?.UpdateTrayUI(), null);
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

        private static bool IsPerpendicular(Direction d1, Direction d2)
        {
            if (d1 == Direction.None || d2 == Direction.None) return false;
            bool isD1Horizontal = d1 == Direction.Left || d1 == Direction.Right;
            bool isD2Horizontal = d2 == Direction.Left || d2 == Direction.Right;
            return isD1Horizontal != isD2Horizontal;
        }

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
        /// Scope keys for a focused process, in lookup-precedence order:
        /// the exact process name first, then any process group(s) it belongs to.
        /// App-specific dictionaries are probed in this order before the global default.
        /// </summary>
        internal static List<string> GetScopeKeys(string activeProcess)
        {
            var keys = new List<string>();
            if (string.IsNullOrEmpty(activeProcess)) return keys;
            keys.Add(activeProcess);
            if (_config.ProcessGroups != null)
            {
                foreach (var kv in _config.ProcessGroups)
                {
                    if (kv.Value == null) continue;
                    foreach (var member in kv.Value)
                    {
                        if (string.Equals(member, activeProcess, StringComparison.OrdinalIgnoreCase))
                        {
                            keys.Add(kv.Key);
                            break;
                        }
                    }
                }
            }
            return keys;
        }

        private static ButtonAction? GetActiveMapping(string btnName)
        {
            string activeProcess = GetActiveProcessName().ToLower();
            var scopeKeys = GetScopeKeys(activeProcess);

            // --- Layer 2 lookup (only when LB held and button is eligible) ---
            if (!_customKeyboardOverlayVisible && _layer2Active && _layer2Eligible.Contains(btnName))
            {
                // 1. App-specific / group Layer 2 (process key wins over group key)
                foreach (var key in scopeKeys)
                    if (_config.AppSpecificLayer2Mappings.TryGetValue(key, out var appL2) &&
                        appL2.TryGetValue(btnName, out var appL2Mapping))
                        return appL2Mapping;

                // 2. Global Layer 2
                if (_config.Layer2Mappings.TryGetValue(btnName, out var l2Mapping))
                    return l2Mapping;

                // 3. No Layer 2 defined — fall through to normal lookup below
            }

            // --- Normal lookup ---
            foreach (var key in scopeKeys)
                if (_config.AppSpecificMappings.TryGetValue(key, out var appMappings) &&
                    appMappings.TryGetValue(btnName, out var appMapping))
                    return appMapping;

            // Global default mapping
            if (_config.ButtonMappings.TryGetValue(btnName, out var defaultMapping))
                return defaultMapping;

            return null;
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

        internal static void ParseConfigurationKeys(AppConfig config)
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

            // 6. Parse stick gesture actions (single-direction)
            foreach (var kvp in config.LeftStickGestures)
                ParseButtonAction(kvp.Value);
            foreach (var kvp in config.RightStickGestures)
                ParseButtonAction(kvp.Value);
            foreach (var appKvp in config.AppSpecificLeftStickGestures)
                foreach (var dirKvp in appKvp.Value)
                    ParseButtonAction(dirKvp.Value);
            foreach (var appKvp in config.AppSpecificRightStickGestures)
                foreach (var dirKvp in appKvp.Value)
                    ParseButtonAction(dirKvp.Value);

            // 7. Parse stick gesture sequence actions (multi-segment)
            foreach (var seq in config.LeftStickGestureSequences)
                if (seq.Action != null) ParseButtonAction(seq.Action);
            foreach (var seq in config.RightStickGestureSequences)
                if (seq.Action != null) ParseButtonAction(seq.Action);
            foreach (var appKvp in config.AppSpecificLeftStickGestureSequences)
                foreach (var seq in appKvp.Value)
                    if (seq.Action != null) ParseButtonAction(seq.Action);
            foreach (var appKvp in config.AppSpecificRightStickGestureSequences)
                foreach (var seq in appKvp.Value)
                    if (seq.Action != null) ParseButtonAction(seq.Action);
        }

        internal static void ParseButtonAction(ButtonAction action)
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
            // When the quick-action overlay is open, the left stick is owned by the overlay
            // navigator. Skipping here prevents the normal key-snap pipeline from also
            // sending arrow keys to the foreground window.
            if (_quickActionOverlayVisible) return;
            double x = Math.Clamp(sThumbLX - _learned.LStickDriftOffsetX, -32767, 32767) / 32767.0;
            double y = Math.Clamp(sThumbLY - _learned.LStickDriftOffsetY, -32767, 32767) / 32767.0;
            double magnitude = Math.Sqrt(x * x + y * y);
            if (magnitude > 1.0) magnitude = 1.0;
            double magnitudeVal = magnitude * 32767.0;

            if (magnitudeVal < _config.Deadzone)
            {
                TransitionTo(Direction.None);
                _lockedAxis = AxisPreference.None;
                return;
            }

            // (Removed stick-based _lbComboTriggered to prevent stick drift from
            //  blocking LB quick-tap → ShowQuickActions)

            // 5. Deadzone
            // Scaled Deadzone mapping (0.0 to 1.0)
            double scaledMagnitude = (magnitudeVal - _config.Deadzone) / (32767.0 - _config.Deadzone);
            if (scaledMagnitude < 0.0) scaledMagnitude = 0.0;
            if (scaledMagnitude > 1.0) scaledMagnitude = 1.0;

            // Calculate angle in degrees [0, 360)
            double angle = Math.Atan2(y, x) * 180.0 / Math.PI;
            if (angle < 0) angle += 360.0;

            // Apply Axis Snapping
            angle = ApplyAxisSnapping(angle);

            Direction targetDir = EvaluateDirection(angle);

            bool terminalActive = IsTerminalActive();
            bool axisLockEnabled = _config.EnableLStickAxisLock || (terminalActive && _config.EnableTerminalAxisLock);

            // Filter targetDir based on locked axis if enabled
            if (axisLockEnabled && _lockedAxis != AxisPreference.None)
            {
                if (targetDir != Direction.None)
                {
                    AxisPreference targetAxis = (targetDir == Direction.Left || targetDir == Direction.Right)
                        ? AxisPreference.Horizontal
                        : AxisPreference.Vertical;

                    if (targetAxis != _lockedAxis)
                    {
                        targetDir = Direction.None;
                    }
                }
            }

            double startAngleThreshold = terminalActive ? _config.TerminalStartAngleThresholdDegrees : _config.StartAngleThresholdDegrees;
            double keepAngleThreshold = terminalActive ? _config.TerminalKeepAngleThresholdDegrees : _config.KeepAngleThresholdDegrees;

            // Snapping State Machine with Hysteresis
            if (_currentDir == Direction.None)
            {
                if (targetDir != Direction.None)
                {
                    double diff = GetAngleDifference(angle, GetTargetAngle(targetDir));
                    if (diff <= startAngleThreshold)
                    {
                        TransitionTo(targetDir);
                    }
                }
            }
            else
            {
                double diff = GetAngleDifference(angle, GetTargetAngle(_currentDir));
                if (diff > keepAngleThreshold)
                {
                    Direction oldDir = _currentDir;
                    TransitionTo(Direction.None);

                    // Immediately re-evaluate in the same tick if allowed
                    bool allowImmediate = true;
                    if (terminalActive && IsPerpendicular(oldDir, targetDir))
                    {
                        allowImmediate = false;
                    }

                    if (allowImmediate && targetDir != Direction.None)
                    {
                        double newDiff = GetAngleDifference(angle, GetTargetAngle(targetDir));
                        if (newDiff <= startAngleThreshold)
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

                double minDelay = terminalActive ? _config.TerminalRepeatDelayMinMs : _config.RepeatDelayMs;
                double maxDelay = terminalActive ? _config.TerminalRepeatDelayMaxMs : _config.LStickRepeatDelayMaxMs;
                double currentDelay = minDelay;
                if (_config.EnableLStickDynamicRepeat && maxDelay > minDelay)
                {
                    currentDelay = maxDelay - (maxDelay - minDelay) * scaledMagnitude;
                }

                double minInterval = terminalActive ? _config.TerminalRepeatIntervalMinMs : _config.RepeatIntervalMs;
                double maxInterval = terminalActive ? _config.TerminalRepeatIntervalMaxMs : _config.LStickRepeatIntervalMaxMs;
                double currentInterval = minInterval;
                if (_config.EnableLStickDynamicRepeat && maxInterval > minInterval)
                {
                    currentInterval = maxInterval - (maxInterval - minInterval) * scaledMagnitude;
                }

                double freqScale = GetLtFrequencyScale(currentInterval);
                currentDelay *= freqScale;
                currentInterval *= freqScale;

                if (!_isRepeating)
                {
                    if (elapsed >= currentDelay)
                    {
                        InputSimulator.SendKeyDown(mapping.VirtualKey, mapping.IsExtended);
                        _lastEventTime = DateTime.UtcNow;
                        _isRepeating = true;
                    }
                }
                else
                {
                    if (elapsed >= currentInterval)
                    {
                        InputSimulator.SendKeyDown(mapping.VirtualKey, mapping.IsExtended);
                        _lastEventTime = DateTime.UtcNow;
                    }
                }
            }
        }

        private static Direction EvaluateDirection(double angle)
        {
            double verticalHalf = _config.VerticalSectorAngleDegrees / 2.0;
            double horizontalHalf = 90.0 - verticalHalf;

            if (GetAngleDifference(angle, 0.0) < horizontalHalf || GetAngleDifference(angle, 360.0) < horizontalHalf) return Direction.Right;
            if (GetAngleDifference(angle, 90.0) < verticalHalf) return Direction.Up;
            if (GetAngleDifference(angle, 180.0) < horizontalHalf) return Direction.Left;
            if (GetAngleDifference(angle, 270.0) < verticalHalf) return Direction.Down;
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

        internal static void TransitionTo(Direction newDir)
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
                if (_config.HapticStickSnap)
                {
                    TriggerHapticRumble(18000, 18000, 30);
                }
                if (_lockedAxis == AxisPreference.None)
                {
                    _lockedAxis = (_currentDir == Direction.Left || _currentDir == Direction.Right)
                        ? AxisPreference.Horizontal
                        : AxisPreference.Vertical;
                }

                if (_config.ActiveKeys.TryGetValue(_currentDir, out var mapping))
                {
                    InputSimulator.SendKeyDown(mapping.VirtualKey, mapping.IsExtended);
                }
            }
        }

        private static double ApplyAxisSnapping(double angle)
        {
            double snapRange = _config.LStickAxisSnapRangeDegrees;
            if (snapRange <= 0.0) return angle;

            double[] axes = { 0.0, 90.0, 180.0, 270.0, 360.0 };
            foreach (double axis in axes)
            {
                if (GetAngleDifference(angle, axis) <= snapRange)
                {
                    return axis == 360.0 ? 0.0 : axis;
                }
            }
            return angle;
        }

        #endregion

        #region Mouse Emulation (Right Stick)

        // Both triggers share the same analog/digital abstraction (TriggerState):
        // analog → pressure, digital (Switch ZL/ZR) → hold-time ramp.
        private static double GetLtFactor()
            => _ltTrigger.Factor(_currentLtVal, _config.TriggerLightThreshold, _config.LtDigitalRampMs, Environment.TickCount64);

        private static double GetRtFactor()
            => _rtTrigger.Factor(_currentRtVal, _config.TriggerLightThreshold, _config.LtDigitalRampMs, Environment.TickCount64);

        // Scale (≤1) to apply to a base repeat interval so LT speeds up key repeat.
        // Rate-based with a hard floor — see LtTuning.RepeatIntervalScale.
        private static double GetLtFrequencyScale(double baseIntervalMs)
        {
            if (!_config.EnableLtFrequencyScaling) return 1.0;
            return LtTuning.RepeatIntervalScale(baseIntervalMs, GetLtFactor(), _config.LtMaxRepeatRateHz, LtAbsFloorMs);
        }

        private static double GetEffectiveYAxisRatio()
        {
            if (_config.AutoDetectMouseYAxisRatio)
            {
                try
                {
                    var primaryScreen = Screen.PrimaryScreen;
                    if (primaryScreen != null)
                    {
                        int w = primaryScreen.Bounds.Width;
                        int h = primaryScreen.Bounds.Height;
                        if (w > 0 && h > 0)
                        {
                            return (double)h / w;
                        }
                    }
                }
                catch { }
            }
            return _config.MouseYAxisRatio;
        }

        private static void ProcessRightStickInput(short sThumbRX, short sThumbRY, short sThumbLX, short sThumbLY)
        {
            // When the quick-action overlay is open, suppress mouse output so the right
            // stick can be repurposed for overlay navigation without also dragging the cursor.
            if (_quickActionOverlayVisible) return;
            double rawX = Math.Clamp(sThumbRX - _learned.RStickDriftOffsetX, -32767, 32767);
            double rawY = Math.Clamp(sThumbRY - _learned.RStickDriftOffsetY, -32767, 32767);
            double rawMag = Math.Sqrt(rawX * rawX + rawY * rawY);

            // Track dt for polling rate independence
            double dt = 0.01;
            if (_lastStickProcessTime != DateTime.MinValue)
            {
                dt = (DateTime.UtcNow - _lastStickProcessTime).TotalSeconds;
            }
            _lastStickProcessTime = DateTime.UtcNow;
            if (dt <= 0.0 || dt > 0.1) dt = 0.01;
            double tickFactor = dt * 100.0;

            // The incoming value is already normalized to the canonical full-scale
            // by the per-source StickRangeCalibrator (applied before MergeState), so
            // every controller reaches RStickFullScale at full physical deflection.
            // Normalize against that fixed reference — identical treatment to the
            // left stick — instead of the old per-session, only-grows, cross-device
            // global learner.
            const double RStickFullScale = 32767.0;

            // Direction vector normalization
            double dirX = 0.0;
            double dirY = 0.0;
            if (rawMag > 0.0)
            {
                dirX = rawX / rawMag;
                dirY = rawY / rawMag;
            }

            double dx = _config.RStickDeadzoneX > 0 ? _config.RStickDeadzoneX : _config.Deadzone;
            double dy = _config.RStickDeadzoneY > 0 ? _config.RStickDeadzoneY : _config.Deadzone;

            bool isInsideDeadzone = false;
            double adjustedMag = 0.0;
            double magnitude = rawMag / RStickFullScale;

            if (_config.EnableEllipticalDeadzone)
            {
                if (rawMag > 0.0)
                {
                    double cosT = rawX / rawMag;
                    double sinT = rawY / rawMag;
                    double termX = cosT / dx;
                    double termY = sinT / dy;
                    double rTheta = 1.0 / Math.Sqrt(termX * termX + termY * termY);

                    if (rawMag < rTheta)
                    {
                        isInsideDeadzone = true;
                    }
                    else
                    {
                        adjustedMag = (rawMag - rTheta) / (RStickFullScale - rTheta);
                        if (adjustedMag > 1.0) adjustedMag = 1.0;
                        if (adjustedMag < 0.0) adjustedMag = 0.0;
                    }
                }
                else
                {
                    isInsideDeadzone = true;
                }
            }
            else
            {
                double circularDeadzone = _config.Deadzone;
                if (rawMag < circularDeadzone)
                {
                    isInsideDeadzone = true;
                }
                else
                {
                    adjustedMag = (rawMag - circularDeadzone) / (RStickFullScale - circularDeadzone);
                    if (adjustedMag > 1.0) adjustedMag = 1.0;
                    if (adjustedMag < 0.0) adjustedMag = 0.0;
                }
            }

            if (isInsideDeadzone)
            {
                // Handle inertia decay if active
                if (_config.EnableMouseInertia)
                {
                    double lastSpeed = Math.Sqrt(_smoothedMoveX * _smoothedMoveX + _smoothedMoveY * _smoothedMoveY);
                    if (!_isInertiaActive && lastSpeed >= _config.MouseInertiaThreshold)
                    {
                        _isInertiaActive = true;
                        _inertiaVelocityX = _smoothedMoveX;
                        _inertiaVelocityY = _smoothedMoveY;
                        _inertiaLastTime = DateTime.UtcNow;
                    }

                    if (_isInertiaActive)
                    {
                        double dtInertia = (DateTime.UtcNow - _inertiaLastTime).TotalSeconds;
                        _inertiaLastTime = DateTime.UtcNow;

                        double inertiaSpeed = Math.Sqrt(_inertiaVelocityX * _inertiaVelocityX + _inertiaVelocityY * _inertiaVelocityY);
                        double decay = _config.MouseInertiaDeceleration * dtInertia;

                        if (inertiaSpeed <= decay || inertiaSpeed <= 0.0)
                        {
                            _isInertiaActive = false;
                            _smoothedMoveX = 0.0;
                            _smoothedMoveY = 0.0;
                            _remainderX = 0.0;
                            _remainderY = 0.0;
                            _rStickPushStartTime = DateTime.MinValue;
                            return;
                        }
                        else
                        {
                            double scale = (inertiaSpeed - decay) / inertiaSpeed;
                            _inertiaVelocityX *= scale;
                            _inertiaVelocityY *= scale;

                            _smoothedMoveX = _inertiaVelocityX;
                            _smoothedMoveY = _inertiaVelocityY;

                            // Apply inertia movement via sub-pixel accumulator
                            _remainderX += _smoothedMoveX;
                            _remainderY += _smoothedMoveY;

                            int inertiaMoveX = (int)Math.Round(_remainderX);
                            int inertiaMoveY = (int)Math.Round(_remainderY);

                            _remainderX -= inertiaMoveX;
                            _remainderY -= inertiaMoveY;

                            if (inertiaMoveX != 0 || inertiaMoveY != 0)
                            {
                                InputSimulator.MoveMouse(inertiaMoveX, inertiaMoveY);
                            }
                            return;
                        }
                    }
                }

                // Normal deadzone stop with rapid decay damping to avoid abrupt cut-off
                _isInertiaActive = false;
                _rStickPushStartTime = DateTime.MinValue;

                if (Math.Abs(_smoothedMoveX) > 0.01 || Math.Abs(_smoothedMoveY) > 0.01)
                {
                    // Decay velocity based on dt (nominal decay factor 0.5 per 10ms)
                    double decayFactor = Math.Pow(0.5, dt / 0.01);
                    _smoothedMoveX *= decayFactor;
                    _smoothedMoveY *= decayFactor;

                    if (Math.Abs(_smoothedMoveX) < 0.15 && Math.Abs(_smoothedMoveY) < 0.15)
                    {
                        _smoothedMoveX = 0.0;
                        _smoothedMoveY = 0.0;
                        _remainderX = 0.0;
                        _remainderY = 0.0;
                    }
                    else
                    {
                        _remainderX += _smoothedMoveX;
                        _remainderY += _smoothedMoveY;

                        int dzMoveX = (int)Math.Round(_remainderX);
                        int dzMoveY = (int)Math.Round(_remainderY);

                        _remainderX -= dzMoveX;
                        _remainderY -= dzMoveY;

                        if (dzMoveX != 0 || dzMoveY != 0)
                        {
                            InputSimulator.MoveMouse(dzMoveX, dzMoveY);
                        }
                    }
                }
                else
                {
                    _smoothedMoveX = 0.0;
                    _smoothedMoveY = 0.0;
                    _remainderX = 0.0;
                    _remainderY = 0.0;
                }
                return;
            }

            // Outside deadzone - cancel inertia immediately
            _isInertiaActive = false;

            if (magnitude > 1.0) magnitude = 1.0;

            if (_rStickPushStartTime == DateTime.MinValue)
            {
                _rStickPushStartTime = DateTime.UtcNow;
            }

            double timeMultiplier = 1.0;
            if (_config.MouseAccelerationTime > 0 && _config.MouseMaxAccelerationMultiplier > 1.0)
            {
                if (_config.EnableAmplitudeDependentAcceleration)
                {
                    double accelThreshold = _config.MouseAccelerationMagnitudeThreshold;
                    if (adjustedMag > accelThreshold)
                    {
                        double magWeight = (adjustedMag - accelThreshold) / (1.0 - accelThreshold);
                        double elapsedSeconds = (DateTime.UtcNow - _rStickPushStartTime).TotalSeconds;
                        double ratio = Math.Min(elapsedSeconds / _config.MouseAccelerationTime, 1.0);
                        double maxPossibleBoost = (_config.MouseMaxAccelerationMultiplier - 1.0) * magWeight;
                        timeMultiplier = 1.0 + ratio * maxPossibleBoost;
                    }
                    else
                    {
                        _rStickPushStartTime = DateTime.UtcNow;
                    }
                }
                else
                {
                    double elapsedSeconds = (DateTime.UtcNow - _rStickPushStartTime).TotalSeconds;
                    double ratio = Math.Min(elapsedSeconds / _config.MouseAccelerationTime, 1.0);
                    timeMultiplier = 1.0 + ratio * (_config.MouseMaxAccelerationMultiplier - 1.0);
                }
            }

            double mouseSpeed = Math.Max(0.0, _config.MouseSpeed);
            double curveMult = MouseCurve.Multiplier(
                _config.MouseCurveMode, adjustedMag, _config.MouseSpeedExponent,
                _config.PiecewiseMouseThreshold, _config.PiecewiseMouseLowSpeedMax);
            double speed = curveMult * mouseSpeed * timeMultiplier;

            // Apply dual-stick directional speed scaling or precision modifier
            if (_config.EnableDualStickDirectionalSpeed)
            {
                double lx = Math.Clamp(sThumbLX - _learned.LStickDriftOffsetX, -32767, 32767) / 32767.0;
                double ly = Math.Clamp(sThumbLY - _learned.LStickDriftOffsetY, -32767, 32767) / 32767.0;
                double lMag = Math.Sqrt(lx * lx + ly * ly);
                if (lMag > 1.0) lMag = 1.0;

                double lAdjustedMag = 0.0;
                if (lMag * 32767.0 > _config.Deadzone)
                {
                    lAdjustedMag = (lMag * 32767.0 - _config.Deadzone) / (32767.0 - _config.Deadzone);
                    if (lAdjustedMag < 0.0) lAdjustedMag = 0.0;
                    if (lAdjustedMag > 1.0) lAdjustedMag = 1.0;
                }

                if (lAdjustedMag > 0.0 && magnitude > 0.0)
                {
                    double rxUnit = dirX;
                    double ryUnit = dirY;

                    double lxUnit = lx / lMag;
                    double lyUnit = ly / lMag;

                    // Dot product of physical stick direction vectors (Y is positive up)
                    double dot = rxUnit * lxUnit + ryUnit * lyUnit;
                    double factor = dot * lAdjustedMag;
                    double multiplier = 1.0;

                    if (factor >= 0.0)
                    {
                        multiplier = 1.0 + factor * _config.DualStickSameDirectionBoostLimit;
                    }
                    else
                    {
                        multiplier = 1.0 + factor * _config.DualStickOppositeDirectionReductionLimit;
                    }

                    speed *= multiplier;
                }
            }
            else if (_config.EnableDualStickPrecision)
            {
                double lx = Math.Clamp(sThumbLX - _learned.LStickDriftOffsetX, -32767, 32767) / 32767.0;
                double ly = Math.Clamp(sThumbLY - _learned.LStickDriftOffsetY, -32767, 32767) / 32767.0;
                double lMag = Math.Sqrt(lx * lx + ly * ly);
                if (lMag > 1.0) lMag = 1.0;

                double lAdjustedMag = 0.0;
                if (lMag * 32767.0 > _config.Deadzone)
                {
                    lAdjustedMag = (lMag * 32767.0 - _config.Deadzone) / (32767.0 - _config.Deadzone);
                    if (lAdjustedMag < 0.0) lAdjustedMag = 0.0;
                    if (lAdjustedMag > 1.0) lAdjustedMag = 1.0;
                }

                double scaleFactor = 1.0 - lAdjustedMag * _config.DualStickPrecisionReductionLimit;
                speed *= scaleFactor;
            }

            // Apply LT speed transition (deceleration to acceleration)
            if (_config.EnableLtMouseSpeedTransition)
            {
                double ltFactor = GetLtFactor();
                double ltSpeedMultiplier = _config.LtMouseDecelFactor + ltFactor * (_config.LtMouseAccelFactor - _config.LtMouseDecelFactor);
                speed *= Math.Max(0.0, ltSpeedMultiplier); // never invert the cursor on misconfig
            }

            // Apply RT speed transition (precision menu navigation when right click dragging)
            if (_config.EnableRtMouseSpeedTransition && _currentRtVal >= _config.TriggerLightThreshold)
            {
                double rtFactor = GetRtFactor();
                double rtSpeedMultiplier = _config.RtMouseDecelFactor + rtFactor * (_config.RtMouseAccelFactor - _config.RtMouseDecelFactor);
                speed *= Math.Max(0.0, rtSpeedMultiplier); // never invert the cursor on misconfig
            }

            // Edge boost acceleration (if pushed past threshold, e.g. 95% deflection).
            // Uses adjustedMag (deadzone-removed, same domain as the curve) so the
            // threshold means the same thing the curve does — not the raw magnitude.
            if (adjustedMag >= _config.MouseEdgeBoostThreshold)
            {
                speed *= _config.MouseEdgeBoostMultiplier;
            }

            // Per-app mouse speed override. Applied as a MULTIPLIER (rescaling the
            // base speed to the app's desired value) so the curve shape, dual-stick,
            // LT/RT and edge-boost work is preserved instead of being discarded.
            string activeProc = GetActiveProcessName().ToLower();
            if (!string.IsNullOrEmpty(activeProc) && _config.AppSpecificMouseSpeed.TryGetValue(activeProc, out double appSpd))
                speed *= mouseSpeed > 0.0 ? appSpd / mouseSpeed : 1.0;

            // OSK cursor precision: when the on-screen keyboard is visible and
            // the cursor is currently sitting inside it, slow the right-stick
            // mouse down so the user can aim at the small key targets. This
            // composes multiplicatively AFTER every other modifier (LT/RT
            // transition, per-app override, edge boost) so it's purely an
            // OSK-region precision nudge.
            speed *= GetOskSpeedMultiplier();

            // Apply polling-rate/dt scale factor to speed
            speed *= tickFactor;

            // Target coordinates, apply YAxisRatio for widescreen aspect ratio correction (e.g. 1920x1080)
            double targetMoveX = dirX * speed;
            double targetMoveY = -dirY * speed * GetEffectiveYAxisRatio();

            // Apply Exponential Moving Average (EMA) smoothing to eliminate hand jitter/noise
            double smoothingFactor = _config.MouseSmoothingFactor;
            if (_config.EnableDynamicMouseSmoothing)
            {
                double minSmooth = _config.MinMouseSmoothingFactor;
                double maxSmooth = Math.Max(minSmooth, _config.MaxMouseSmoothingFactor); // guard min<=max
                smoothingFactor = minSmooth + (maxSmooth - minSmooth) * adjustedMag;
            }

            if (_config.EnableLtSmoothingControl)
            {
                double ltFactor = GetLtFactor();
                smoothingFactor = smoothingFactor * (1.0 - ltFactor) + _config.LtExtremeSmoothingTarget * ltFactor;
            }

            if (smoothingFactor <= 0.0 || smoothingFactor > 1.0) smoothingFactor = 1.0;

            // Convert nominal smoothingFactor (defined for 100Hz/10ms intervals) to time-delta independent alpha
            double timeIndependentAlpha;
            if (smoothingFactor >= 1.0)
            {
                timeIndependentAlpha = 1.0;
            }
            else
            {
                double tau = -0.01 / Math.Log(1.0 - smoothingFactor);
                timeIndependentAlpha = 1.0 - Math.Exp(-dt / tau);
                if (double.IsNaN(timeIndependentAlpha) || timeIndependentAlpha <= 0.0 || timeIndependentAlpha > 1.0)
                {
                    timeIndependentAlpha = smoothingFactor;
                }
            }

            _smoothedMoveX = _smoothedMoveX * (1.0 - timeIndependentAlpha) + targetMoveX * timeIndependentAlpha;
            _smoothedMoveY = _smoothedMoveY * (1.0 - timeIndependentAlpha) + targetMoveY * timeIndependentAlpha;

            // Apply sub-pixel accumulator
            _remainderX += _smoothedMoveX;
            _remainderY += _smoothedMoveY;

            int moveX = (int)Math.Round(_remainderX);
            int moveY = (int)Math.Round(_remainderY);

            _remainderX -= moveX;
            _remainderY -= moveY;

            if (moveX != 0 || moveY != 0)
            {
                InputSimulator.MoveMouse(moveX, moveY);
            }
        }

        private static long _lastGyroTickMs = 0;

        /// <summary>
        /// ROG Ally built-in IMU gyro fine-aim. When enabled and LT is fully
        /// pressed (past the hard threshold), the device's angular velocity is
        /// mapped to a small relative mouse movement so the user can tilt/turn
        /// the handheld to make precise cursor adjustments. Velocity-based, so it
        /// never drifts; releasing LT (or holding still) stops the movement.
        /// </summary>
        private static void ProcessAllyGyroMouse()
        {
            if (!_config.EnableAllyGyro || !AllyGyro.Instance.Available)
            {
                LiveGyroPitch = LiveGyroRoll = LiveGyroYaw = 0;
                _lastGyroTickMs = 0;
                _allyGyroPipeline.Reset();
                return;
            }

            // Activation gate: LT pressed to the bottom (unless disabled in config).
            if (_config.AllyGyroRequireLtBottom && _currentLtVal < _config.TriggerHardThreshold)
            {
                LiveGyroPitch = LiveGyroRoll = LiveGyroYaw = 0;
                _lastGyroTickMs = 0;        // reset dt so re-activation doesn't jump
                _allyGyroPipeline.Reset();
                return;
            }

            if (!AllyGyro.Instance.TryGetVelocity(out double pitchX, out double rollY, out double yawZ))
            {
                LiveGyroPitch = LiveGyroRoll = LiveGyroYaw = 0;
                return;
            }

            LiveGyroPitch = pitchX;
            LiveGyroRoll = rollY;
            LiveGyroYaw = yawZ;

            // Real elapsed time since the previous gyro frame (seconds).
            long now = Environment.TickCount64;
            double dt = _lastGyroTickMs == 0 ? 0.0 : (now - _lastGyroTickMs) / 1000.0;
            _lastGyroTickMs = now;
            if (dt <= 0.0 || dt > 0.2) return;   // first frame or a long stall — skip

            // Horizontal source: Player space mixes yaw + roll so turning works at
            // any device tilt; otherwise pure Yaw (or Roll). Vertical = pitch.
            // (Soft tightening in the pipeline handles the low-speed deadzone, so
            // no hard deg/s cut-off here.)
            double horiz;
            if (_config.GyroSpace.Equals("player", StringComparison.OrdinalIgnoreCase))
                horiz = yawZ + rollY;
            else
                horiz = _config.AllyGyroHorizontalAxis.Equals("Roll", StringComparison.OrdinalIgnoreCase) ? rollY : yawZ;
            double vert = pitchX;

            // deg/s * s = degrees rotated this frame; * (px per degree) = pixels.
            // Default signs: turn device right -> cursor right; tilt top edge down -> cursor down.
            double signX = _config.AllyGyroInvertX ? 1.0 : -1.0;
            double signY = _config.AllyGyroInvertY ? -1.0 : 1.0;
            var (moveX, moveY) = GyroPipeline.BaseVelocity(
                horiz, vert, dt, signX, signY,
                _config.GyroSensitivityX, _config.GyroSensitivityY, GetEffectiveYAxisRatio());

            // Angular speed (deg/s) for the pipeline's deg/s thresholds.
            double speedDps = Math.Sqrt(horiz * horiz + vert * vert);

            var (intX, intY) = _allyGyroPipeline.Process(moveX, moveY, speedDps, _config, GetGyroAppSensitivity());
            // OSK cursor precision: same slowdown as the right-stick path, so
            // gyro fine-aim also becomes precise when the cursor is over the OSK.
            double oskMult = GetOskSpeedMultiplier();
            if (oskMult != 1.0)
            {
                intX = (int)Math.Round(intX * oskMult);
                intY = (int)Math.Round(intY * oskMult);
            }
            if (intX != 0 || intY != 0)
                InputSimulator.MoveMouse(intX, intY);
        }

        #endregion

        #region Stick Gestures (Layer 2 ??mouse-gesture style)

        /// <summary>
        /// Returns the dominant 4-way direction for a normalised (X, Y) stick
        /// vector, or Direction.None if the vector is inside the deadzone.
        /// Uses 45簞-based sectors (4 cardinals).
        /// </summary>
        private static Direction GetDominantGestureDirection(double nx, double ny)
        {
            if (Math.Abs(nx) >= Math.Abs(ny))
            {
                if (nx > 0.30) return Direction.Right;
                if (nx < -0.30) return Direction.Left;
                return Direction.None;
            }
            else
            {
                if (ny > 0.30) return Direction.Up;
                if (ny < -0.30) return Direction.Down;
                return Direction.None;
            }
        }

        /// <summary>
        /// Look up the ButtonAction bound to <paramref name="dir"/> for
        /// <paramref name="stick"/> in the active app, falling back to the
        /// global gesture map when no app-specific override exists.
        /// </summary>
        private static ButtonAction? LookupGestureAction(
            StickGestureOverlay.Stick stick, Direction dir)
        {
            if (dir == Direction.None) return null;

            string activeProcess = GetActiveProcessName().ToLower();
            Dictionary<Direction, ButtonAction> map;
            Dictionary<string, Dictionary<Direction, ButtonAction>>? appMaps;

            if (stick == StickGestureOverlay.Stick.Left)
            {
                map = _config.LeftStickGestures;
                appMaps = _config.AppSpecificLeftStickGestures;
            }
            else
            {
                map = _config.RightStickGestures;
                appMaps = _config.AppSpecificRightStickGestures;
            }

            if (appMaps != null)
                foreach (var key in GetScopeKeys(activeProcess))
                    if (appMaps.TryGetValue(key, out var appMap) &&
                        appMap.TryGetValue(dir, out var appAction))
                        return appAction;

            if (map != null && map.TryGetValue(dir, out var action))
                return action;

            return null;
        }

        /// <summary>
        /// Look up the ButtonAction bound to an ordered direction <paramref name="seq"/>
        /// for <paramref name="stick"/>, preferring an app-specific binding over the
        /// global one.  Returns null if no sequence matches exactly.
        /// </summary>
        private static ButtonAction? LookupGestureSequenceAction(
            StickGestureOverlay.Stick stick, List<Direction> seq)
        {
            if (seq == null || seq.Count == 0) return null;

            string activeProcess = GetActiveProcessName().ToLower();
            List<StickGestureSequence> list;
            Dictionary<string, List<StickGestureSequence>>? appLists;

            if (stick == StickGestureOverlay.Stick.Left)
            {
                list = _config.LeftStickGestureSequences;
                appLists = _config.AppSpecificLeftStickGestureSequences;
            }
            else
            {
                list = _config.RightStickGestureSequences;
                appLists = _config.AppSpecificRightStickGestureSequences;
            }

            if (appLists != null)
                foreach (var key in GetScopeKeys(activeProcess))
                    if (appLists.TryGetValue(key, out var appList))
                    {
                        var appAction = MatchSequence(appList, seq);
                        if (appAction != null) return appAction;
                    }

            return MatchSequence(list, seq);
        }

        /// <summary>Return the action whose Sequence equals <paramref name="seq"/> exactly, or null.</summary>
        private static ButtonAction? MatchSequence(List<StickGestureSequence>? list, List<Direction> seq)
        {
            if (list == null) return null;
            foreach (var binding in list)
            {
                if (binding?.Sequence == null || binding.Action == null) continue;
                if (binding.Sequence.Count != seq.Count) continue;
                bool same = true;
                for (int i = 0; i < seq.Count; i++)
                {
                    if (binding.Sequence[i] != seq[i]) { same = false; break; }
                }
                if (same) return binding.Action;
            }
            return null;
        }

        /// <summary>Single-glyph arrow for a cardinal direction (used in logs / labels).</summary>
        private static string GestureArrow(Direction d) => d switch
        {
            Direction.Up => "↑",
            Direction.Down => "↓",
            Direction.Left => "←",
            Direction.Right => "→",
            _ => "·",
        };

        /// <summary>
        /// Per-tick update for one stick's gesture state machine.
        /// </summary>
        private static void UpdateOneGesture(
            StickGestureState st,
            short rawX, short rawY,
            int driftX, int driftY,
            StickGestureOverlay.Stick which)
        {
            double dx = Math.Clamp(rawX - driftX, -32767, 32767);
            double dy = Math.Clamp(rawY - driftY, -32767, 32767);
            double mag = Math.Sqrt(dx * dx + dy * dy);
            const int baseDeadzone = 8000;
            if (mag < baseDeadzone)
            {
                st.ReleaseGate.Reset();
                if (st.Phase == GesturePhase.Active)
                {
                    CommitGestureStroke(st, which);
                }
                st.Phase = GesturePhase.Idle;
                st.CurrentDir = Direction.None;
                st.PrevDir = Direction.None;
                st.LastNx = 0f;
                st.LastNy = 0f;
                PushOverlayStrokeUpdate(which, 0f, 0f, Direction.None);
                return;
            }

            double scale = mag > 0 ? Math.Min(1.0, mag / 32767.0) : 0.0;
            double nx = dx / mag * scale;
            double ny = dy / mag * scale;
            st.LastNx = (float)nx;
            st.LastNy = (float)ny;

            Direction dir = GetDominantGestureDirection(nx, ny);
            st.CurrentDir = dir;

            double startTh = _config.GestureStartThreshold;
            double releaseTh = _config.GestureReleaseThreshold;

            switch (st.Phase)
            {
                case GesturePhase.Idle:
                    st.ReleaseGate.Reset();
                    if (mag >= startTh && dir != Direction.None)
                    {
                        st.Phase = GesturePhase.Active;
                        st.PrevDir = dir;
                        st.Sequence.Clear();
                        st.Sequence.Add(dir);
                        if (_config.HapticGestureStroke)
                        {
                            TriggerHapticRumble(25000, 25000, 30);
                        }
                        st.PeakMag = mag;
                        st.PeakNx = (float)nx;
                        st.PeakNy = (float)ny;
                        _uiSyncContext?.Post(_ =>
                        {
                            try { _stickGestureOverlay?.AppendSegment(which, dir); }
                            catch (Exception ex) { Log($"[Gesture] AppendSegment error: {ex.Message}"); }
                        }, null);
                    }
                    break;

                case GesturePhase.Active:
                    if (st.ReleaseGate.ShouldCommit(mag, baseDeadzone, releaseTh, Environment.TickCount64))
                    {
                        CommitGestureStroke(st, which);
                        st.Phase = GesturePhase.Idle;
                        st.CurrentDir = Direction.None;
                        st.PrevDir = Direction.None;
                        PushOverlayStrokeUpdate(which, 0f, 0f, Direction.None);
                        return;
                    }

                    if (mag > st.PeakMag)
                    {
                        st.PeakMag = mag;
                        st.PeakNx = (float)nx;
                        st.PeakNy = (float)ny;
                    }

                    if (dir != Direction.None && dir != st.PrevDir)
                    {
                        st.PrevDir = dir;
                        st.Sequence.Add(dir);
                        if (_config.HapticGestureStroke)
                        {
                            TriggerHapticRumble(25000, 25000, 30);
                        }
                        _uiSyncContext?.Post(_ =>
                        {
                            try { _stickGestureOverlay?.AppendSegment(which, dir); }
                            catch (Exception ex) { Log($"[Gesture] AppendSegment error: {ex.Message}"); }
                        }, null);
                    }
                    break;
            }

            string previewLabel = "";
            if (st.Phase == GesturePhase.Active)
            {
                var previewAction = ResolveActionForStroke(st, which, out _);
                if (previewAction != null)
                {
                    previewLabel = string.IsNullOrEmpty(previewAction.Label) ? previewAction.Action : previewAction.Label;
                }
            }

            PushOverlayStrokeUpdate(which, st.LastNx, st.LastNy, st.CurrentDir, previewLabel);
        }

        /// <summary>
        /// Resolves the action associated with the current gesture stroke state.
        /// </summary>
        private static ButtonAction? ResolveActionForStroke(StickGestureState st, StickGestureOverlay.Stick which, out string seqLabel)
        {
            var seq = new List<Direction>(st.Sequence);

            // Some legacy paths may reach here with an empty sequence but a live
            // direction; synthesise a single-segment stroke in that case.
            if (seq.Count == 0)
            {
                Direction live = st.CurrentDir != Direction.None ? st.CurrentDir : st.PrevDir;
                if (live != Direction.None) seq.Add(live);
            }

            seqLabel = "";
            if (seq.Count == 0) return null;

            // 1. Try diagonal match using peak deflection first.
            var action = (ButtonAction?)null;

            bool isDiagonal = Math.Abs(st.PeakNx) >= 0.30f && Math.Abs(st.PeakNy) >= 0.30f;
            if (isDiagonal)
            {
                List<Direction>? diagSeq1 = null;
                List<Direction>? diagSeq2 = null;
                if (st.PeakNx < 0 && st.PeakNy > 0)
                {
                    diagSeq1 = new List<Direction> { Direction.Up, Direction.Left };
                    diagSeq2 = new List<Direction> { Direction.Left, Direction.Up };
                }
                else if (st.PeakNx > 0 && st.PeakNy > 0)
                {
                    diagSeq1 = new List<Direction> { Direction.Up, Direction.Right };
                    diagSeq2 = new List<Direction> { Direction.Right, Direction.Up };
                }
                else if (st.PeakNx < 0 && st.PeakNy < 0)
                {
                    diagSeq1 = new List<Direction> { Direction.Down, Direction.Left };
                    diagSeq2 = new List<Direction> { Direction.Left, Direction.Down };
                }
                else if (st.PeakNx > 0 && st.PeakNy < 0)
                {
                    diagSeq1 = new List<Direction> { Direction.Down, Direction.Right };
                    diagSeq2 = new List<Direction> { Direction.Right, Direction.Down };
                }

                if (diagSeq1 != null && diagSeq2 != null)
                {
                    action = LookupGestureSequenceAction(which, diagSeq1)
                             ?? LookupGestureSequenceAction(which, diagSeq2);
                    if (action != null)
                    {
                        seqLabel = string.Join(" ", diagSeq1.ConvertAll(GestureArrow));
                    }
                }
            }

            // 2. Fallback to normal exact sequence or single direction matching.
            if (action == null)
            {
                Direction matched = seq[seq.Count - 1];
                action = LookupGestureSequenceAction(which, seq)
                             ?? LookupGestureAction(which, matched);
                seqLabel = string.Join(" ", seq.ConvertAll(GestureArrow));
            }

            return action;
        }

        /// <summary>
        /// Commit the current stroke: pick the last direction as the matched
        /// gesture, look it up in the gesture map, and execute the action.
        /// The overlay shows a commit flash with the action's label.
        /// </summary>
        private static void CommitGestureStroke(StickGestureState st, StickGestureOverlay.Stick which)
        {
            var action = ResolveActionForStroke(st, which, out string seqLabel);

            // Snapshot and clear the accumulated sequence so the next stroke starts fresh.
            st.Sequence.Clear();

            if (action == null)
            {
                Log($"[Gesture] {which} committed but no mapping found (skip)");
                ResetGestureOverlay(which);
                return;
            }
            string label = "(未綁定)";
            if (action != null)
            {
                if (action.Action.Equals("None", StringComparison.OrdinalIgnoreCase))
                {
                    Log($"[Gesture] {which} committed seq=[{seqLabel}] but action is None (skip)");
                }
                else
                {
                    ParseButtonAction(action);
                    Log($"[Gesture] {which} executing: Action={action.Action} VKs=[{string.Join(",", action.ParsedVirtualKeys)}] _layer2Active={_layer2Active}");
                    if (_config.HapticGestureCommit)
                    {
                        TriggerHapticRumble(45000, 45000, 80);
                    }
                    ExecuteButtonAction(action, true);
                    ExecuteButtonAction(action, false);
                    label = string.IsNullOrEmpty(action.Label) ? action.Action : action.Label;
                    Log($"[Gesture] {which} committed seq=[{seqLabel}] -> {action.Action} ({label})");
                }
            }
            else
            {
                Log($"[Gesture] {which} committed seq=[{seqLabel}] but no mapping found (skip)");
                ResetGestureOverlay(which);
                return;
            }

            _uiSyncContext?.Post(_ =>
            {
                try { _stickGestureOverlay?.ShowCommit(which, label); }
                catch (Exception ex) { Log($"[Gesture] ShowCommit error: {ex.Message}"); }
            }, null);
        }

        private static void PushOverlayStrokeUpdate(StickGestureOverlay.Stick which, float nx, float ny, Direction dir, string previewLabel = "")
        {
            _uiSyncContext?.Post(_ =>
            {
                try { _stickGestureOverlay?.UpdateStroke(which, nx, ny, dir, previewLabel); }
                catch (Exception ex) { Log($"[Gesture] UpdateStroke error: {ex.Message}"); }
            }, null);
        }

        private static void ResetGestureOverlay(StickGestureOverlay.Stick which)
        {
            _uiSyncContext?.Post(_ =>
            {
                try { _stickGestureOverlay?.ResetStick(which); }
                catch (Exception ex) { Log($"[Gesture] ResetStick error: {ex.Message}"); }
            }, null);
        }

        /// <summary>
        /// Main entry point called from the polling loop.  When Layer 2 is
        /// active AND EnableStickGestures is on, this REPLACES the normal
        /// ProcessLeftStickInput / ProcessRightStickInput pipeline (no arrow
        /// keys, no mouse movement ??sticks are dedicated to gestures).
        /// </summary>
        private static void ProcessStickGestures(short sThumbLX, short sThumbLY, short sThumbRX, short sThumbRY)
        {
            if (!_config.EnableStickGestures) return;
            if (!_layer2Active) return;

            EnsureStickGestureOverlay();

            UpdateOneGesture(_lStickGesture, sThumbLX, sThumbLY,
                _learned.LStickDriftOffsetX, _learned.LStickDriftOffsetY,
                StickGestureOverlay.Stick.Left);
            UpdateOneGesture(_rStickGesture, sThumbRX, sThumbRY,
                _learned.RStickDriftOffsetX, _learned.RStickDriftOffsetY,
                StickGestureOverlay.Stick.Right);
        }

        private static void EnsureStickGestureOverlay()
        {
            if (!_config.ShowStickGestureOverlay) return;
            if (_stickGestureOverlay != null) return;
            if (_uiSyncContext == null) return;

            _uiSyncContext.Post(_ =>
            {
                try
                {
                    if (_stickGestureOverlay != null) return;
                    _stickGestureOverlay = new StickGestureOverlay();
                    _stickGestureOverlay.Show();
                    TrayApplicationContext.HideFromAltTab(_stickGestureOverlay.Handle);
                    Log("[UI] Stick Gesture Overlay shown.");
                }
                catch (Exception ex) { Log($"[UI] Error showing Stick Gesture Overlay: {ex.Message}"); }
            }, null);
        }

        /// <summary>Hide + dispose the gesture overlay (called when Layer 2 ends).</summary>
        internal static void HideStickGestureOverlay()
        {
            if (_uiSyncContext == null)
            {
                try { _stickGestureOverlay?.Close(); _stickGestureOverlay?.Dispose(); } catch { }
                _stickGestureOverlay = null;
                return;
            }
            _uiSyncContext.Post(_ =>
            {
                try
                {
                    if (_stickGestureOverlay != null)
                    {
                        _stickGestureOverlay.Close();
                        _stickGestureOverlay.Dispose();
                        _stickGestureOverlay = null;
                        Log("[UI] Stick Gesture Overlay hidden.");
                    }
                }
                catch (Exception ex) { Log($"[UI] Error hiding Stick Gesture Overlay: {ex.Message}"); }
            }, null);
        }

        /// <summary>Cancel any in-flight strokes (called on LB release / mode change).</summary>
        internal static void CancelStickGestures()
        {
            _lStickGesture.Phase = GesturePhase.Idle;
            _rStickGesture.Phase = GesturePhase.Idle;
            _lStickGesture.CurrentDir = Direction.None;
            _rStickGesture.CurrentDir = Direction.None;
            _lStickGesture.PrevDir = Direction.None;
            _rStickGesture.PrevDir = Direction.None;
            _lStickGesture.LastNx = 0f;
            _lStickGesture.LastNy = 0f;
            _rStickGesture.LastNx = 0f;
            _rStickGesture.LastNy = 0f;
            _lStickGesture.Sequence.Clear();
            _rStickGesture.Sequence.Clear();
            _lStickGesture.PeakNx = 0f;
            _lStickGesture.PeakNy = 0f;
            _lStickGesture.PeakMag = 0.0;
            _rStickGesture.PeakNx = 0f;
            _rStickGesture.PeakNy = 0f;
            _rStickGesture.PeakMag = 0.0;
            if (_uiSyncContext != null)
            {
                _uiSyncContext.Post(_ =>
                {
                    try { _stickGestureOverlay?.ResetAll(); }
                    catch (Exception ex) { Log($"[Gesture] ResetAll error: {ex.Message}"); }
                }, null);
            }
        }

        #endregion

        #region Button Remapping Engine

        private static void ProcessButtons(ushort wButtons, byte lt, byte rt, short thumbLX = 0, short thumbLY = 0)
        {
            // If custom keyboard overlay is open, redirect input and skip normal processing
            if (_customKeyboardOverlayVisible)
            {
                HandleCustomKeyboardInput(wButtons, lt, rt, thumbLX, thumbLY);
                return;
            }

            // If quick action overlay is open, redirect input and skip normal processing
            if (_quickActionOverlayVisible)
            {
                HandleOverlayInput(wButtons, thumbLX, thumbLY);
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

            // --- DPad debounce: only DIAGONALS are debounced; cardinals and the
            //     neutral (released) state commit immediately.  A transient
            //     diagonal during a cardinal press/transition (e.g. up momentarily
            //     reading up-left) never confirms, so it can't steal the cardinal
            //     scroll or fire a diagonal action.  Committing cardinals/neutral
            //     immediately also prevents a stale diagonal from sticking when you
            //     roll from one direction to another, and never eats quick taps.
            ushort rawDpadCommitted = _dpadDebouncer.Update(
                (ushort)(wButtons & 0x000F), Environment.TickCount64, _config.DpadDebounceMs);

            if (rawDpadCommitted == 0)
            {
                _dpadLockedDirection = 0;
            }
            else if (_dpadLockedDirection != 0 && (rawDpadCommitted & _dpadLockedDirection) != 0)
            {
                // We are locked to a cardinal and it is still held. Ignore any extra diagonal bits (thumb wobble).
                rawDpadCommitted = _dpadLockedDirection;
            }
            else
            {
                // Not locked, or the locked cardinal was released. Check if it's a pure cardinal.
                int bitCount = 0;
                ushort temp = rawDpadCommitted;
                while (temp > 0) { bitCount += temp & 1; temp >>= 1; }

                if (bitCount == 1)
                {
                    _dpadLockedDirection = rawDpadCommitted; // Lock the pure cardinal
                }
                else
                {
                    _dpadLockedDirection = 0; // It's a diagonal pressed from neutral, don't lock
                }
            }

            ushort dpadCommitted = rawDpadCommitted;

            // --- DPad: detect diagonals first, then suppress conflicting cardinals ---
            bool dUp = (dpadCommitted & 0x0001) != 0;
            bool dDown = (dpadCommitted & 0x0002) != 0;
            bool dLeft = (dpadCommitted & 0x0004) != 0;
            bool dRight = (dpadCommitted & 0x0008) != 0;

            bool diagLU = dLeft && dUp;
            bool diagLD = dLeft && dDown;
            bool diagRU = dRight && dUp;
            bool diagRD = dRight && dDown;
            bool anyDiag = diagLU || diagLD || diagRU || diagRD;

            ProcessButtonState("DPadLeftUp", diagLU);
            ProcessButtonState("DPadLeftDown", diagLD);
            ProcessButtonState("DPadRightUp", diagRU);
            ProcessButtonState("DPadRightDown", diagRD);

            // When a diagonal is active, suppress both its cardinal components so they
            // don't also fire their own mappings (e.g. DPadLeft alone).
            ProcessButtonState("DPadUp", anyDiag ? false : dUp);
            ProcessButtonState("DPadDown", anyDiag ? false : dDown);
            ProcessButtonState("DPadLeft", anyDiag ? false : dLeft);
            ProcessButtonState("DPadRight", anyDiag ? false : dRight);

            // Analog trigger zones (exclusive: only one fires at a time)
            byte ltLight = _config.TriggerLightThreshold;
            byte ltHard = _config.TriggerHardThreshold;
            // Hard zone fires as an additional event on top of the light zone.
            // Do NOT use mutually-exclusive ranges ??that would cause a spurious
            // release + re-press of the light-zone action when crossing the threshold.
            // On analog triggers the hard zone is a pressure threshold; on digital
            // triggers (Switch ZL/ZR) it becomes a hold-dwell so two-stage bindings
            // still work — both handled by TriggerState.IsHard.
            long triggerHardNowMs = Environment.TickCount64;
            double hardDwell = _config.TriggerDigitalHardDwellMs;
            ProcessButtonState("LT_Hard", _ltTrigger.IsHard(lt, ltLight, ltHard, hardDwell, triggerHardNowMs));
            ProcessButtonState("LT", lt >= ltLight);
            ProcessButtonState("RT_Hard", _rtTrigger.IsHard(rt, ltLight, ltHard, hardDwell, triggerHardNowMs));
            ProcessButtonState("RT", rt >= ltLight);

            LogTriggerValue("LT", lt);
            LogTriggerValue("RT", rt);
        }

        private static readonly Dictionary<string, byte> _lastTriggerValue = new();
        private static void LogTriggerValue(string name, byte value)
        {
            if (_lastTriggerValue.TryGetValue(name, out byte prev) && prev == value) return;
            _lastTriggerValue[name] = value;
            if (value > 0 || (prev > 0))   // log press and release
                LogVerbose($"[Trigger] {name} = {value}");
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

        internal static void UpdateLayer2Hold(ushort buttons, long nowMs,
            short lx = 0, short ly = 0, short rx = 0, short ry = 0)
        {
            if (!_mappingActive || !_config.EnableButtonMappings || _layer2Active ||
                _customKeyboardOverlayVisible || _quickActionOverlayVisible ||
                _lbPressStart == DateTime.MinValue || (buttons & 0x0100) == 0)
                return;

            // Widen before Abs: short.MinValue is a valid full stick deflection.
            int dz = _config.Deadzone;
            bool stickGesture = _config.EnableStickGestures &&
                (Math.Abs((int)lx) > dz || Math.Abs((int)ly) > dz ||
                 Math.Abs((int)rx) > dz || Math.Abs((int)ry) > dz);
            if (!stickGesture && nowMs - _lbPressTickMs < 300) return;

            _layer2Active = true;
            Log(stickGesture ? "[Buttons] LB + Stick -> activating Layer 2 immediately"
                : "[Buttons] LB Hold 300ms -> activating Layer 2");
            ShowL2HintOverlay();
        }

        private static void ProcessButtonState(string btnName, bool isPressed)
        {
            if (!_prevButtonStates.TryGetValue(btnName, out bool prevPressed))
            {
                _prevButtonStates[btnName] = false;
                prevPressed = false;
            }

            if (isPressed == prevPressed) return; // No change

            // ── OSK-only RT special case (AGENTS.md §3 exception) ──
            // While the on-screen keyboard is visible, RT cycles the input method
            // (Win+Space) instead of acting as a mouse right-click. The OSK eats
            // generic hotkeys sent via SendInput, so we have to fire the
            // activation on this thread before synthesising the key combo. This
            // only fires on the rising edge of the trigger.
            if (btnName == "RT" && isPressed && _config.EnableOskRtSwitchInputMethod &&
                IsTouchKeyboardVisible())
            {
                _prevButtonStates[btnName] = true;
                Log($"[OskRt] RT pressed while OSK visible -> switching input method");
                SwitchInputMethod("RT");
                return;
            }

            if (btnName == "LB")
            {
                _prevButtonStates[btnName] = isPressed;
                if (isPressed)
                {
                    _lbPressStart = DateTime.UtcNow;
                    _lbComboTriggered = false;

                    // Evaluated on the polling thread. A disposed Timer callback
                    // could previously run after release/disconnect and re-enable
                    // gestures, leaving the right-stick mouse unresponsive.
                    _lbPressTickMs = Environment.TickCount64;
                }
                else
                {
                    _lastLbReleaseTime = DateTime.UtcNow;

                    bool wasLayer2 = _layer2Active;
                    _layer2Active = false;
                    // A Layer 2 action must not keep repeating after its held
                    // modifiers are released (e.g. Ctrl+C turning into plain C).
                    if (_repeatingButtonLayer2)
                    {
                        _repeatingButtonName = null;
                        _repeatingButtonLayer2 = false;
                        _buttonIsRepeating = false;
                    }
                    ReleaseLayer2Modifiers();
                    HideL2HintOverlay();
                    CancelStickGestures();
                    HideStickGestureOverlay();

                    if (!wasLayer2 && !_lbComboTriggered && _lbPressStart != DateTime.MinValue)
                    {
                        double heldMs = (DateTime.UtcNow - _lbPressStart).TotalMilliseconds;
                        Log($"[Buttons] LB Quick Tap ({heldMs:F0}ms) -> triggering ShowQuickActions");
                        ExecuteButtonAction(new ButtonAction { Action = "ShowQuickActions" }, true);
                    }
                    else if (wasLayer2)
                    {
                        Log("[Buttons] LB Release -> deactivating Layer 2");
                    }
                    _lbPressStart = DateTime.MinValue;
                }
                return;
            }

            _prevButtonStates[btnName] = isPressed;

            if (isPressed)
            {
                if (btnName != "LB" && _lbPressStart != DateTime.MinValue)
                {
                    _lbComboTriggered = true;
                }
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
                    Log($"[Buttons] Press: {btnName} → {effectiveMapping.Action} ({effectiveMapping.Label}) [Process: {GetActiveProcessName()}]");
                    ExecuteButtonAction(effectiveMapping, true, btnName);

                    // Handle repeating trigger (KeyPress with Turbo, or MouseScroll actions)
                    bool isRepeatable = (effectiveMapping.Action.Equals("KeyPress", StringComparison.OrdinalIgnoreCase) && effectiveMapping.Turbo) ||
                                        (effectiveMapping.Action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase) && effectiveMapping.Turbo) ||
                                        effectiveMapping.Action.Equals("MouseScrollDown", StringComparison.OrdinalIgnoreCase) ||
                                        effectiveMapping.Action.Equals("MouseScrollUp", StringComparison.OrdinalIgnoreCase) ||
                                        effectiveMapping.Action.Equals("MouseScrollLeft", StringComparison.OrdinalIgnoreCase) ||
                                        effectiveMapping.Action.Equals("MouseScrollRight", StringComparison.OrdinalIgnoreCase);

                    if (isRepeatable)
                    {
                        _repeatingButtonName = btnName;
                        _repeatingButtonLayer2 = _layer2Active && _layer2Eligible.Contains(btnName);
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
                    Log($"[Buttons] Release: {btnName} → {mapping.Action} ({mapping.Label})");
                    ExecuteButtonAction(mapping, false, btnName);
                    _activeButtonMappings.Remove(btnName);
                }

                if (_repeatingButtonName == btnName)
                {
                    _repeatingButtonName = null;
                    _repeatingButtonLayer2 = false;
                }
            }
        }

        private static readonly Dictionary<int, bool> _prevGameModeComboStates = new();
        // A component remains consumed until it is physically released.  This also
        // prevents a partial chord release from turning a held face button into a
        // late ordinary press.
        private static ushort _gameModeConsumedButtons;

        private static ushort ProcessGameModeCombos(ushort wButtons)
        {
            if (_config.GameModeMappings == null) return 0;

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
                    if (isPressed)
                        _gameModeConsumedButtons |= mapping.ParsedTriggerMask;
                }
            }

            // Clear only components that are no longer physically held.
            _gameModeConsumedButtons &= wButtons;
            return _gameModeConsumedButtons;
        }

        internal static void ExecuteButtonAction(ButtonAction mapping, bool isPressed, string btnName = "")
        {
            if (isPressed && _l2TaskSwitcherOpen && (btnName.StartsWith("DPad") || btnName.StartsWith("LStick")))
            {
                Log($"[TaskSwitcher] Suppressing {btnName} because Windows natively navigates the Task Switcher.");
                return;
            }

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
                        if (_layer2Active)
                        {
                            // Layer 2: keep the MODIFIERS (all but the last key) held for
                            // the duration of Layer 2, but TAP the action key (last) so it
                            // fires exactly once.  Holding the action key down lets Windows
                            // key auto-repeat fire it again (e.g. Alt+Tab advancing several
                            // windows from a single press).
                            var newModifiers = new HashSet<ushort>();
                            for (int i = 0; i < mapping.ParsedVirtualKeys.Count - 1; i++)
                                newModifiers.Add(mapping.ParsedVirtualKeys[i]);

                            // Release stale modifiers from a previous combo.
                            var stale = new List<ushort>();
                            foreach (var held in _layer2HeldModifiers)
                                if (!newModifiers.Contains(held))
                                    stale.Add(held);
                            foreach (var vk in stale)
                            {
                                Log($"[L2-Combo] Releasing stale modifier VK={vk} (0x{vk:X2})");
                                InputSimulator.SendKeyUp(vk, IsKeyExtended(vk));
                                _layer2HeldModifiers.Remove(vk);
                            }

                            // Hold the required modifiers (only press ones not already down).
                            foreach (var vk in newModifiers)
                            {
                                if (!_layer2HeldModifiers.Contains(vk))
                                {
                                    Log($"[L2-Combo] Pressing modifier VK={vk} (0x{vk:X2})");
                                    InputSimulator.SendKeyDown(vk, IsKeyExtended(vk));
                                }
                                _layer2HeldModifiers.Add(vk);
                            }


                            ushort actionVk = mapping.ParsedVirtualKeys[mapping.ParsedVirtualKeys.Count - 1];
                            bool hasAlt = newModifiers.Any(vk => vk == 0x12 || vk == 0xA4 || vk == 0xA5); // VK_MENU
                            bool isAltTab = hasAlt && (actionVk == 0x09); // VK_TAB

                            // Tap the action key once (single SendInput to avoid auto-repeat).
                            Log($"[L2-Combo] Tapping action key VK={actionVk} (0x{actionVk:X2})");
                            InputSimulator.SendKeyTap(actionVk, IsKeyExtended(actionVk));

                            if (isAltTab)
                            {
                                _l2TaskSwitcherOpen = true;
                            }
                        }
                        else
                        {
                            for (int i = 0; i < mapping.ParsedVirtualKeys.Count; i++)
                                InputSimulator.SendKeyDown(mapping.ParsedVirtualKeys[i], IsKeyExtended(mapping.ParsedVirtualKeys[i]));
                        }
                    }
                    else
                    {
                        if (_layer2Active)
                        {
                            // Action key was already tapped on press; modifiers persist
                            // until LB release (ReleaseLayer2Modifiers). Nothing to do.
                        }
                        else
                        {
                            for (int i = mapping.ParsedVirtualKeys.Count - 1; i >= 0; i--)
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
            else if (mapping.Action.Equals("MouseScrollLeft", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed) InputSimulator.SendMouseScrollH(-120); // Scroll left
            }
            else if (mapping.Action.Equals("MouseScrollRight", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed) InputSimulator.SendMouseScrollH(120); // Scroll right
            }
            else if (mapping.Action.Equals("ShowQuickActions", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed)
                {
                    Log($"[QuickAction] ShowQuickActions triggered, uiCtx={_uiSyncContext != null}, actions={_config.QuickActions.Count}");
                    ShowQuickActionOverlay();
                }
            }
            else if (mapping.Action.Equals("ShowCustomKeyboard", StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed)
                {
                    ShowCustomKeyboardOverlay();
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

        internal static void StartStickCalibration()
        {
            if (_calibrating) return;
            Log("[Calibration] Starting... keep both sticks at rest for 2 seconds...");
            _calibrateCount = 0;
            _calibrateSumRX = _calibrateSumRY = _calibrateSumLX = _calibrateSumLY = 0;
            _lastStickProcessTime = DateTime.MinValue;
            _calibrating = true;
            try { Console.Beep(1000, 200); } catch { }


            var t = new System.Threading.Timer(_ =>
            {
                _calibrating = false;
                if (_calibrateCount > 0)
                {
                    _learned.RStickDriftOffsetX = (int)(_calibrateSumRX / _calibrateCount);
                    _learned.RStickDriftOffsetY = (int)(_calibrateSumRY / _calibrateCount);
                    _learned.LStickDriftOffsetX = (int)(_calibrateSumLX / _calibrateCount);
                    _learned.LStickDriftOffsetY = (int)(_calibrateSumLY / _calibrateCount);
                    SaveLearnedConfiguration();
                    Log($"[Calibration] Done! R=({_learned.RStickDriftOffsetX},{_learned.RStickDriftOffsetY}) L=({_learned.LStickDriftOffsetX},{_learned.LStickDriftOffsetY})");
                    try { Console.Beep(1200, 300); } catch { }
                }
            }, null, 2000, System.Threading.Timeout.Infinite);
        }

        private static void ShowL2HintOverlay()
        {
            _uiSyncContext?.Post(_ =>
            {
                try
                {
                    _l2HintOverlay?.Close();
                    _l2HintOverlay = new Layer2HintOverlay();
                    _l2HintOverlay.Show();
                    TrayApplicationContext.HideFromAltTab(_l2HintOverlay.Handle);
                    Log("[UI] Layer 2 Hint Overlay shown successfully.");
                }
                catch (Exception ex)
                {
                    Log($"[UI] Error showing Layer 2 Hint Overlay: {ex.Message}");
                }
            }, null);
        }

        private static void HideL2HintOverlay()
        {
            _uiSyncContext?.Post(_ =>
            {
                try
                {
                    if (_l2HintOverlay != null)
                    {
                        _l2HintOverlay.Close();
                        _l2HintOverlay.Dispose();
                        _l2HintOverlay = null;
                        Log("[UI] Layer 2 Hint Overlay hidden and disposed.");
                    }
                }
                catch (Exception ex)
                {
                    Log($"[UI] Error hiding Layer 2 Hint Overlay: {ex.Message}");
                }
            }, null);
        }

        private static void CloseXboxLauncher()
        {
            if (!_xboxLauncherOpen) return;
            _xboxLauncherOpen = false;
            _uiSyncContext?.Post(_ => _quickActionOverlay?.Close(), null);
        }

        private static void ShowQuickActionOverlay(bool xboxLauncher = false)
        {
            if (_uiSyncContext == null || _xboxLauncherOpen) return;
            var actions = xboxLauncher ? XboxLauncher.CreateActions() : new List<ButtonAction>(_config.QuickActions);
            if (!xboxLauncher)
            {
                string activeProcess = GetActiveProcessName().ToLowerInvariant();
                if (_config.AppSpecificQuickActions.TryGetValue(activeProcess, out var appActions))
                    actions.AddRange(appActions);
                foreach (var a in actions) ParseButtonAction(a);
            }

            if (actions.Count == 0) return;

            // Release all inputs before showing overlay
            TransitionTo(Direction.None);
            ReleaseAllButtons();
            _ovPrevUp = _ovPrevDown = _ovPrevLeft = _ovPrevRight = _ovPrevA = _ovPrevB = false;
            _ovStickLastMove = DateTime.MinValue;
            _xboxLauncherOpen = xboxLauncher;

            _uiSyncContext.Post(_ =>
            {
                // Focus can change while this callback waits on the UI thread.
                if (xboxLauncher && !_xboxLauncherOpen) return;
                if (ForegroundPolicy.IsXboxApp(GetActiveProcessName()))
                {
                    if (xboxLauncher) _xboxLauncherOpen = false;
                    return;
                }
                _quickActionOverlay?.Close();
                // Shell activation should run on the STA UI thread, never in the poll loop.
                _quickActionOverlay = new QuickActionOverlay(actions,
                    xboxLauncher ? XboxLauncher.Launch : QueueQuickAction, xboxLauncher);
                _quickActionOverlay.FormClosed += (s, e) =>
                {
                    if (xboxLauncher) _xboxLauncherOpen = false;
                    else _quickActionOverlayVisible = false;
                    _quickActionOverlay = null;
                };
                _quickActionOverlayVisible = !xboxLauncher;
                _quickActionOverlay.Show();
                if (_quickActionOverlay != null)
                    TrayApplicationContext.HideFromAltTab(_quickActionOverlay.Handle);
            }, null);
        }

        private static DateTime _ovStickLastMove = DateTime.MinValue;
        private const int OV_STICK_DEADZONE = 8000;
        private const int OV_STICK_REPEAT_MS = 150;

        private static void HandleOverlayInput(ushort wButtons, short thumbLX = 0, short thumbLY = 0)
        {
            bool dUp = (wButtons & 0x0001) != 0;
            bool dDown = (wButtons & 0x0002) != 0;
            bool dLeft = (wButtons & 0x0004) != 0;
            bool dRight = (wButtons & 0x0008) != 0;
            bool a = (wButtons & 0x1000) != 0;
            bool b = (wButtons & 0x2000) != 0;

            // DPad edge-trigger navigation
            if (dUp && !_ovPrevUp) _uiSyncContext?.Post(_ => _quickActionOverlay?.MoveUp(), null);
            if (dDown && !_ovPrevDown) _uiSyncContext?.Post(_ => _quickActionOverlay?.MoveDown(), null);
            if (dLeft && !_ovPrevLeft) _uiSyncContext?.Post(_ => _quickActionOverlay?.MoveLeft(), null);
            if (dRight && !_ovPrevRight) _uiSyncContext?.Post(_ => _quickActionOverlay?.MoveRight(), null);
            if (a && !_ovPrevA)
            {
                // Prevent A from triggering its normal mapping after overlay closes
                _prevButtonStates["A"] = true;
                _uiSyncContext?.Post(_ => _quickActionOverlay?.Confirm(), null);
            }
            if (b && !_ovPrevB)
            {
                // Prevent B from triggering its normal mapping after overlay closes
                _prevButtonStates["B"] = true;
                _uiSyncContext?.Post(_ => _quickActionOverlay?.Close(), null);
            }

            _ovPrevUp = dUp; _ovPrevDown = dDown; _ovPrevLeft = dLeft; _ovPrevRight = dRight;
            _ovPrevA = a; _ovPrevB = b;

            // Left stick navigation with auto-repeat
            bool stickUp = thumbLY > OV_STICK_DEADZONE;
            bool stickDown = thumbLY < -OV_STICK_DEADZONE;
            bool stickLeft = thumbLX < -OV_STICK_DEADZONE;
            bool stickRight = thumbLX > OV_STICK_DEADZONE;

            if (stickUp || stickDown || stickLeft || stickRight)
            {
                double ms = (DateTime.UtcNow - _ovStickLastMove).TotalMilliseconds;
                if (_ovStickLastMove == DateTime.MinValue || ms >= OV_STICK_REPEAT_MS)
                {
                    _ovStickLastMove = DateTime.UtcNow;
                    if (stickUp)
                        _uiSyncContext?.Post(_ => _quickActionOverlay?.MoveUp(), null);
                    else if (stickDown)
                        _uiSyncContext?.Post(_ => _quickActionOverlay?.MoveDown(), null);
                    else if (stickLeft)
                        _uiSyncContext?.Post(_ => _quickActionOverlay?.MoveLeft(), null);
                    else
                        _uiSyncContext?.Post(_ => _quickActionOverlay?.MoveRight(), null);
                }
            }
            else
            {
                _ovStickLastMove = DateTime.MinValue;
            }
        }

        private static void ShowCustomKeyboardOverlay()
        {
            // Release all inputs before showing overlay
            TransitionTo(Direction.None);
            ReleaseAllButtons();
            // Clean up Layer 2 and Gestures state when overlay is shown
            _layer2Active = false;
            _lbPressStart = DateTime.MinValue;
            _lbComboTriggered = true;
            ReleaseLayer2Modifiers();
            HideL2HintOverlay();
            CancelStickGestures();
            HideStickGestureOverlay();

            _ckPrevUp = _ckPrevDown = _ckPrevLeft = _ckPrevRight = _ckPrevA = _ckPrevB = _ckPrevX = _ckPrevY = false;
            _ckActiveRepeatKey = null;
            _ckPrevRing = -1;
            _ckPrevSector = -1;
            _ckPrevShiftActive = false;
            _ckRbReleased = false;

            _uiSyncContext?.Post(_ =>
            {
                try
                {
                    _customKeyboardOverlay?.Close();
                    _customKeyboardOverlay = new CustomKeyboardOverlay();
                    _customKeyboardOverlay.FormClosed += (s, e) =>
                    {
                        _customKeyboardOverlayVisible = false;
                        _customKeyboardOverlay = null;
                        Log("[CustomKeyboard] Overlay closed.");
                    };

                    // Reset tracking variables to force synchronisation on next poll tick
                    _ckPrevRing = -1;
                    _ckPrevSector = -1;
                    _ckPrevShiftActive = false;

                    _customKeyboardOverlay.Show();
                    _customKeyboardOverlayVisible = true;
                    TrayApplicationContext.HideFromAltTab(_customKeyboardOverlay.Handle);
                    Log("[CustomKeyboard] Overlay shown successfully.");
                }
                catch (Exception ex)
                {
                    Log($"[CustomKeyboard] Failed to show overlay: {ex.Message}\n{ex.StackTrace}");
                    _customKeyboardOverlayVisible = false;
                    _customKeyboardOverlay = null;
                }
            }, null);
        }

        private static void HandleCustomKeyboardInput(ushort wButtons, byte lt, byte rt, short thumbLX, short thumbLY)
        {
            bool dUp = (wButtons & 0x0001) != 0;
            bool dDown = (wButtons & 0x0002) != 0;
            bool dLeft = (wButtons & 0x0004) != 0;
            bool dRight = (wButtons & 0x0008) != 0;
            bool a = (wButtons & 0x1000) != 0;
            bool b = (wButtons & 0x2000) != 0;
            bool x = (wButtons & 0x4000) != 0;
            bool y = (wButtons & 0x8000) != 0;

            // Shift detection: LB is 0x0100, or Left Trigger is pulled (lt > 50)
            bool shiftActive = (lt > 50) || ((wButtons & 0x0100) != 0);
            if (shiftActive != _ckPrevShiftActive)
            {
                _ckPrevShiftActive = shiftActive;
                _uiSyncContext?.Post(_ => _customKeyboardOverlay?.SetShift(shiftActive), null);
            }

            // Calculate selection from stick coords
            double rawR = Math.Sqrt((double)thumbLX * thumbLX + (double)thumbLY * thumbLY);
            double r = rawR / 32768.0;
            if (r > 1.0) r = 1.0;

            int ring = -1;
            int sector = -1;

            if (r >= 0.15)
            {
                double rNorm = (r - 0.15) / 0.85;
                ring = (int)(rNorm * 6.0);
                if (ring < 0) ring = 0;
                if (ring > 5) ring = 5;

                double angle = Math.Atan2(thumbLY, thumbLX) * 180.0 / Math.PI;
                double shiftedAngle = (90.0 - angle) + 15.0;
                if (shiftedAngle < 0) shiftedAngle += 360.0;
                if (shiftedAngle >= 360.0) shiftedAngle -= 360.0;
                sector = (int)(shiftedAngle / 30.0) % 12;
            }

            if (ring != _ckPrevRing || sector != _ckPrevSector)
            {
                if (ring != -1 && sector != -1 && _config.HapticSectorChange)
                {
                    TriggerHapticRumble(15000, 15000, 25);
                }
                _ckPrevRing = ring;
                _ckPrevSector = sector;
                _uiSyncContext?.Post(_ => _customKeyboardOverlay?.UpdateSelection(ring, sector), null);
            }

            // Repeating buttons logic (DPad, X, Y)
            string? currentHeldKey = null;
            if (dUp) currentHeldKey = "Up";
            else if (dDown) currentHeldKey = "Down";
            else if (dLeft) currentHeldKey = "Left";
            else if (dRight) currentHeldKey = "Right";
            else if (x) currentHeldKey = "Back";
            else if (y) currentHeldKey = "Space";

            if (currentHeldKey != null)
            {
                if (_ckActiveRepeatKey != currentHeldKey)
                {
                    // Newly pressed
                    _ckActiveRepeatKey = currentHeldKey;
                    _ckRepeatStartTime = DateTime.UtcNow;
                    _ckLastRepeatTime = DateTime.UtcNow;
                    SendCkKey(currentHeldKey);
                }
                else
                {
                    // Held down
                    double totalMs = (DateTime.UtcNow - _ckRepeatStartTime).TotalMilliseconds;
                    if (totalMs >= 400) // repeat delay
                    {
                        double repeatIntervalMs = 50; // repeat rate
                        double elapsedMs = (DateTime.UtcNow - _ckLastRepeatTime).TotalMilliseconds;
                        if (elapsedMs >= repeatIntervalMs)
                        {
                            _ckLastRepeatTime = DateTime.UtcNow;
                            SendCkKey(currentHeldKey);
                        }
                    }
                }
            }
            else
            {
                _ckActiveRepeatKey = null;
            }

            // A: Confirm/Type selected symbol
            if (a && !_ckPrevA)
            {
                _prevButtonStates["A"] = true;
                if (ring != -1 && sector != -1 && _config.HapticKeyType)
                {
                    TriggerHapticRumble(40000, 40000, 50);
                }
                _uiSyncContext?.Post(_ =>
                {
                    if (!ForegroundPolicy.IsXboxApp(GetActiveProcessName()))
                        _customKeyboardOverlay?.TypeSelectedKey();
                }, null);
            }

            // B: Cancel/Close
            if (b && !_ckPrevB)
            {
                _prevButtonStates["B"] = true;
                _uiSyncContext?.Post(_ => _customKeyboardOverlay?.Close(), null);
            }

            // Forward RB and RT to ProcessButtonState to preserve standard mouse click functionality
            bool rbPressed = (wButtons & 0x0200) != 0;
            if (!rbPressed)
            {
                _ckRbReleased = true;
            }

            if (_ckRbReleased)
            {
                ProcessButtonState("RB", rbPressed);
            }
            else
            {
                _prevButtonStates["RB"] = false;
            }

            byte ltLight = _config.TriggerLightThreshold;
            bool rtPressed = rt >= ltLight;
            ProcessButtonState("RT", rtPressed);

            _ckPrevUp = dUp;
            _ckPrevDown = dDown;
            _ckPrevLeft = dLeft;
            _ckPrevRight = dRight;
            _ckPrevA = a;
            _ckPrevB = b;
            _ckPrevX = x;
            _ckPrevY = y;
        }

        private static void SendCkKey(string key)
        {
            switch (key)
            {
                case "Up": InputSimulator.SendKeyTap(0x26, true); break;
                case "Down": InputSimulator.SendKeyTap(0x28, true); break;
                case "Left": InputSimulator.SendKeyTap(0x25, true); break;
                case "Right": InputSimulator.SendKeyTap(0x27, true); break;
                case "Back": InputSimulator.SendKeyTap(0x08, false); break;
                case "Space": InputSimulator.SendKeyTap(0x20, false); break;
            }
        }

        /// <summary>
        /// Release all modifier keys that were held by Layer 2 combos (so LB acts as the modifier).
        /// </summary>
        private static void ReleaseLayer2Modifiers()
        {
            InputSimulator.ReleasePendingKeyTaps();
            foreach (var vk in _layer2HeldModifiers)
            {
                InputSimulator.SendKeyUp(vk, IsKeyExtended(vk));
            }
            _layer2HeldModifiers.Clear();
            _l2TaskSwitcherOpen = false;
        }

        internal static void ReleaseAllButtons()
        {
            InputSimulator.CancelPendingInput();
            bool hadLayer2 = _layer2Active || _lbPressStart != DateTime.MinValue;
            _lbPressStart = DateTime.MinValue;
            _lbPressTickMs = 0;
            _layer2Active = false;
            ReleaseLayer2Modifiers();
            _dpadLockedDirection = 0;
            _dpadDebouncer.Update(0, Environment.TickCount64, 0);
            if (hadLayer2)
            {
                HideL2HintOverlay();
                CancelStickGestures();
                HideStickGestureOverlay();
            }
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
            _repeatingButtonLayer2 = false;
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

        private static AppConfig CreateDefaultConfiguration()
        {
            var config = new AppConfig();
            config.BaseMode = "Auto";
            config.ControlHardwareMode = true;
            config.EnableLStickDynamicRepeat = true;
            config.LStickRepeatIntervalMaxMs = 400;
            config.LStickRepeatDelayMaxMs = 400;
            config.EnableTerminalStrictMode = true;
            config.TerminalStartAngleThresholdDegrees = 15.0;
            config.TerminalKeepAngleThresholdDegrees = 45.0;
            config.TerminalProcesses = new List<string> { "windowsterminal", "powershell", "cmd", "conhost", "openconsole", "bash", "wsl", "git-bash", "mintty", "tabby" };
            config.TerminalRepeatDelayMinMs = 300;
            config.TerminalRepeatDelayMaxMs = 400;
            config.TerminalRepeatIntervalMinMs = 120;
            config.TerminalRepeatIntervalMaxMs = 400;
            config.LStickAxisSnapRangeDegrees = 15.0;
            config.EnableLStickAxisLock = false;
            config.EnableTerminalAxisLock = true;
            config.VerticalSectorAngleDegrees = 110.0;

            // Linearity Optimizations
            config.EnableDynamicMouseSmoothing = true;
            config.MinMouseSmoothingFactor = 0.05;
            config.MaxMouseSmoothingFactor = 0.85;
            config.MouseCurveMode = MouseCurveMode.Linear;
            config.PiecewiseMouseThreshold = 0.60;
            config.PiecewiseMouseLowSpeedMax = 0.30;
            config.EnableAmplitudeDependentAcceleration = true;
            config.MouseAccelerationMagnitudeThreshold = 0.50;
            config.AutoDetectMouseYAxisRatio = true;

            config.EnableEllipticalDeadzone = true;
            config.RStickDeadzoneX = 0;
            config.RStickDeadzoneY = 0;
            config.EnableMouseInertia = false;
            config.MouseInertiaDeceleration = 300.0;
            config.MouseInertiaThreshold = 5.0;

            config.EnableDualStickPrecision = true;
            config.DualStickPrecisionReductionLimit = 0.70;

            config.EnableDualStickDirectionalSpeed = true;
            config.DualStickSameDirectionBoostLimit = 0.50;
            config.DualStickOppositeDirectionReductionLimit = 0.70;

            config.EnableLtFrequencyScaling = true;
            config.LtMaxRepeatRateHz = 30.0;
            config.LtDigitalRampMs = 600.0;
            config.EnableLtMouseSpeedTransition = false;
            config.LtMouseDecelFactor = 1.00;
            config.LtMouseAccelFactor = 2.00;

            config.EnableRtMouseSpeedTransition = false;
            config.RtMouseDecelFactor = 1.00;
            config.RtMouseAccelFactor = 2.00;

            config.EnableLtSmoothingControl = true;
            config.LtExtremeSmoothingTarget = 0.03;

            // OSK cursor precision (AGENTS.md §1, §6): slow the right-stick
            // mouse down while the cursor is over the on-screen keyboard, so
            // the small key targets are easier to aim at.
            config.EnableOskCursorPrecision = true;
            config.OskCursorSpeedMultiplier = 0.40;
            config.OskCursorEdgePaddingPx = 8;

            config.AppSpecificModes["tabtip"] = "Gamepad";
            config.AppSpecificModes["textinputhost"] = "Gamepad";
            config.AppSpecificModes["osk"] = "Gamepad";

            config.ButtonMappings["A"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Enter", Turbo = true, Label = "Enter" };
            config.ButtonMappings["B"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Esc", Turbo = true, Label = "Escape" };
            config.ButtonMappings["X"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Backspace", Turbo = true, Label = "Backspace" };
            config.ButtonMappings["Y"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Space", Turbo = false, Label = "Space" };

            config.ButtonMappings["LB"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Ctrl", Turbo = false, Label = "Ctrl" };
            config.ButtonMappings["LT"] = new ButtonAction { Action = "None", Label = "None" };

            config.ButtonMappings["RB"] = new ButtonAction { Action = "MouseLeftClick", Label = "Mouse L-Click" };
            config.ButtonMappings["RT"] = new ButtonAction { Action = "MouseRightClick", Label = "Mouse R-Click" };

            config.ButtonMappings["DPadLeft"] = new ButtonAction { Action = "MouseScrollLeft", Label = "Scroll Left" };
            config.ButtonMappings["DPadRight"] = new ButtonAction { Action = "MouseScrollRight", Label = "Scroll Right" };
            config.ButtonMappings["DPadUp"] = new ButtonAction { Action = "MouseScrollUp", Label = "Scroll Up" };
            config.ButtonMappings["DPadDown"] = new ButtonAction { Action = "MouseScrollDown", Label = "Scroll Down" };

            config.ButtonMappings["LStickClick"] = new ButtonAction { Action = "ShowOSK", Label = "Virtual Keyboard" };
            config.ButtonMappings["RStickClick"] = new ButtonAction
            {
                Action = "ComboPress",
                VirtualKeys = new List<string> { "Win", "Tab" },
                Label = "工作檢視 (Win+Tab)"
            };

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

            config.AppSpecificMappings["chrome"] = browserSpecificMappings;
            config.AppSpecificMappings["firefox"] = new Dictionary<string, ButtonAction>(browserSpecificMappings);

            config.QuickActions = new List<ButtonAction>
            {
                new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "A" }, Label = "全選 (Ctrl+A)" },
                new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "X" }, Label = "剪下 (Ctrl+X)" },
                new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "C" }, Label = "複製 (Ctrl+C)" },
                new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "V" }, Label = "貼上 (Ctrl+V)" },
                new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "Z" }, Label = "復原 (Ctrl+Z)" },
                new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "R" }, Label = "重做 (Ctrl+R)" },
                new() { Action = "CalibrateStick", Label = "校正搖桿" },
            };
            config.AppSpecificQuickActions = new();
            config.ButtonMappings["LB"] = new ButtonAction { Action = "ShowQuickActions", Label = "快速鍵選單" };

            config.LongPressLibraryAction = new ButtonAction { Action = "KeyPress", VirtualKey = "Win", Label = "Windows Key" };
            config.LongPressControlCenterAction = new ButtonAction { Action = "KeyPress", VirtualKey = "Win", Label = "Windows Key" };

            // Default GameModeMappings (e.g. Back + X -> Alt + R, Back + B -> Alt + Z)
            config.GameModeMappings = new List<GameModeComboMapping>
            {
                new()
                {
                    TriggerButtons = new List<string> { "Back", "X" },
                    Action = new ButtonAction
                    {
                        Action = "ComboPress",
                        VirtualKeys = new List<string> { "Alt", "R" },
                        Label = "Alt+R"
                    }
                },
                new()
                {
                    TriggerButtons = new List<string> { "Back", "B" },
                    Action = new ButtonAction
                    {
                        Action = "ComboPress",
                        VirtualKeys = new List<string> { "Alt", "Z" },
                        Label = "Alt+Z"
                    }
                }
            };

            // Default stick gestures (Layer 2 + stick direction)
            config.EnableStickGestures = true;
            config.LeftStickGestures = new()
            {
                [Direction.Left] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "Shift", "Tab" }, Label = "上一分頁 (Ctrl+Shift+Tab)" },
                [Direction.Right] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "Tab" }, Label = "下一分頁 (Ctrl+Tab)" },
                [Direction.Up] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "T" }, Label = "開新分頁 (Ctrl+T)" },
                [Direction.Down] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "W" }, Label = "關閉分頁 (Ctrl+W)" },
            };
            config.RightStickGestures = new()
            {
                [Direction.Up] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "F" }, Label = "尋找 (Ctrl+F)" },
                [Direction.Down] = new ButtonAction { Action = "KeyPress", VirtualKey = "F5", Label = "重新整理 (F5)" },
                [Direction.Left] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Alt", "Left" }, Label = "上一頁 (Alt+)" },
                [Direction.Right] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Alt", "Right" }, Label = "下一頁 (Alt+)" },
            };
            return config;
        }

        internal static bool MergeConfiguration(AppConfig source, AppConfig? target = null)
        {
            var config = target ?? _config;
            // Override simple properties if they are present or not default
            config.Deadzone = source.Deadzone;
            config.StartAngleThresholdDegrees = source.StartAngleThresholdDegrees;
            config.KeepAngleThresholdDegrees = source.KeepAngleThresholdDegrees;
            config.RepeatDelayMs = source.RepeatDelayMs;
            config.RepeatIntervalMs = source.RepeatIntervalMs;
            config.DpadDebounceMs = source.DpadDebounceMs;
            config.EnableLStickDynamicRepeat = source.EnableLStickDynamicRepeat;
            config.LStickRepeatIntervalMaxMs = source.LStickRepeatIntervalMaxMs;
            config.LStickRepeatDelayMaxMs = source.LStickRepeatDelayMaxMs;
            config.EnableTerminalStrictMode = source.EnableTerminalStrictMode;
            config.TerminalStartAngleThresholdDegrees = source.TerminalStartAngleThresholdDegrees;
            config.TerminalKeepAngleThresholdDegrees = source.TerminalKeepAngleThresholdDegrees;
            config.TerminalRepeatDelayMinMs = source.TerminalRepeatDelayMinMs;
            config.TerminalRepeatDelayMaxMs = source.TerminalRepeatDelayMaxMs;
            config.TerminalRepeatIntervalMinMs = source.TerminalRepeatIntervalMinMs;
            config.TerminalRepeatIntervalMaxMs = source.TerminalRepeatIntervalMaxMs;
            config.LStickAxisSnapRangeDegrees = source.LStickAxisSnapRangeDegrees;
            config.EnableLStickAxisLock = source.EnableLStickAxisLock;
            config.EnableTerminalAxisLock = source.EnableTerminalAxisLock;
            config.VerticalSectorAngleDegrees = source.VerticalSectorAngleDegrees;
            config.MouseSpeed = source.MouseSpeed;
            config.MouseCurveMode = source.MouseCurveMode;
            config.MouseSpeedExponent = source.MouseSpeedExponent;
            config.MouseAccelerationTime = source.MouseAccelerationTime;
            config.MouseMaxAccelerationMultiplier = source.MouseMaxAccelerationMultiplier;
            config.MouseSmoothingFactor = source.MouseSmoothingFactor;
            config.MouseYAxisRatio = source.MouseYAxisRatio;
            config.MouseEdgeBoostThreshold = source.MouseEdgeBoostThreshold;
            config.MouseEdgeBoostMultiplier = source.MouseEdgeBoostMultiplier;
            config.TriggerLightThreshold = source.TriggerLightThreshold;
            config.TriggerHardThreshold = source.TriggerHardThreshold;
            config.TriggerDigitalHardDwellMs = source.TriggerDigitalHardDwellMs;

            // Gyro settings (Switch-Pro raw gyro + ROG Ally built-in IMU gyro)
            config.EnableGyroMouse = source.EnableGyroMouse;
            config.GyroSensitivityX = source.GyroSensitivityX;
            config.GyroSensitivityY = source.GyroSensitivityY;
            config.GyroDeadzone = source.GyroDeadzone;
            config.GyroHorizontalAxis = source.GyroHorizontalAxis;
            config.GyroInvertX = source.GyroInvertX;
            config.GyroInvertY = source.GyroInvertY;
            config.GyroActivationMode = source.GyroActivationMode;
            config.GyroActivationButton = source.GyroActivationButton;
            config.GyroSpace = source.GyroSpace;
            config.GyroAutoCalibrate = source.GyroAutoCalibrate;
            config.GyroEnableTightening = source.GyroEnableTightening;
            config.GyroTighteningThreshold = source.GyroTighteningThreshold;
            config.GyroEnableAcceleration = source.GyroEnableAcceleration;
            config.GyroSlowSens = source.GyroSlowSens;
            config.GyroFastSens = source.GyroFastSens;
            config.GyroSlowThreshold = source.GyroSlowThreshold;
            config.GyroFastThreshold = source.GyroFastThreshold;
            config.GyroEnableSmoothing = source.GyroEnableSmoothing;
            config.GyroSmoothingStrength = source.GyroSmoothingStrength;
            if (source.AppSpecificGyroSensitivity != null && source.AppSpecificGyroSensitivity.Count > 0)
                config.AppSpecificGyroSensitivity = source.AppSpecificGyroSensitivity;
            config.EnableAllyGyro = source.EnableAllyGyro;
            config.AllyGyroDeadzoneDegPerSec = source.AllyGyroDeadzoneDegPerSec;
            config.AllyGyroInvertX = source.AllyGyroInvertX;
            config.AllyGyroInvertY = source.AllyGyroInvertY;
            config.AllyGyroHorizontalAxis = source.AllyGyroHorizontalAxis;
            config.AllyGyroRequireLtBottom = source.AllyGyroRequireLtBottom;

            // Linearity Optimizations
            config.EnableDynamicMouseSmoothing = source.EnableDynamicMouseSmoothing;
            config.MinMouseSmoothingFactor = source.MinMouseSmoothingFactor;
            config.MaxMouseSmoothingFactor = source.MaxMouseSmoothingFactor;
            config.PiecewiseMouseThreshold = source.PiecewiseMouseThreshold;
            config.PiecewiseMouseLowSpeedMax = source.PiecewiseMouseLowSpeedMax;
            config.EnableAmplitudeDependentAcceleration = source.EnableAmplitudeDependentAcceleration;
            config.MouseAccelerationMagnitudeThreshold = source.MouseAccelerationMagnitudeThreshold;
            config.AutoDetectMouseYAxisRatio = source.AutoDetectMouseYAxisRatio;

            config.EnableEllipticalDeadzone = source.EnableEllipticalDeadzone;
            config.RStickDeadzoneX = source.RStickDeadzoneX;
            config.RStickDeadzoneY = source.RStickDeadzoneY;
            config.EnableMouseInertia = source.EnableMouseInertia;
            config.MouseInertiaDeceleration = source.MouseInertiaDeceleration;
            config.MouseInertiaThreshold = source.MouseInertiaThreshold;

            config.EnableDualStickPrecision = source.EnableDualStickPrecision;
            config.DualStickPrecisionReductionLimit = source.DualStickPrecisionReductionLimit;

            config.EnableDualStickDirectionalSpeed = source.EnableDualStickDirectionalSpeed;
            config.DualStickSameDirectionBoostLimit = source.DualStickSameDirectionBoostLimit;
            config.DualStickOppositeDirectionReductionLimit = source.DualStickOppositeDirectionReductionLimit;

            config.EnableLtFrequencyScaling = source.EnableLtFrequencyScaling;
            config.LtMaxRepeatRateHz = source.LtMaxRepeatRateHz;
            config.LtDigitalRampMs = source.LtDigitalRampMs;
            config.EnableLtMouseSpeedTransition = source.EnableLtMouseSpeedTransition;
            config.LtMouseDecelFactor = source.LtMouseDecelFactor;
            config.LtMouseAccelFactor = source.LtMouseAccelFactor;

            config.EnableRtMouseSpeedTransition = source.EnableRtMouseSpeedTransition;
            config.RtMouseDecelFactor = source.RtMouseDecelFactor;
            config.RtMouseAccelFactor = source.RtMouseAccelFactor;

            config.EnableLtSmoothingControl = source.EnableLtSmoothingControl;
            config.LtExtremeSmoothingTarget = source.LtExtremeSmoothingTarget;

            config.EnableOskCursorPrecision = source.EnableOskCursorPrecision;
            config.OskCursorSpeedMultiplier = source.OskCursorSpeedMultiplier;
            config.OskCursorEdgePaddingPx = source.OskCursorEdgePaddingPx;

            config.EnableLeftStickMapping = source.EnableLeftStickMapping;
            config.EnableRightStickMouse = source.EnableRightStickMouse;
            config.EnableButtonMappings = source.EnableButtonMappings;

            config.EnableStartBackToggle = source.EnableStartBackToggle;

            if (!string.IsNullOrEmpty(source.KeyMode))
                config.KeyMode = source.KeyMode;

            if (!string.IsNullOrEmpty(source.BaseMode))
                config.BaseMode = source.BaseMode;

            config.ControlHardwareMode = source.ControlHardwareMode;

            // Merge FullscreenWhitelist
            if (source.FullscreenWhitelist != null)
            {
                config.FullscreenWhitelist = new List<string>(source.FullscreenWhitelist);
            }

            // Merge TerminalProcesses
            if (source.TerminalProcesses != null)
            {
                config.TerminalProcesses = new List<string>(source.TerminalProcesses);
            }

            // Merge AppSpecificModes
            if (source.AppSpecificModes != null)
            {
                foreach (var kvp in source.AppSpecificModes)
                {
                    config.AppSpecificModes[kvp.Key] = kvp.Value;
                }
            }

            // Merge ActiveControllers
            if (source.ActiveControllers != null)
            {
                config.ActiveControllers = new List<string>(source.ActiveControllers);
            }

            // Merge AppSpecificMouseSpeed
            if (source.AppSpecificMouseSpeed != null)
                foreach (var kvp in source.AppSpecificMouseSpeed)
                    config.AppSpecificMouseSpeed[kvp.Key] = kvp.Value;

            // Stick drift offsets and stick range reaches are NOT merged here:
            // they live in config.learned.json (see LearnedConfig.cs) and are loaded
            // by LoadLearnedConfiguration() right before ConfigureCalibrators() seeds
            // the calibrators.  A pre-split config.json that still has these fields
            // is deserialised into the AppConfig object via System.Text.Json, but
            // those properties no longer exist on AppConfig, so they are simply
            // ignored — no migration code is needed because the values are not
            // destructive (the calibrators will re-learn them naturally).

            // Merge range calibration parameters (hand-tunable algorithm knobs)
            config.StickCalPlateauWindow = source.StickCalPlateauWindow;
            config.StickCalPlateauTightness = source.StickCalPlateauTightness;
            config.StickCalActiveRegionFraction = source.StickCalActiveRegionFraction;
            config.StickCalMaxBoost = source.StickCalMaxBoost;


            // Merge ButtonMappings
            if (source.ButtonMappings != null)
            {
                foreach (var kvp in source.ButtonMappings)
                {
                    config.ButtonMappings[kvp.Key] = kvp.Value;
                }
            }

            // Merge AppSpecificMappings
            if (source.AppSpecificMappings != null)
            {
                config.AppSpecificMappings.Clear();
                foreach (var kvp in source.AppSpecificMappings)
                {
                    var destAppMappings = new Dictionary<string, ButtonAction>();
                    config.AppSpecificMappings[kvp.Key] = destAppMappings;
                    foreach (var btnKvp in kvp.Value)
                    {
                        destAppMappings[btnKvp.Key] = btnKvp.Value;
                    }
                }
            }

            // Merge Layer2Mappings
            if (source.Layer2Mappings != null)
                foreach (var kvp in source.Layer2Mappings)
                    config.Layer2Mappings[kvp.Key] = kvp.Value;

            // Merge AppSpecificLayer2Mappings
            if (source.AppSpecificLayer2Mappings != null)
            {
                config.AppSpecificLayer2Mappings.Clear();
                foreach (var kvp in source.AppSpecificLayer2Mappings)
                {
                    var dest = new Dictionary<string, ButtonAction>();
                    config.AppSpecificLayer2Mappings[kvp.Key] = dest;
                    foreach (var btnKvp in kvp.Value)
                        dest[btnKvp.Key] = btnKvp.Value;
                }
            }

            // Merge process groups (group name → member process names).
            if (source.ProcessGroups != null)
            {
                config.ProcessGroups.Clear();
                foreach (var kvp in source.ProcessGroups)
                    config.ProcessGroups[kvp.Key] = new List<string>(kvp.Value ?? new List<string>());
            }

            // Merge Stick Gesture settings (these were previously NOT merged, so
            // gesture maps in config.json never reached _config and never fired).
            config.EnableStickGestures = source.EnableStickGestures;
            config.ShowStickGestureOverlay = source.ShowStickGestureOverlay;
            config.GestureStartThreshold = source.GestureStartThreshold;
            config.GestureReleaseThreshold = source.GestureReleaseThreshold;

            if (source.LeftStickGestures != null)
            {
                foreach (var kvp in source.LeftStickGestures)
                {
                    var a = kvp.Value;
                    bool hasKeys = (a.VirtualKeys != null && a.VirtualKeys.Count > 0)
                                || !string.IsNullOrEmpty(a.VirtualKey);
                    if (!hasKeys) continue; // skip broken entry, keep default
                    config.LeftStickGestures[kvp.Key] = a;
                }
            }
            if (source.RightStickGestures != null)
            {
                foreach (var kvp in source.RightStickGestures)
                {
                    var a = kvp.Value;
                    bool hasKeys = (a.VirtualKeys != null && a.VirtualKeys.Count > 0)
                                || !string.IsNullOrEmpty(a.VirtualKey);
                    if (!hasKeys) continue;
                    config.RightStickGestures[kvp.Key] = a;
                }
            }
            if (source.AppSpecificLeftStickGestures != null)
            {
                config.AppSpecificLeftStickGestures.Clear();
                foreach (var kvp in source.AppSpecificLeftStickGestures)
                {
                    var dest = new Dictionary<Direction, ButtonAction>();
                    config.AppSpecificLeftStickGestures[kvp.Key] = dest;
                    foreach (var d in kvp.Value) dest[d.Key] = d.Value;
                }
            }
            if (source.AppSpecificRightStickGestures != null)
            {
                config.AppSpecificRightStickGestures.Clear();
                foreach (var kvp in source.AppSpecificRightStickGestures)
                {
                    var dest = new Dictionary<Direction, ButtonAction>();
                    config.AppSpecificRightStickGestures[kvp.Key] = dest;
                    foreach (var d in kvp.Value) dest[d.Key] = d.Value;
                }
            }

            // Merge multi-segment gesture sequences
            if (source.LeftStickGestureSequences != null)
                config.LeftStickGestureSequences = new List<StickGestureSequence>(source.LeftStickGestureSequences);
            if (source.RightStickGestureSequences != null)
                config.RightStickGestureSequences = new List<StickGestureSequence>(source.RightStickGestureSequences);
            if (source.AppSpecificLeftStickGestureSequences != null)
            {
                config.AppSpecificLeftStickGestureSequences.Clear();
                foreach (var kvp in source.AppSpecificLeftStickGestureSequences)
                    config.AppSpecificLeftStickGestureSequences[kvp.Key] = new List<StickGestureSequence>(kvp.Value);
            }
            if (source.AppSpecificRightStickGestureSequences != null)
            {
                config.AppSpecificRightStickGestureSequences.Clear();
                foreach (var kvp in source.AppSpecificRightStickGestureSequences)
                    config.AppSpecificRightStickGestureSequences[kvp.Key] = new List<StickGestureSequence>(kvp.Value);
            }

            config.LibraryButtonVK = source.LibraryButtonVK;
            config.CommandCenterButtonVK = source.CommandCenterButtonVK;

            if (source.QuickActions != null && source.QuickActions.Count > 0)
                config.QuickActions = new List<ButtonAction>(source.QuickActions);
            if (source.AppSpecificQuickActions != null)
            {
                config.AppSpecificQuickActions.Clear();
                foreach (var kvp in source.AppSpecificQuickActions)
                    config.AppSpecificQuickActions[kvp.Key] = new List<ButtonAction>(kvp.Value);
            }

            if (source.LongPressLibraryAction != null)
                config.LongPressLibraryAction = source.LongPressLibraryAction;
            if (source.LongPressControlCenterAction != null)
                config.LongPressControlCenterAction = source.LongPressControlCenterAction;

            if (source.GameModeMappings != null && source.GameModeMappings.Count > 0)
            {
                config.GameModeMappings = new List<GameModeComboMapping>(source.GameModeMappings);
            }

            return MigrateAndEnforceMappingInvariants(source.ConfigurationVersion, config);
        }

        private static bool HasButtons(GameModeComboMapping mapping, params string[] buttons) =>
            mapping.TriggerButtons != null && mapping.TriggerButtons.Count == buttons.Length &&
            !mapping.TriggerButtons.Except(buttons, StringComparer.OrdinalIgnoreCase).Any();

        private static bool IsLegacyDefaultGameModeMapping(GameModeComboMapping mapping, string button, string actionKey) =>
            HasButtons(mapping, "Back", button) &&
            mapping.Action?.Action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase) == true &&
            mapping.Action.VirtualKeys.SequenceEqual(new[] { "Alt", actionKey }, StringComparer.OrdinalIgnoreCase);

        private static bool IsCrossApplicationAction(ButtonAction action)
        {
            if (!action.Action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase)) return false;
            var keys = action.VirtualKeys ?? new List<string>();
            return keys.SequenceEqual(new[] { "Alt", "Tab" }, StringComparer.OrdinalIgnoreCase) ||
                   keys.SequenceEqual(new[] { "Alt", "Shift", "Tab" }, StringComparer.OrdinalIgnoreCase) ||
                   keys.SequenceEqual(new[] { "Win", "Tab" }, StringComparer.OrdinalIgnoreCase) ||
                   keys.SequenceEqual(new[] { "Win", "Up" }, StringComparer.OrdinalIgnoreCase) ||
                   keys.SequenceEqual(new[] { "Win", "Down" }, StringComparer.OrdinalIgnoreCase) ||
                   keys.SequenceEqual(new[] { "Ctrl", "Win", "Left" }, StringComparer.OrdinalIgnoreCase) ||
                   keys.SequenceEqual(new[] { "Ctrl", "Win", "Right" }, StringComparer.OrdinalIgnoreCase);
        }

        private static bool SameAction(ButtonAction a, ButtonAction b) =>
            a.Action.Equals(b.Action, StringComparison.OrdinalIgnoreCase) &&
            a.VirtualKey.Equals(b.VirtualKey, StringComparison.OrdinalIgnoreCase) &&
            (a.VirtualKeys ?? new List<string>()).SequenceEqual(b.VirtualKeys ?? new List<string>(), StringComparer.OrdinalIgnoreCase);

        /// <summary>Applies the non-negotiable controller-mapping rules to loaded settings.</summary>
        internal static bool MigrateAndEnforceMappingInvariants(int sourceVersion, AppConfig? candidate = null)
        {
            var config = candidate ?? _config;
            // This runs only during configuration load; serialising is a concise way
            // to determine whether the canonicalised settings should be written back.
            string before = JsonSerializer.Serialize(config);
            config.EnableRightStickMouse = true;
            config.ButtonMappings["RB"] = new ButtonAction { Action = "MouseLeftClick", Label = "Mouse L-Click" };
            config.ButtonMappings["RT"] = new ButtonAction { Action = "MouseRightClick", Label = "Mouse R-Click" };

            // Layer 2 may customise RB but never RT; application profiles may not
            // override either first-layer mouse button.
            config.Layer2Mappings.Remove("RT");
            foreach (var app in config.AppSpecificMappings.Values)
            {
                app.Remove("RB");
                app.Remove("RT");
            }
            foreach (var app in config.AppSpecificLayer2Mappings.Values)
                app.Remove("RT");

            // Do not allow an application profile to replace a globally-defined
            // cross-application shortcut.  Equal copies are harmless but redundant.
            foreach (var app in config.AppSpecificLayer2Mappings.Values)
                foreach (var pair in config.Layer2Mappings.Where(p => IsCrossApplicationAction(p.Value)).ToList())
                    if (app.TryGetValue(pair.Key, out var local) && !SameAction(pair.Value, local))
                        app.Remove(pair.Key);

            // Version 0/1 shipped Back+LB / Back+RB as defaults.  Move exactly those
            // known defaults to face buttons; preserve unrelated user customisations.
            if (sourceVersion < 2 && config.GameModeMappings != null)
            {
                foreach (var mapping in config.GameModeMappings)
                {
                    if (IsLegacyDefaultGameModeMapping(mapping, "LB", "R"))
                        mapping.TriggerButtons = new List<string> { "Back", "X" };
                    else if (IsLegacyDefaultGameModeMapping(mapping, "RB", "Z"))
                        mapping.TriggerButtons = new List<string> { "Back", "B" };
                }
            }
            config.GameModeMappings?.RemoveAll(m => m.TriggerButtons?.Any(b =>
                string.Equals(b, "RB", StringComparison.OrdinalIgnoreCase) || string.Equals(b, "RT", StringComparison.OrdinalIgnoreCase)) == true);
            config.ConfigurationVersion = 2;
            return !string.Equals(before, JsonSerializer.Serialize(config), StringComparison.Ordinal);
        }

        private static string? _lastConfigErrorShown;

        internal static void LoadConfiguration()
        {
            EnsureConfigLocation();

            // Initialize default values first
            var candidate = CreateDefaultConfiguration();

            try
            {
                if (File.Exists(ConfigFilePath))
                {
                    string json = File.ReadAllText(ConfigFilePath);
                    var options = new JsonSerializerOptions
                    {
                        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(allowIntegerValues: true) }
                    };
                    var config = JsonSerializer.Deserialize<AppConfig>(json, options);
                    if (config != null)
                    {
                        bool configWasNormalized = MergeConfiguration(config, candidate);
                        ParseConfigurationKeys(candidate);
                        ApplyConfiguration(candidate, save: false);
                        _lastConfigErrorShown = null;

                        // Persist migrations and safety-rule corrections so an existing
                        // installation receives the new defaults exactly once.
                        if (configWasNormalized)
                            SaveConfiguration();

                        Log($"[Config] Loaded from \"{ConfigFilePath}\". Stick gestures: enabled={_config.EnableStickGestures}, " +
                            $"L={_config.LeftStickGestures.Count} R={_config.RightStickGestures.Count} " +
                            $"Lseq={_config.LeftStickGestureSequences.Count} Rseq={_config.RightStickGestureSequences.Count}");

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
                        _ccVK = _config.CommandCenterButtonVK;

                        // Parse DInput axis mapping
                        ParseDInputConfig(_config.DInput);

                        // Load the separately-persisted learned values BEFORE seeding the
                        // calibrators, so ConfigureCalibrators sees the correct reach +
                        // drift values rather than zeros.
                        LoadLearnedConfiguration();

                        // Configure and seed calibrators after config is successfully merged/parsed
                        ConfigureCalibrators();

                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                // The file exists but could not be read or parsed.  Previously this path
                // fell through to the "save defaults" branch and silently overwrote the
                // user's config on the next poll tick — which, combined with the new
                // coalesced writer flushing in the background, could manifest as "the
                // program is repeatedly overwriting my config.json".  Preserve whatever
                // in-memory state we already have and surface the error instead.
                Log($"[Config] Failed to load \"{ConfigFilePath}\": {ex.GetType().Name}: {ex.Message}. Keeping previous in-memory config.");
                // A hand-edit with a typo used to fail silently ("my change does
                // nothing"). Tell the user, once per distinct error.
                string detail = ex.Message;
                if (detail != _lastConfigErrorShown)
                {
                    _lastConfigErrorShown = detail;
                    _uiSyncContext?.Post(_ => _trayContext?.ShowConfigErrorNotification(detail), null);
                }
                // Still try to load the learned file so calibrators get their saved values.
                LoadLearnedConfiguration();
                ConfigureCalibrators();
                return;
            }

            // File does not exist (first run, or just migrated).  Build the in-memory
            // defaults and seed the on-disk file so subsequent runs have something to
            // read.  This is the ONLY legitimate place a "save defaults" write is made
            // by LoadConfiguration — never reached when the file exists but fails to parse.
            ApplyConfiguration(candidate, save: false);
            ParseDInputConfig(_config.DInput);
            // No learned file on first run, but call anyway for symmetry.
            LoadLearnedConfiguration();
            ConfigureCalibrators();
            // Synchronously flush so the freshly-migrated file is on disk before we
            // return; otherwise the first SaveConfiguration() from a calibrator event
            // could race with the file-doesn't-exist path.
            SaveConfiguration();
            FlushPendingConfigSave();
        }

        internal static void ParseDInputConfig(DInputConfig cfg)
        {
            static DInputDevice.AxisSource Parse(string s) => s?.ToLowerInvariant() switch
            {
                "x" => DInputDevice.AxisSource.X,
                "y" => DInputDevice.AxisSource.Y,
                "z" => DInputDevice.AxisSource.Z,
                "rx" => DInputDevice.AxisSource.Rx,
                "ry" => DInputDevice.AxisSource.Ry,
                "rz" => DInputDevice.AxisSource.Rz,
                "slider0" => DInputDevice.AxisSource.Slider0,
                "slider1" => DInputDevice.AxisSource.Slider1,
                _ => DInputDevice.AxisSource.None,
            };

            _dinputDeadzone = cfg.Deadzone;
            _diMapLX = Parse(cfg.AxisLX);
            _diMapLY = Parse(cfg.AxisLY);
            _diMapRX = Parse(cfg.AxisRX);
            _diMapRY = Parse(cfg.AxisRY);
            _diMapLT = Parse(cfg.AxisLT);
            _diMapRT = Parse(cfg.AxisRT);
            _diTrigCombined = cfg.TrigCombined;

            Log($"[DInput] Config loaded: deadzone={_dinputDeadzone}, LX={cfg.AxisLX}, LY={cfg.AxisLY}, RX={cfg.AxisRX}, RY={cfg.AxisRY}, LT={cfg.AxisLT}, RT={cfg.AxisRT}, TrigCombined={_diTrigCombined}");
        }

        private static void ConfigureCalibrator(StickRangeCalibrator cal)
        {
            if (_config == null) return;
            cal.PlateauWindow = _config.StickCalPlateauWindow;
            cal.PlateauTightness = _config.StickCalPlateauTightness;
            cal.ActiveRegionFraction = _config.StickCalActiveRegionFraction;
            cal.MaxBoost = _config.StickCalMaxBoost;
        }

        internal static void ConfigureCalibrators()
        {
            if (_config == null) return;

            // Configure and seed static calibrators.  Reach values come from the learned
            // file (config.learned.json), not the user-edited config.json — they are
            // machine-written and would otherwise pollute the user config.
            ConfigureCalibrator(_xinputRStickCal);
            _xinputRStickCal.Seed(_learned.RStickRangeXInput);

            ConfigureCalibrator(_xinputLStickCal);
            _xinputLStickCal.Seed(_learned.LStickRangeXInput);

            ConfigureCalibrator(_switchRStickCal);
            _switchRStickCal.Seed(_learned.RStickRangeSwitch);

            ConfigureCalibrator(_switchLStickCal);
            _switchLStickCal.Seed(_learned.LStickRangeSwitch);

            // Re-configure any existing active DInput calibrators
            lock (_diDevices)
            {
                foreach (var kvp in _dinputRStickCals)
                {
                    ConfigureCalibrator(kvp.Value);
                    if (_learned.RStickRangeDInput.TryGetValue(kvp.Key.ToString(), out double rSaved))
                        kvp.Value.Seed(rSaved);
                }
                foreach (var kvp in _dinputLStickCals)
                {
                    ConfigureCalibrator(kvp.Value);
                    if (_learned.LStickRangeDInput.TryGetValue(kvp.Key.ToString(), out double lSaved))
                        kvp.Value.Seed(lSaved);
                }
            }
        }

        internal static (string controllerName, string lMax, string rMax) GetActiveCalibrationStatus()
        {
            if (_config == null) return ("無作用中手把", "未偵測到", "未偵測到");

            // Determine active controller and show its calibrator ranges
            if (_switchStateConnected)
            {
                double lMaxVal = _switchLStickCal.LearnedMax;
                double rMaxVal = _switchRStickCal.LearnedMax;
                string lStr = lMaxVal > 0 ? $"{lMaxVal:F0} (已校正，放大 {32767.0 / Math.Clamp(lMaxVal, 32767.0 / _config.StickCalMaxBoost, 32767.0):F2}x)" : "未校正 (使用預設)";
                string rStr = rMaxVal > 0 ? $"{rMaxVal:F0} (已校正，放大 {32767.0 / Math.Clamp(rMaxVal, 32767.0 / _config.StickCalMaxBoost, 32767.0):F2}x)" : "未校正 (使用預設)";
                return ("Switch Pro Controller (原生 HID)", lStr, rStr);
            }

            for (uint i = 0; i < 4; i++)
            {
                if (XInputNative.XInputGetState(i, out _) == 0)
                {
                    double lMaxVal = _xinputLStickCal.LearnedMax;
                    double rMaxVal = _xinputRStickCal.LearnedMax;
                    string lStr = lMaxVal > 0 ? $"{lMaxVal:F0} (已校正，放大 {32767.0 / Math.Clamp(lMaxVal, 32767.0 / _config.StickCalMaxBoost, 32767.0):F2}x)" : "未校正 (使用預設)";
                    string rStr = rMaxVal > 0 ? $"{rMaxVal:F0} (已校正，放大 {32767.0 / Math.Clamp(rMaxVal, 32767.0 / _config.StickCalMaxBoost, 32767.0):F2}x)" : "未校正 (使用預設)";
                    return ($"XInput 控制器 #{i + 1}", lStr, rStr);
                }
            }

            lock (_diDevices)
            {
                if (_diDevices.Count > 0)
                {
                    var dev = _diDevices[0]; // show the first one
                    _dinputLStickCals.TryGetValue(dev.Guid, out var lCal);
                    _dinputRStickCals.TryGetValue(dev.Guid, out var rCal);
                    double lMaxVal = lCal?.LearnedMax ?? 0.0;
                    double rMaxVal = rCal?.LearnedMax ?? 0.0;
                    string lStr = lMaxVal > 0 ? $"{lMaxVal:F0} (已校正，放大 {32767.0 / Math.Clamp(lMaxVal, 32767.0 / _config.StickCalMaxBoost, 32767.0):F2}x)" : "未校正 (使用預設)";
                    string rStr = rMaxVal > 0 ? $"{rMaxVal:F0} (已校正，放大 {32767.0 / Math.Clamp(rMaxVal, 32767.0 / _config.StickCalMaxBoost, 32767.0):F2}x)" : "未校正 (使用預設)";
                    return ($"DirectInput: {dev.ProductName}", lStr, rStr);
                }
            }

            return ("無作用中手把", "未偵測到", "未偵測到");
        }

        internal static void ResetStickRangeCalibration()
        {
            _xinputRStickCal.Reset();
            _switchRStickCal.Reset();
            _xinputLStickCal.Reset();
            _switchLStickCal.Reset();
            lock (_diDevices)
            {
                foreach (var c in _dinputRStickCals.Values) c.Reset();
                foreach (var c in _dinputLStickCals.Values) c.Reset();
            }

            if (_config != null)
            {
                _learned.RStickRangeXInput = 0.0;
                _learned.RStickRangeSwitch = 0.0;
                _learned.RStickRangeDInput.Clear();
                _learned.LStickRangeXInput = 0.0;
                _learned.LStickRangeSwitch = 0.0;
                _learned.LStickRangeDInput.Clear();
                SaveLearnedConfiguration();
            }
            Log("[Calibration] Stick range calibration reset.");
        }

        internal static void StartStickDriftCalibrationExternally()
        {
            // Visual prompt from UI thread handled in SettingsForm, here we just start drift cal.
            StartStickCalibration();
        }


        /// <summary>
        /// Ensure the unified config directory exists, performing a one-time
        /// migration from a legacy exe-local (or working-directory) config.json
        /// so existing settings are preserved on first run after the move.
        /// </summary>
        private static void EnsureConfigLocation()
        {
            if (_configLocationReady) return;
            try
            {
                Directory.CreateDirectory(ConfigDir);

                if (!File.Exists(ConfigFilePath))
                {
                    // Seed from the NEWEST legacy config found beside the exe or in
                    // the current working directory (covers both run-from-bin and
                    // run-from-project-root cases).
                    string? best = null;
                    DateTime bestTime = DateTime.MinValue;
                    foreach (var dir in new[] { AppContext.BaseDirectory, Environment.CurrentDirectory })
                    {
                        try
                        {
                            string candidate = Path.Combine(dir, ConfigFileName);
                            if (File.Exists(candidate) &&
                                !string.Equals(candidate, ConfigFilePath, StringComparison.OrdinalIgnoreCase))
                            {
                                DateTime t = File.GetLastWriteTimeUtc(candidate);
                                if (t > bestTime) { bestTime = t; best = candidate; }
                            }
                        }
                        catch { }
                    }

                    if (best != null)
                    {
                        File.Copy(best, ConfigFilePath, overwrite: false);
                        Log($"[Config] Migrated config from \"{best}\" to \"{ConfigFilePath}\"");
                    }
                }
            }
            catch (Exception ex)
            {
                Log($"[Config] EnsureConfigLocation failed: {ex.Message}");
            }
            finally
            {
                _configLocationReady = true;
            }
        }

        internal static void SaveConfiguration()
        {
            // Mark the in-memory config as dirty; the actual disk write is coalesced
            // and performed by FlushPendingConfigSave() on the polling thread.  This
            // prevents the high-frequency callers (e.g. StickRangeCalibrator event
            // handlers firing per learned plateau) from rewriting config.json on every
            // frame.  If a caller truly needs the change on disk right now (shutdown,
            // migration, etc.) it can call FlushPendingConfigSave() directly.
            lock (_configSaveLock)
            {
                _configDirty = true;
                if (_configDirtySinceTickMs == 0)
                    _configDirtySinceTickMs = Environment.TickCount64;
            }
        }

        /// <summary>
        /// Write the current in-memory config to disk if anything has been marked dirty
        /// since the last flush.  Performs the write atomically (write to .tmp, then
        /// File.Replace) so a crash mid-write can never leave a half-written config.json
        /// on disk.  On success, updates <see cref="_lastConfigWriteTime"/> so the
        /// external-modification watcher in PollControllerLoop does not treat our own
        /// write as an outside edit.  Safe to call from any thread.
        /// </summary>
        internal static void FlushPendingConfigSave()
        {
            if (!_configDirty) return;

            // Snapshot + clear the dirty flag under the lock so concurrent SaveConfiguration
            // calls during the disk write are not lost — they will simply re-mark it dirty
            // and be picked up by the next flush.
            lock (_configSaveLock)
            {
                if (!_configDirty) return;
                _configDirty = false;
                _configDirtySinceTickMs = 0;
            }

            try
            {
                EnsureConfigLocation();
                if (_config == null) return;
                var persistedConfig = new ConfigurationSnapshot(_config).Restore();
                persistedConfig.BaseMode = _baseMode.ToString();
                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
                };
                string json = JsonSerializer.Serialize(persistedConfig, options);

                // Atomic write: stage to a sibling .tmp file then File.Replace it onto
                // the real path.  This avoids leaving a half-written config.json if the
                // process is killed or the disk fills up mid-write.
                string tmpPath = ConfigFilePath + ".tmp";
                File.WriteAllText(tmpPath, json);

                if (File.Exists(ConfigFilePath))
                {
                    // File.Replace is atomic on NTFS and preserves ACLs when possible.
                    File.Replace(tmpPath, ConfigFilePath, destinationBackupFileName: null);
                }
                else
                {
                    // No existing file to replace — move the staged file into place.
                    File.Move(tmpPath, ConfigFilePath);
                }

                // Refresh the mtime watermark so the external-edit watcher does not
                // treat our own flush as an outside modification.  Set this BEFORE we
                // re-check the dirty flag so any in-flight SaveConfiguration() calls
                // that landed after our snapshot are simply re-flushed on the next tick.
                try { _lastConfigWriteTime = File.GetLastWriteTime(ConfigFilePath); }
                catch { /* best-effort */ }
            }
            catch (Exception ex)
            {
                // Surface the failure: previously the catch block swallowed everything
                // silently, which made "why isn't my config persisting?" impossible to
                // diagnose.  Also re-mark dirty so we retry on the next flush.
                Log($"[SaveConfig] {ex.GetType().Name}: {ex.Message}");
                lock (_configSaveLock)
                {
                    _configDirty = true;
                    if (_configDirtySinceTickMs == 0)
                        _configDirtySinceTickMs = Environment.TickCount64;
                }
            }
        }

        // ---- Learned config (config.learned.json) ---------------------------------
        // Parallel to SaveConfiguration / FlushPendingConfigSave above.  Same coalescing
        // + atomic-write discipline, but operates on a separate file that is NEVER
        // touched by user-initiated edits.  This means the user's hand-written
        // config.json stays clean of machine-written values (stick drift offsets,
        // per-source reach plateaus) — those live entirely in config.learned.json.

        internal static void SaveLearnedConfiguration()
        {
            // Mark the in-memory learned config as dirty; the actual disk write is
            // coalesced and performed by FlushPendingLearnedSave() on the polling
            // thread, on the same cadence as the user-config flush.
            lock (_learnedSaveLock)
            {
                _learnedDirty = true;
            }
        }

        /// <summary>
        /// Write the current in-memory learned config to disk if anything has been
        /// marked dirty since the last flush.  Atomic write (tmp + File.Replace).  On
        /// success, updates <see cref="_lastLearnedConfigWriteTime"/>.  Safe to call
        /// from any thread.
        /// </summary>
        internal static void FlushPendingLearnedSave()
        {
            if (!_learnedDirty) return;

            lock (_learnedSaveLock)
            {
                if (!_learnedDirty) return;
                _learnedDirty = false;
            }

            try
            {
                EnsureConfigLocation();
                var options = new JsonSerializerOptions
                {
                    WriteIndented = true,
                };
                string json = JsonSerializer.Serialize(_learned, options);

                string tmpPath = LearnedConfigFilePath + ".tmp";
                File.WriteAllText(tmpPath, json);

                if (File.Exists(LearnedConfigFilePath))
                {
                    File.Replace(tmpPath, LearnedConfigFilePath, destinationBackupFileName: null);
                }
                else
                {
                    File.Move(tmpPath, LearnedConfigFilePath);
                }

                try { _lastLearnedConfigWriteTime = File.GetLastWriteTime(LearnedConfigFilePath); }
                catch { /* best-effort */ }
            }
            catch (Exception ex)
            {
                Log($"[SaveLearnedConfig] {ex.GetType().Name}: {ex.Message}");
                lock (_learnedSaveLock)
                {
                    _learnedDirty = true;
                }
            }
        }

        /// <summary>
        /// Read the learned config from disk into <see cref="_learned"/>.  Missing
        /// file is fine — every field defaults to zero / empty and the calibrators
        /// will re-learn from real usage.  This call does NOT write back to disk.
        /// </summary>
        internal static void LoadLearnedConfiguration()
        {
            try
            {
                if (!File.Exists(LearnedConfigFilePath)) return;
                string json = File.ReadAllText(LearnedConfigFilePath);
                if (string.IsNullOrWhiteSpace(json)) return;
                var loaded = JsonSerializer.Deserialize<LearnedConfig>(json);
                if (loaded == null) return;

                // Copy fields rather than overwriting _learned, so that any field the
                // older file format lacked stays at its current default.
                _learned.RStickDriftOffsetX = loaded.RStickDriftOffsetX;
                _learned.RStickDriftOffsetY = loaded.RStickDriftOffsetY;
                _learned.LStickDriftOffsetX = loaded.LStickDriftOffsetX;
                _learned.LStickDriftOffsetY = loaded.LStickDriftOffsetY;
                _learned.RStickRangeXInput = loaded.RStickRangeXInput;
                _learned.RStickRangeSwitch = loaded.RStickRangeSwitch;
                _learned.LStickRangeXInput = loaded.LStickRangeXInput;
                _learned.LStickRangeSwitch = loaded.LStickRangeSwitch;
                if (loaded.RStickRangeDInput != null)
                    foreach (var kvp in loaded.RStickRangeDInput) _learned.RStickRangeDInput[kvp.Key] = kvp.Value;
                if (loaded.LStickRangeDInput != null)
                    foreach (var kvp in loaded.LStickRangeDInput) _learned.LStickRangeDInput[kvp.Key] = kvp.Value;

                Log($"[LearnedConfig] Loaded from \"{LearnedConfigFilePath}\".");
            }
            catch (Exception ex)
            {
                // A corrupt learned file should not crash the app — calibrators will
                // re-learn from scratch.
                Log($"[LearnedConfig] Failed to load \"{LearnedConfigFilePath}\": {ex.GetType().Name}: {ex.Message}. Re-learning from scratch.");
            }
        }

        internal static void RestartAsAdmin()
        {
            try
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exePath)) return;

                var startInfo = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = true,
                    Verb = "runas" // triggers UAC elevation
                };
                startInfo.ArgumentList.Add("--wait-for-exit");
                startInfo.ArgumentList.Add(Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                FlushPendingConfigSave();
                FlushPendingLearnedSave();
                System.Diagnostics.Process.Start(startInfo);

                // Shutdown this instance so the admin one takes over
                Shutdown();
                Application.Exit();
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // User declined the UAC prompt — do nothing
            }
            catch (Exception ex)
            {
                Log($"[RestartAsAdmin] Error: {ex.Message}");
            }
        }

        internal static bool IsRunningAsAdmin()
        {
            try
            {
                using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();
                var principal = new System.Security.Principal.WindowsPrincipal(identity);
                return principal.IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        internal static bool IsControllerEnabled(string identifier)
        {
            if (_config.ActiveControllers == null || _config.ActiveControllers.Count == 0 || _config.ActiveControllers.Contains("All"))
            {
                return true;
            }
            if (identifier.StartsWith("DInput: "))
            {
                string guid = identifier.Substring(8);
                return _config.ActiveControllers.Any(x => x.StartsWith("DInput: " + guid, StringComparison.OrdinalIgnoreCase));
            }
            return _config.ActiveControllers.Contains(identifier);
        }

        internal static void ApplyModeMappings(AppConfig config)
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
                config.ActiveKeys[Direction.Up] = new KeyMapping { VirtualKey = (ushort)Keys.Up, IsExtended = true, Label = "UP (↑)" };
                config.ActiveKeys[Direction.Down] = new KeyMapping { VirtualKey = (ushort)Keys.Down, IsExtended = true, Label = "DOWN (↓)" };
                config.ActiveKeys[Direction.Left] = new KeyMapping { VirtualKey = (ushort)Keys.Left, IsExtended = true, Label = "LEFT (←)" };
                config.ActiveKeys[Direction.Right] = new KeyMapping { VirtualKey = (ushort)Keys.Right, IsExtended = true, Label = "RIGHT (→)" };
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
            // The loop retries every 2 s for as long as no ASUS device is present, so
            // only log the enumeration result when it differs from the previous pass.
            int lastLoggedDeviceCount = -1;
            bool notFoundLogged = false;
            while (_running)
            {
                HidDevice? targetDevice = null;
                try
                {
                    var devices = DeviceList.Local.GetHidDevices(0x0B05);
                    int deviceCount = 0;
                    foreach (var d in devices) deviceCount++;
                    if (deviceCount != lastLoggedDeviceCount)
                    {
                        lastLoggedDeviceCount = deviceCount;
                        notFoundLogged = false;
                        Log($"[HID Listener] Enumerating {deviceCount} ASUS HID devices...");
                    }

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
                    if (!notFoundLogged)
                    {
                        notFoundLogged = true;
                        Log("[HID Listener] Target device not found. Retrying every 2s...");
                    }
                    Thread.Sleep(2000);
                    continue;
                }

                Log($"[HID Listener] Found target device PID: 0x{targetDevice.ProductID:X4}. Attempting to open read stream...");
                // Log the next enumeration again once this connection ends.
                lastLoggedDeviceCount = -1;
                notFoundLogged = false;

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

                    // Command Center button (166) mapping removed ??pass through to ASUS system.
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

        private static void SendSwitchProSubcommand(HidStream stream, byte subcommand, byte[] arguments)
        {
            int outputLen = 64;
            try
            {
                outputLen = stream.Device.GetMaxOutputReportLength();
                if (outputLen <= 0) outputLen = 64;
            }
            catch { }

            byte[] packet = new byte[outputLen];
            packet[0] = 0x01; // Output report ID
            packet[1] = _switchPacketNumber++; // Packet number (0-15)
            _switchPacketNumber &= 0x0F;

            // Rumble data (neutral rumble)
            if (packet.Length > 9)
            {
                packet[2] = 0x00; packet[3] = 0x01; packet[4] = 0x40; packet[5] = 0x40;
                packet[6] = 0x00; packet[7] = 0x01; packet[8] = 0x40; packet[9] = 0x40;
            }

            if (packet.Length > 10)
            {
                packet[10] = subcommand;
            }
            if (arguments != null && arguments.Length > 0 && packet.Length > 11)
            {
                Array.Copy(arguments, 0, packet, 11, Math.Min(arguments.Length, packet.Length - 11));
            }

            stream.Write(packet, 0, packet.Length);
        }

        private static short ScaleSwitchAxis(int raw, int center)
        {
            int centered = raw - center;
            int halfRange = centered >= 0 ? (4095 - center) : center;
            if (halfRange <= 0) return 0;
            int scaled = centered * 32767 / halfRange;
            return (short)Math.Clamp(scaled, -32768, 32767);
        }

        private static void ListenSwitchProHidLoop()
        {
            Log("[SwitchPro HID] Thread started.");
            while (_running)
            {
                HidDevice? targetDevice = null;
                try
                {
                    var devices = DeviceList.Local.GetHidDevices(0x057E);
                    foreach (var device in devices)
                    {
                        if (device.ProductID == 0x2009) // Switch Pro Controller
                        {
                            targetDevice = device;
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log($"[SwitchPro HID] Error enumerating devices: {ex.Message}");
                }

                if (targetDevice == null)
                {
                    Thread.Sleep(3000);
                    continue;
                }

                Log($"[SwitchPro HID] Found Nintendo Switch Pro Controller (0x2009). Attempting to open...");

                HidStream? readStream = null;
                try
                {
                    readStream = targetDevice.Open();
                    // Bound writes too. Without a WriteTimeout, the heartbeat/subcommand
                    // Write() below can block indefinitely on a dead Bluetooth handle
                    // (controller asleep/out of range), so consecutiveTimeouts would
                    // never reach the reconnect threshold — the read-side reconnect fix
                    // would be defeated by a stuck write.
                    readStream.WriteTimeout = 1000;
                    Log("[SwitchPro HID] Read stream opened successfully.");

                    // Initialize the controller
                    // 1. Enable IMU (Optional, but helps wake up the sensors)
                    SendSwitchProSubcommand(readStream, 0x40, new byte[] { 0x01 });
                    Thread.Sleep(20);

                    // 2. Set input report mode to 0x30 (Full mode)
                    SendSwitchProSubcommand(readStream, 0x03, new byte[] { 0x30 });
                    Thread.Sleep(20);

                    bool calibrated = false;
                    int centerLX = 2048, centerLY = 2048;
                    int centerRX = 2048, centerRY = 2048;
                    double gyroBiasX = 0, gyroBiasY = 0, gyroBiasZ = 0;
                    int calSamples = 0;
                    long sumLX = 0, sumLY = 0, sumRX = 0, sumRY = 0;
                    double sumGyroX = 0, sumGyroY = 0, sumGyroZ = 0;
                    double minGyroX = double.MaxValue, maxGyroX = double.MinValue;
                    double minGyroY = double.MaxValue, maxGyroY = double.MinValue;
                    double minGyroZ = double.MaxValue, maxGyroZ = double.MinValue;
                    DateTime lastCalRetryLogTime = DateTime.MinValue;

                    // Consecutive 1 s read timeouts before we give up on this stream and
                    // re-enumerate. A live Pro Controller streams continuously, so several
                    // seconds of silence means the handle has gone stale (BT hiccup, another
                    // app grabbed it, controller slept). Without this the loop would spin on a
                    // zombie stream forever — appearing as "controller not detected" until a
                    // manual restart.
                    int consecutiveTimeouts = 0;
                    const int MaxConsecutiveTimeouts = 5;
                    int consecutiveNon30Reports = 0;
                    DateTime lastSubcommandRetryTime = DateTime.UtcNow;
                    // Real elapsed time between gyro frames, so the Switch cursor
                    // displacement integrates angle (deg/s × dt) exactly like the Ally
                    // path — report-rate independent. 0 = no previous frame yet.
                    long lastGyroTickMs = 0;

                    while (_running)
                    {
                        readStream.ReadTimeout = 1000;
                        byte[] data;
                        try
                        {
                            data = readStream.Read();
                        }
                        catch (Exception ex)
                        {
                            bool isTimeout = ex is TimeoutException || ex.Message.Contains("after some time");
                            if (isTimeout)
                            {
                                consecutiveTimeouts++;
                                if (consecutiveTimeouts >= MaxConsecutiveTimeouts)
                                {
                                    Log($"[SwitchPro HID] No data for {consecutiveTimeouts}s — stream stale, reconnecting...");
                                    break; // fall through to dispose + re-enumerate
                                }
                                // Send heartbeat to keep the controller in reporting mode
                                try
                                {
                                    SendSwitchProSubcommand(readStream, 0x03, new byte[] { 0x30 });
                                }
                                catch
                                {
                                    Log("[SwitchPro HID] Heartbeat write failed — stream dead, reconnecting...");
                                    break;
                                }
                                continue;
                            }
                            else
                            {
                                Log($"[SwitchPro HID] Read error: {ex.Message}");
                                break; // exit loop to dispose and re-enumerate
                            }
                        }

                        consecutiveTimeouts = 0;

                        if (data.Length >= 49 && data[0] == 0x30)
                        {
                            consecutiveNon30Reports = 0;
                            // Decode battery info from data[2]
                            byte batByte = data[2];
                            int batLevel = (batByte >> 4) & 0x0F;
                            _switchBatteryCharging = (batByte & 0x10) != 0 || (batByte & 0x01) != 0;
                            _switchBatteryPercentage = batLevel switch
                            {
                                >= 8 => 100,
                                >= 6 => 70,
                                >= 4 => 30,
                                >= 2 => 10,
                                _ => 2
                            };
                            _switchBatteryLevelText = batLevel switch
                            {
                                >= 8 => "滿電量 (Full)",
                                >= 6 => "中等 (Medium)",
                                >= 4 => "電量低 (Low)",
                                >= 2 => "電量極低 (Critical)",
                                _ => "電量空 (Empty)"
                            };

                            // Decode buttons
                            byte b3 = data[3];
                            byte b4 = data[4];
                            byte b5 = data[5];

                            ushort wButtons = 0;
                            if ((b3 & 0x08) != 0) wButtons |= 0x1000; // A
                            if ((b3 & 0x04) != 0) wButtons |= 0x2000; // B
                            if ((b3 & 0x02) != 0) wButtons |= 0x4000; // X
                            if ((b3 & 0x01) != 0) wButtons |= 0x8000; // Y
                            if ((b3 & 0x40) != 0) wButtons |= 0x0200; // RB
                            byte rtVal = (byte)((b3 & 0x80) != 0 ? 255 : 0); // ZR

                            if ((b4 & 0x01) != 0) wButtons |= 0x0020; // Back (Minus)
                            if ((b4 & 0x02) != 0) wButtons |= 0x0010; // Start (Plus)
                            if ((b4 & 0x08) != 0) wButtons |= 0x0040; // LStickClick
                            if ((b4 & 0x04) != 0) wButtons |= 0x0080; // RStickClick

                            if ((b5 & 0x02) != 0) wButtons |= 0x0001; // DPad Up
                            if ((b5 & 0x01) != 0) wButtons |= 0x0002; // DPad Down
                            if ((b5 & 0x08) != 0) wButtons |= 0x0004; // DPad Left
                            if ((b5 & 0x04) != 0) wButtons |= 0x0008; // DPad Right
                            if ((b5 & 0x40) != 0) wButtons |= 0x0100; // LB
                            byte ltVal = (byte)((b5 & 0x80) != 0 ? 255 : 0); // ZL

                            // Decode sticks (12-bit)
                            int rawLX = data[6] | ((data[7] & 0x0F) << 8);
                            int rawLY = (data[7] >> 4) | (data[8] << 4);
                            int rawRX = data[9] | ((data[10] & 0x0F) << 8);
                            int rawRY = (data[10] >> 4) | (data[11] << 4);

                            // Decode raw gyroscope samples
                            double avgGyroX = 0, avgGyroY = 0, avgGyroZ = 0;
                            double rGyroX = 0, rGyroY = 0, rGyroZ = 0;
                            for (int f = 0; f < 3; f++)
                            {
                                // IMU data starts at byte 13 of a 0x30 report (3 frames × 12
                                // bytes: accel 0-5, gyro 6-11). The base used to be 12, which
                                // shifted every gyro read by one byte and produced garbage /
                                // huge calibration bias. Sticks (bytes 6-11) were unaffected.
                                int offset = 13 + f * 12;
                                rGyroX += (short)(data[offset + 6] | (data[offset + 7] << 8));
                                rGyroY += (short)(data[offset + 8] | (data[offset + 9] << 8));
                                rGyroZ += (short)(data[offset + 10] | (data[offset + 11] << 8));
                            }
                            avgGyroX = rGyroX / 3.0;
                            avgGyroY = rGyroY / 3.0;
                            avgGyroZ = rGyroZ / 3.0;

                            // On-demand recalibration (tray menu): restart bias capture.
                            if (_switchGyroRecalibrate)
                            {
                                _switchGyroRecalibrate = false;
                                calibrated = false;
                                calSamples = 0;
                                sumLX = sumLY = sumRX = sumRY = 0;
                                sumGyroX = sumGyroY = sumGyroZ = 0;
                                minGyroX = double.MaxValue; maxGyroX = double.MinValue;
                                minGyroY = double.MaxValue; maxGyroY = double.MinValue;
                                minGyroZ = double.MaxValue; maxGyroZ = double.MinValue;
                                Log("[SwitchPro HID] Recalibrating gyro/stick bias...");
                            }

                            // Simple auto-calibration with stillness verification
                            if (!calibrated)
                            {
                                sumLX += rawLX;
                                sumLY += rawLY;
                                sumRX += rawRX;
                                sumRY += rawRY;
                                sumGyroX += avgGyroX;
                                sumGyroY += avgGyroY;
                                sumGyroZ += avgGyroZ;

                                if (avgGyroX < minGyroX) minGyroX = avgGyroX;
                                if (avgGyroX > maxGyroX) maxGyroX = avgGyroX;
                                if (avgGyroY < minGyroY) minGyroY = avgGyroY;
                                if (avgGyroY > maxGyroY) maxGyroY = avgGyroY;
                                if (avgGyroZ < minGyroZ) minGyroZ = avgGyroZ;
                                if (avgGyroZ > maxGyroZ) maxGyroZ = avgGyroZ;

                                calSamples++;
                                if (calSamples >= 100)
                                {
                                    double diffX = maxGyroX - minGyroX;
                                    double diffY = maxGyroY - minGyroY;
                                    double diffZ = maxGyroZ - minGyroZ;
                                    const double calStillnessThreshold = 30.0; // ~2 deg/s stillness window

                                    if (diffX < calStillnessThreshold && diffY < calStillnessThreshold && diffZ < calStillnessThreshold)
                                    {
                                        centerLX = (int)(sumLX / 100);
                                        centerLY = (int)(sumLY / 100);
                                        centerRX = (int)(sumRX / 100);
                                        centerRY = (int)(sumRY / 100);
                                        gyroBiasX = sumGyroX / 100.0;
                                        gyroBiasY = sumGyroY / 100.0;
                                        gyroBiasZ = sumGyroZ / 100.0;
                                        calibrated = true;
                                        Log($"[SwitchPro HID] Calibration complete (controller still): CenterLX={centerLX}, CenterLY={centerLY}, CenterRX={centerRX}, CenterRY={centerRY}, GyroBiasX={gyroBiasX:F2}, GyroBiasY={gyroBiasY:F2}, GyroBiasZ={gyroBiasZ:F2}");
                                    }
                                    else
                                    {
                                        // Discard and retry if moving
                                        calSamples = 0;
                                        sumLX = sumLY = sumRX = sumRY = 0;
                                        sumGyroX = sumGyroY = sumGyroZ = 0;
                                        minGyroX = double.MaxValue; maxGyroX = double.MinValue;
                                        minGyroY = double.MaxValue; maxGyroY = double.MinValue;
                                        minGyroZ = double.MaxValue; maxGyroZ = double.MinValue;

                                        if ((DateTime.UtcNow - lastCalRetryLogTime).TotalSeconds >= 3)
                                        {
                                            Log($"[SwitchPro HID] Controller moving during calibration (diffX={diffX:F1}, diffY={diffY:F1}, diffZ={diffZ:F1}). Retrying calibration...");
                                            lastCalRetryLogTime = DateTime.UtcNow;
                                        }
                                    }
                                }
                            }
                            else if (_config.GyroAutoCalibrate)
                            {
                                // Continuous drift correction: while the controller is held
                                // still (gyro near the current bias), slowly track the bias
                                // toward the live reading. Motion exceeds the window and
                                // freezes adaptation, so it never eats real input.
                                double dX = avgGyroX - gyroBiasX;
                                double dY = avgGyroY - gyroBiasY;
                                double dZ = avgGyroZ - gyroBiasZ;
                                if (Math.Abs(dX) < SwitchStillRaw && Math.Abs(dY) < SwitchStillRaw && Math.Abs(dZ) < SwitchStillRaw)
                                {
                                    const double a = 0.02;
                                    gyroBiasX += dX * a;
                                    gyroBiasY += dY * a;
                                    gyroBiasZ += dZ * a;
                                }
                            }

                            // Scale and normalize sticks (Switch native Y axis is bottom-low, top-high, matching standard XInput Y polarity)
                            short sThumbLX = ScaleSwitchAxis(rawLX, centerLX);
                            short sThumbLY = ScaleSwitchAxis(rawLY, centerLY);
                            short sThumbRX = ScaleSwitchAxis(rawRX, centerRX);
                            short sThumbRY = ScaleSwitchAxis(rawRY, centerRY);

                            // Process Gyroscope Mouse Movement
                            if (calibrated && _mappingActive && _config.EnableGyroMouse)
                            {
                                // Determine activation button status
                                bool buttonPressed = false;
                                string btn = _config.GyroActivationButton;
                                if (!string.IsNullOrEmpty(btn))
                                {
                                    // Triggers must be pressed to the bottom (hard threshold)
                                    // to count as "held" for gyro activation — a deliberate
                                    // full pull, not a light touch.
                                    if (btn.Equals("LT", StringComparison.OrdinalIgnoreCase) || btn.Equals("ZL", StringComparison.OrdinalIgnoreCase))
                                        buttonPressed = ltVal >= _config.TriggerHardThreshold;
                                    else if (btn.Equals("RT", StringComparison.OrdinalIgnoreCase) || btn.Equals("ZR", StringComparison.OrdinalIgnoreCase))
                                        buttonPressed = rtVal >= _config.TriggerHardThreshold;
                                    else if (XInputButtons.TryGetValue(btn, out ushort mask))
                                        buttonPressed = (wButtons & mask) != 0;
                                }

                                bool isGyroActive = false;
                                string mode = _config.GyroActivationMode;
                                if (string.IsNullOrEmpty(mode) || mode.Equals("AlwaysOn", StringComparison.OrdinalIgnoreCase))
                                {
                                    isGyroActive = true;
                                }
                                else if (mode.Equals("HoldToActivate", StringComparison.OrdinalIgnoreCase))
                                {
                                    isGyroActive = buttonPressed;
                                }
                                else if (mode.Equals("HoldToPause", StringComparison.OrdinalIgnoreCase))
                                {
                                    isGyroActive = !buttonPressed;
                                }
                                else if (mode.Equals("LTwithRStick", StringComparison.OrdinalIgnoreCase))
                                {
                                    // Activate gyro only when LT is held AND right stick is being moved (outside deadzone)
                                    bool ltHeld = ltVal >= _config.TriggerLightThreshold;
                                    double rStickMag = Math.Sqrt((double)sThumbRX * sThumbRX + (double)sThumbRY * sThumbRY);
                                    double rDeadX = _config.RStickDeadzoneX > 0 ? _config.RStickDeadzoneX : _config.Deadzone;
                                    double rDeadY = _config.RStickDeadzoneY > 0 ? _config.RStickDeadzoneY : _config.Deadzone;
                                    double rDeadAvg = (rDeadX + rDeadY) / 2.0;
                                    bool rStickActive = rStickMag > rDeadAvg;
                                    isGyroActive = ltHeld && rStickActive;
                                }

                                if (isGyroActive)
                                {
                                    // Switch Pro IMU gyro axes (controller held normally):
                                    //   X = roll  (tilt left / right)
                                    //   Y = pitch (tilt forward / back)
                                    //   Z = yaw   (turn left / right)
                                    double calRoll = avgGyroX - gyroBiasX;
                                    double calPitch = avgGyroY - gyroBiasY;
                                    double calYaw = avgGyroZ - gyroBiasZ;

                                    // Convert to deg/s up front so the displacement is
                                    // angle-based (deg/s × dt), identical to the Ally path.
                                    double rollDps = calRoll * SwitchDpsPerLsb;
                                    double pitchDps = calPitch * SwitchDpsPerLsb;
                                    double yawDps = calYaw * SwitchDpsPerLsb;

                                    LiveGyroPitch = pitchDps;
                                    LiveGyroRoll = rollDps;
                                    LiveGyroYaw = yawDps;

                                    // Horizontal source: Player space mixes yaw + roll so turning
                                    // works at any device tilt; otherwise pure Yaw (or Roll).
                                    double horizDps;
                                    if (_config.GyroSpace.Equals("player", StringComparison.OrdinalIgnoreCase))
                                        horizDps = yawDps + rollDps;
                                    else
                                        horizDps = _config.GyroHorizontalAxis.Equals("Roll", StringComparison.OrdinalIgnoreCase) ? rollDps : yawDps;
                                    double vertDps = pitchDps;

                                    double signX = _config.GyroInvertX ? 1.0 : -1.0;
                                    double signY = _config.GyroInvertY ? 1.0 : -1.0;

                                    // Real elapsed time since the previous gyro frame (seconds).
                                    long nowMs = Environment.TickCount64;
                                    double gyroDt = lastGyroTickMs == 0 ? 0.0 : (nowMs - lastGyroTickMs) / 1000.0;
                                    lastGyroTickMs = nowMs;

                                    // Angular speed (deg/s) drives the pipeline's tightening /
                                    // sensitivity-curve / smoothing thresholds.
                                    double speedDps = Math.Sqrt(horizDps * horizDps + vertDps * vertDps);

                                    // Skip the first frame and any long stall so re-activation
                                    // doesn't produce a jump (mirrors the Ally path).
                                    if (gyroDt > 0.0 && gyroDt <= 0.2)
                                    {
                                        var (moveX, moveY) = GyroPipeline.BaseVelocity(
                                            horizDps, vertDps, gyroDt, signX, signY,
                                            _config.GyroSensitivityX, _config.GyroSensitivityY, GetEffectiveYAxisRatio());

                                        var (dx, dy) = _switchGyroPipeline.Process(moveX, moveY, speedDps, _config, GetGyroAppSensitivity());
                                        if (dx != 0 || dy != 0)
                                            InputSimulator.MoveMouse(dx, dy);
                                    }
                                }
                                else
                                {
                                    lastGyroTickMs = 0; // reset dt so re-activation doesn't jump
                                    _switchGyroPipeline.Reset();
                                }
                            }

                            lock (_switchStateLock)
                            {
                                _switchState.Gamepad.wButtons = wButtons;
                                _switchState.Gamepad.sThumbLX = sThumbLX;
                                _switchState.Gamepad.sThumbLY = sThumbLY;
                                _switchState.Gamepad.sThumbRX = sThumbRX;
                                _switchState.Gamepad.sThumbRY = sThumbRY;
                                _switchState.Gamepad.bLeftTrigger = ltVal;
                                _switchState.Gamepad.bRightTrigger = rtVal;
                                _switchStateConnected = true;
                                _lastSwitchActiveTime = DateTime.UtcNow;
                            }
                        }
                        else
                        {
                            consecutiveNon30Reports++;
                            if (consecutiveNon30Reports >= 120 && (DateTime.UtcNow - lastSubcommandRetryTime).TotalSeconds >= 2)
                            {
                                Log($"[SwitchPro HID] Received {consecutiveNon30Reports} consecutive non-0x30 reports (Report ID: 0x{data[0]:X2}). Controller might be in simple HID mode. Re-sending initialization subcommands...");
                                try
                                {
                                    SendSwitchProSubcommand(readStream, 0x40, new byte[] { 0x01 });
                                    Thread.Sleep(20);
                                    SendSwitchProSubcommand(readStream, 0x03, new byte[] { 0x30 });
                                    Thread.Sleep(20);
                                }
                                catch (Exception ex)
                                {
                                    Log($"[SwitchPro HID] Failed to re-send initialization subcommands: {ex.Message}");
                                }
                                consecutiveNon30Reports = 0;
                                lastSubcommandRetryTime = DateTime.UtcNow;
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Log($"[SwitchPro HID] Loop error: {ex.Message}");
                }
                finally
                {
                    if (readStream != null)
                    {
                        try { readStream.Dispose(); } catch { }
                    }
                    lock (_switchStateLock)
                    {
                        _switchStateConnected = false;
                    }
                }

                if (_running)
                {
                    Thread.Sleep(3000);
                }
            }
            Log("[SwitchPro HID] Thread finished.");
        }

        #endregion
    }
}
