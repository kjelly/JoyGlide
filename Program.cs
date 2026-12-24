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
                        UpdateStatusToast(activeProcess, pollTickMs);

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

                                TickSmoothScroll();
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

    }
}
