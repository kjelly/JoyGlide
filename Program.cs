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
                var loop = new PollLoopState();
                var xboxMode = new XboxModeMonitor(Log);
                using var composition = new XboxCursorComposition(new DesktopColorEffect(), Log);
                var inputGate = new XboxInputGate();
                bool rawRequested = false;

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
                    CheckExternalConfigEdits(loop, pollTickMs);

                    PollPeriodicStatus(loop);

                    // 3. Read Controller State from all connected controllers
                    PollHeartbeat.Progress(Environment.TickCount64, "controller drivers");
                    XInputNative.XINPUT_STATE state = default;
                    bool connected = false;

                    ReadXInputControllers(pollTickMs, ref state, ref connected);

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

                    RefreshDInputDevices(loop, xinputConnected);

                    ReadDInputControllers(xinputConnected, ref state, ref connected, ref allyViaDInput);

                    ReadSwitchProController(ref state, ref connected);

                    LogInputSourceChange(allyRaw, xinputConnected, allyViaDInput, connected);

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

                    HandleStartBackToggle(in state, connected, nativeXbox, pollTickMs);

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

                        UpdateHardwareModeOverride(activeProcess, isOskVisible, nativeXbox);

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
                            ProcessFullMapping(in state, gameModeConsumedButtons);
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

                    HandleAlwaysOnQuickActions(in state, connected, nativeXbox, xbox);

                    FlushPendingSaves(loop);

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
