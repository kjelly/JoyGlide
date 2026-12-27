using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace JoyGlide
{
    public class AppConfig
    {
        // Increment when defaults require a targeted migration of existing per-user
        // configurations.  Missing values deserialize as 0 (the pre-versioned format).
        public int ConfigurationVersion { get; set; } = 2;
        public int Deadzone { get; set; } = 8000;
        // LT and RT fire at the light threshold. Only LT has an additional hard binding.
        public byte TriggerLightThreshold { get; set; } = 30;
        public byte TriggerHardThreshold { get; set; } = 180;
        // On digital triggers (no analog travel, e.g. Switch ZL/ZR) the hard zone
        // can't be a pressure threshold, so holding past this many milliseconds
        // counts as a "hard" press instead, keeping LT_Hard usable.
        public double TriggerDigitalHardDwellMs { get; set; } = 350.0;
        public double StartAngleThresholdDegrees { get; set; } = 25.0; // Narrow start angle to prevent accidental trigger
        public double KeepAngleThresholdDegrees { get; set; } = 65.0;  // Wide keep angle to prevent accidental release
        public int RepeatDelayMs { get; set; } = 200;
        public int RepeatIntervalMs { get; set; } = 60;
        // DPad debounce: the DPad direction must stay stable this long (ms) before
        // it fires, filtering transient diagonals on near-cardinal presses. 0 = off.
        public int DpadDebounceMs { get; set; } = 30;
        public bool EnableLStickDynamicRepeat { get; set; } = true;
        public int LStickRepeatIntervalMaxMs { get; set; } = 400;
        public int LStickRepeatDelayMaxMs { get; set; } = 400;
        // Task View (Win+Tab) / Alt+Tab animate every selection move, so the
        // left stick slows down while one is open: these are the full-push times, and
        // lighter pushes stretch in proportion. 0 = off.
        public int TaskSwitcherRepeatDelayMs { get; set; } = 400;
        public int TaskSwitcherRepeatIntervalMs { get; set; } = 160;
        public bool EnableTerminalStrictMode { get; set; } = true;
        public double TerminalStartAngleThresholdDegrees { get; set; } = 15.0;
        public double TerminalKeepAngleThresholdDegrees { get; set; } = 45.0;
        public List<string> TerminalProcesses { get; set; } = new() { "windowsterminal", "powershell", "cmd", "conhost", "openconsole", "bash", "wsl", "git-bash", "mintty", "tabby" };
        public int TerminalRepeatDelayMinMs { get; set; } = 300;
        public int TerminalRepeatDelayMaxMs { get; set; } = 400;
        public int TerminalRepeatIntervalMinMs { get; set; } = 120;
        public int TerminalRepeatIntervalMaxMs { get; set; } = 400;
        public double LStickAxisSnapRangeDegrees { get; set; } = 15.0;
        public bool EnableLStickAxisLock { get; set; } = false;
        public bool EnableTerminalAxisLock { get; set; } = true;
        public double VerticalSectorAngleDegrees { get; set; } = 110.0;
        public double MouseSpeed { get; set; } = 20.0;
        // Right-stick deflection → cursor-speed curve. See MouseCurveMode for semantics.
        // Default Linear is the most intuitive for desktop cursor use.
        public MouseCurveMode MouseCurveMode { get; set; } = MouseCurveMode.Linear;
        // Power-curve exponent used when MouseCurveMode = Exponential.
        // 1.0 = linear, 2.0 = quadratic, 3.0 = cubic (larger = slower at small deflections, faster at full push)
        public double MouseSpeedExponent { get; set; } = 2.5;
        // Time-based accel ramp (independent of the curve). 0 disables ramping.
        public double MouseAccelerationTime { get; set; } = 0.0;
        public double MouseMaxAccelerationMultiplier { get; set; } = 1.0;
        public double MouseSmoothingFactor { get; set; } = 0.2;
        public double MouseYAxisRatio { get; set; } = 0.65;
        public double MouseEdgeBoostThreshold { get; set; } = 0.95;
        public double MouseEdgeBoostMultiplier { get; set; } = 1.5;

        // Linearity Optimizations
        public bool EnableDynamicMouseSmoothing { get; set; } = true;
        public double MinMouseSmoothingFactor { get; set; } = 0.05;
        public double MaxMouseSmoothingFactor { get; set; } = 0.85;
        // Piecewise-curve parameters used when MouseCurveMode = Piecewise.
        public double PiecewiseMouseThreshold { get; set; } = 0.60;
        public double PiecewiseMouseLowSpeedMax { get; set; } = 0.30;
        public bool EnableAmplitudeDependentAcceleration { get; set; } = true;
        public double MouseAccelerationMagnitudeThreshold { get; set; } = 0.50;
        public bool AutoDetectMouseYAxisRatio { get; set; } = true;

        public bool EnableEllipticalDeadzone { get; set; } = true;
        public int RStickDeadzoneX { get; set; } = 0;
        public int RStickDeadzoneY { get; set; } = 0;
        public bool EnableMouseInertia { get; set; } = false;
        public double MouseInertiaDeceleration { get; set; } = 300.0;
        public double MouseInertiaThreshold { get; set; } = 5.0;

        // Mutually exclusive with EnableDualStickDirectionalSpeed below; directional
        // speed takes precedence when both are on. Default off so the active
        // behaviour is unambiguous (directional speed governs by default).
        public bool EnableDualStickPrecision { get; set; } = false;
        public double DualStickPrecisionReductionLimit { get; set; } = 0.70;

        public bool EnableDualStickDirectionalSpeed { get; set; } = true;
        public double DualStickSameDirectionBoostLimit { get; set; } = 0.50;
        public double DualStickOppositeDirectionReductionLimit { get; set; } = 0.70;

        public bool EnableLtFrequencyScaling { get; set; } = true;
        // Key-repeat rate (presses/second) when LT is fully engaged. The repeat
        // rate is interpolated linearly from the base rate up to this value, then
        // hard-capped — so pulling LT speeds up key repeat predictably and can
        // never flood the target app. Replaces the old LtFrequencyBoostLimit.
        public double LtMaxRepeatRateHz { get; set; } = 30.0;
        // On controllers WITHOUT analog triggers (e.g. Switch Pro ZL), LT intensity
        // ramps from 0 to 1 over this many milliseconds of holding, since pressure
        // is unavailable. Lower = reaches full boost faster.
        public double LtDigitalRampMs { get; set; } = 600.0;

        // Smooth scrolling for the MouseScroll* actions: instead of one full wheel
        // notch (120) per repeat, a held button sends many small deltas, starting
        // slow and accelerating. A tap still scrolls exactly one notch in total.
        public bool EnableSmoothScroll { get; set; } = true;
        // Smallest wheel delta sent (1-120; 120 = one notch). Smaller is smoother.
        public int SmoothScrollStep { get; set; } = 30;
        // Speeds in notches per second: held speed starts here...
        public double SmoothScrollStartSpeed { get; set; } = 6.0;
        // ...and ramps up to this while the button stays down.
        public double SmoothScrollMaxSpeed { get; set; } = 36.0;
        // Time to go from start to max speed (after a short hold delay).
        public double SmoothScrollAccelMs { get; set; } = 1800.0;
        // Processes or process groups that keep the old one-notch-per-repeat
        // scrolling, for programs that mishandle wheel deltas smaller than 120.
        public List<string> SmoothScrollExcludedProcesses { get; set; } = new();
        public bool EnableLtMouseSpeedTransition { get; set; } = false;
        public double LtMouseDecelFactor { get; set; } = 1.00;
        public double LtMouseAccelFactor { get; set; } = 2.00;

        public bool EnableRtMouseSpeedTransition { get; set; } = false;
        public double RtMouseDecelFactor { get; set; } = 1.00;
        public double RtMouseAccelFactor { get; set; } = 2.00;

        public bool EnableLtSmoothingControl { get; set; } = true;
        public double LtExtremeSmoothingTarget { get; set; } = 0.03;

        public Dictionary<string, double> AppSpecificMouseSpeed { get; set; } = new();

        // NOTE: stick drift offsets and stick range reaches used to live here, but they
        // are machine-learned at runtime (not hand-edited) and are now persisted in a
        // separate file via LearnedConfig.  See Config/LearnedConfig.cs.

        // Stick range calibration parameters (hand-tunable algorithm knobs, not learned)
        public int StickCalPlateauWindow { get; set; } = 15;
        public double StickCalPlateauTightness { get; set; } = 0.02;
        public double StickCalActiveRegionFraction { get; set; } = 0.35;
        public double StickCalMaxBoost { get; set; } = 1.8;

        // Modular mapping toggles
        public bool EnableLeftStickMapping { get; set; } = true;   // Snap locking Left Stick to Arrows
        public bool EnableRightStickMouse { get; set; } = true;    // Map Right Stick to Mouse Cursor (enabled for Joyxoff migration)
        public bool EnableButtonMappings { get; set; } = true;     // Map buttons to mouse clicks (enabled for Joyxoff migration)

        public bool EnableStartBackToggle { get; set; } = true;    // Press Start+Back to toggle active/inactive mapping
        public bool EnableOskRtSwitchInputMethod { get; set; } = true; // While the on-screen keyboard is open, press RT to send Win+Space (cycle input methods)
        public bool EnableOskCcSwitchInputMethod { get; set; } = true; // While the on-screen keyboard is open, press Command Center button to send Win+Space (cycle input methods)
        public bool EnableOskAcSwitchInputMethod { get; set; } = false; // While the on-screen keyboard is open, press Armoury Crate button to send Win+Space (cycle input methods)
        public uint OskSwitchInputMethodVK { get; set; } = 0x87; // Keyboard hook VK shortcut (e.g. F24 = 0x87) to switch input method when OSK is visible

        // OSK cursor precision: while the on-screen keyboard is visible, the
        // right-stick mouse is slowed down inside the OSK rect so the user can
        // aim at the small key targets. AGENTS.md §1 (RStick = mouse) and §6
        // (Pro Controller / OSK) still apply — this is a *speed* modifier, not
        // a behavior change.
        public bool EnableOskCursorPrecision { get; set; } = true;
        public double OskCursorSpeedMultiplier { get; set; } = 0.40; // 0.40 = 40% of normal MouseSpeed
        public int OskCursorEdgePaddingPx { get; set; } = 8;         // Inward padding on the OSK hit-rect (px)
        public string KeyMode { get; set; } = "ArrowKeys";        // ArrowKeys, WASD, Custom

        public string BaseMode { get; set; } = "Auto";             // Mouse, Gamepad, Auto
        public bool ControlHardwareMode { get; set; } = true;
        public List<string> FullscreenWhitelist { get; set; } = new() { "chrome", "firefox", "chatgpt" };
        public Dictionary<string, string> AppSpecificModes { get; set; } = new();
        public List<string> ActiveControllers { get; set; } = new() { "All" };

        public Dictionary<string, ButtonAction> ButtonMappings { get; set; } = new();
        public Dictionary<string, Dictionary<string, ButtonAction>> AppSpecificMappings { get; set; } = new();

        // Process groups: group name → member process names (lowercase, no .exe).
        // Any app-specific dictionary below (mappings / Layer 2 / gestures) may be
        // keyed by a GROUP name as well as a process name.  A focused process
        // resolves in order: exact process key → group key(s) it belongs to →
        // global default.  This lets one "browser" / "terminal" config cover many
        // programs without duplication, while a process-specific key can still
        // override the group for that one program.
        public Dictionary<string, List<string>> ProcessGroups { get; set; } = new();

        // Layer 2 mappings — active while LT (scroll/precision) is held.
        // Only A/B/X/Y and DPad are eligible; unset buttons fall back to normal mappings.
        public Dictionary<string, ButtonAction> Layer2Mappings { get; set; } = new();
        public Dictionary<string, Dictionary<string, ButtonAction>> AppSpecificLayer2Mappings { get; set; } = new();

        // ── Layer 2 Stick Gestures (mouse-gesture style) ─────────────────────────
        // When the Layer 2 modifier (LB) is held, the left and right sticks
        // stop emitting arrow keys / mouse movement and instead build up a
        // directional stroke.  When the stick is released back to center the
        // stroke is matched against the per-stick gesture map and the
        // corresponding ButtonAction is executed.
        public bool EnableStickGestures { get; set; } = true;

        // Stick magnitude (0–32767) required to START a new stroke segment.
        public int GestureStartThreshold { get; set; } = 20000;

        // Stick magnitude below which the stick is considered "at rest" and
        // the current stroke is COMMITTED.  Should be smaller than StartThreshold
        // to provide hysteresis and avoid flicker commits.
        public int GestureReleaseThreshold { get; set; } = 12000;

        // How long (ms) a stroke may rest near the centre while it reverses
        // (e.g. Down then Up) before it is committed as it stands.  Only
        // applies while a reversing sequence is bound for the stroke so far;
        // a single stroke in such a direction commits this much later.
        public int GestureReversalDwellMs { get; set; } = 300;

        // ── Letter wheel ─────────────────────────────────────────────────────
        // While LB is held, pushing the left stick picks one of eight
        // directions and Y/X/B/A type one of the four characters shown there;
        // RB switches to digits and symbols, RT to capitals. While this is on,
        // the left stick draws no gestures (the right stick still does).
        public bool EnableLetterWheel { get; set; } = false;
        // Letters and digits are sent as real key presses, so the input method
        // and Caps Lock treat them as typed keys. Off: every character is sent
        // as text, bypassing the input method. Symbols are always sent as text.
        public bool LetterWheelSendKeys { get; set; } = true;

        // Shortcut wheel: hold LB, push the right stick to one of eight
        // directions and press the D-pad to run one of the four shortcuts
        // shown there. While this is on, the right stick draws no gestures.
        public bool EnableShortcutWheel { get; set; } = false;
        // Cells keyed "Sector:Pad". Sector is Up, UpRight, Right, DownRight,
        // Down, DownLeft, Left, UpLeft or Center (stick at rest); Pad is the
        // D-pad direction Up, Left, Right or Down.
        public Dictionary<string, ButtonAction> ShortcutWheel { get; set; } = new();
        // Cells that differ per process or process group. "None" empties a cell.
        public Dictionary<string, Dictionary<string, ButtonAction>> AppSpecificShortcutWheel { get; set; } = new();
        // The name shown on each block, keyed by sector ("Up", "RB+Left"),
        // and the names that differ per process or process group.
        public Dictionary<string, string> ShortcutWheelTitles { get; set; } = new();
        public Dictionary<string, Dictionary<string, string>> AppSpecificShortcutWheelTitles { get; set; } = new();

        // Visual stick gesture overlay (set false to hide the on-screen pad).
        public bool ShowStickGestureOverlay { get; set; } = true;
        // Briefly show "映射已暫停 / 已啟用" at the top of the screen when mapping
        // pauses or resumes (entering a game, the Xbox app, Start+Back…).
        public bool ShowStatusToast { get; set; } = true;
        // After a cursor jump, a ring closes in on the pointer so it is easy to find.
        public bool ShowCursorJumpRing { get; set; } = true;

        // Per-stick gesture maps.  Key = Direction (Up/Down/Left/Right),
        // Value = ButtonAction executed when that single-segment gesture
        // (or a stroke ending in that direction) is committed.
        public Dictionary<Direction, ButtonAction> LeftStickGestures { get; set; } = new();
        public Dictionary<Direction, ButtonAction> RightStickGestures { get; set; } = new();

        // App-specific overrides for the per-stick gesture maps.
        public Dictionary<string, Dictionary<Direction, ButtonAction>> AppSpecificLeftStickGestures { get; set; } = new();
        public Dictionary<string, Dictionary<Direction, ButtonAction>> AppSpecificRightStickGestures { get; set; } = new();

        // ── Multi-segment stick gestures ─────────────────────────────────────
        // A single stroke can string several cardinal directions together
        // (e.g. ↑ → ↓) before being released back to centre.  Each binding maps
        // an ordered direction sequence to a ButtonAction.  On commit the full
        // sequence is matched against these lists FIRST (exact, ordered match);
        // if nothing matches, the engine falls back to the single-direction maps
        // above using the stroke's final direction (so old configs keep working).
        public List<StickGestureSequence> LeftStickGestureSequences { get; set; } = new();
        public List<StickGestureSequence> RightStickGestureSequences { get; set; } = new();

        // App-specific overrides for the multi-segment sequence lists.
        public Dictionary<string, List<StickGestureSequence>> AppSpecificLeftStickGestureSequences { get; set; } = new();
        public Dictionary<string, List<StickGestureSequence>> AppSpecificRightStickGestureSequences { get; set; } = new();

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

        // Haptic Rumble settings
        public bool EnableHaptics { get; set; } = true;
        public double HapticIntensity { get; set; } = 0.5;
        public bool HapticSectorChange { get; set; } = true;
        public bool HapticKeyType { get; set; } = true;
        public bool HapticStickSnap { get; set; } = false;
        public bool HapticGestureStroke { get; set; } = true;
        public bool HapticGestureCommit { get; set; } = true;
        public bool HapticStateToggle { get; set; } = true;

        // Gyro Mouse settings
        public bool EnableGyroMouse { get; set; } = false;
        // Pixels of cursor movement per degree of device rotation (per axis).
        // SHARED by BOTH the Switch-Pro gyro and the ROG Ally built-in gyro: both
        // paths integrate angular velocity over real elapsed time (deg/s × dt =
        // degrees) and multiply by this, so the same physical wrist motion moves
        // the cursor the same distance on either controller, independent of each
        // source's report rate.
        public double GyroSensitivityX { get; set; } = 8.0;
        public double GyroSensitivityY { get; set; } = 8.0;
        public double GyroDeadzone { get; set; } = 40.0;
        public string GyroHorizontalAxis { get; set; } = "Yaw"; // Yaw or Roll
        public bool GyroInvertX { get; set; } = false; // flip horizontal direction
        public bool GyroInvertY { get; set; } = false; // flip vertical direction
        public string GyroActivationMode { get; set; } = "AlwaysOn"; // AlwaysOn, HoldToActivate, HoldToPause, LTwithRStick
        public string GyroActivationButton { get; set; } = "LT"; // LT, RT, LB, RB, etc.

        // Shared gyro mouse pipeline — applies to BOTH the Switch-Pro gyro and
        // the ROG Ally built-in gyro so they feel consistent. All thresholds are
        // in degrees/second so they behave identically across both sources.
        //
        // Gyro "space": "local" = horizontal is pure yaw (turn). "player" mixes
        // yaw + roll so turning works regardless of how the device is tilted —
        // handy on a handheld held at an angle.
        public string GyroSpace { get; set; } = "local"; // local | player
        // Continuous auto-calibration: track and cancel gyro drift while the
        // controller is held still (Switch-Pro; the Ally gyro is OS-calibrated).
        public bool GyroAutoCalibrate { get; set; } = true;
        // Soft tightening — a smooth low-speed deadzone (deg/s) that fades out
        // jitter instead of a hard cut-off.
        public bool GyroEnableTightening { get; set; } = true;
        public double GyroTighteningThreshold { get; set; } = 4.0;
        // Two-point sensitivity curve (gain multipliers at the two speeds, deg/s).
        public bool GyroEnableAcceleration { get; set; } = true;
        public double GyroSlowSens { get; set; } = 1.0;       // gain at/below slow speed
        public double GyroFastSens { get; set; } = 2.0;       // gain at/above fast speed
        public double GyroSlowThreshold { get; set; } = 5.0;  // deg/s
        public double GyroFastThreshold { get; set; } = 75.0; // deg/s (also smoothing reference)
        public bool GyroEnableSmoothing { get; set; } = true;
        public double GyroSmoothingStrength { get; set; } = 0.4; // 0 = off, up to 0.95 = heavier smoothing when slow
        // Per-process gyro sensitivity multiplier (process name, lowercase, no .exe).
        public Dictionary<string, double> AppSpecificGyroSensitivity { get; set; } = new();

        // ROG Ally built-in IMU gyro (via Windows.Devices.Sensors.Gyrometer).
        // Independent of the Switch-Pro gyro above. When enabled, fully pressing
        // LT (past TriggerHardThreshold) lets you tilt/turn the device to make
        // fine mouse adjustments. Velocity-mapped, so it never drifts.
        public bool EnableAllyGyro { get; set; } = true;
        // Sensitivity is the shared GyroSensitivityX/Y above (px per degree) — the
        // Ally no longer has its own sensitivity so both controllers feel identical.
        // Ignore angular velocity below this (deg/s) to reject hand-tremor / sensor noise.
        public double AllyGyroDeadzoneDegPerSec { get; set; } = 1.5;
        public bool AllyGyroInvertX { get; set; } = false;
        public bool AllyGyroInvertY { get; set; } = false;
        // Which device axis drives horizontal cursor movement: "Yaw" (turn) or "Roll" (tilt sideways).
        public string AllyGyroHorizontalAxis { get; set; } = "Yaw";
        // Require LT fully pressed to activate. If false, the gyro fine-aim is always on.
        public bool AllyGyroRequireLtBottom { get; set; } = true;

        // DInput fallback configuration — maps winmm axes to XInput equivalents
        // for Bluetooth controllers that don't speak XInput.
        public DInputConfig DInput { get; set; } = new();

        // When false (default), high-frequency diagnostic logging (per-tick
        // keyboard/OSK detection, trigger value changes, etc.) is suppressed so
        // helper_log.txt stays small and the hot polling loop does less disk I/O.
        // Turn on only when debugging a specific issue.
        public bool EnableVerboseLogging { get; set; } = false;

        [JsonIgnore]
        public Dictionary<Direction, KeyMapping> ActiveKeys { get; set; } = new();
    }

    /// <summary>
    /// A single multi-segment stick-gesture binding: an ordered sequence of
    /// cardinal directions (e.g. [Up, Right, Down]) and the action it triggers
    /// when the user draws that exact sequence with one stick while Layer 2 is held.
    /// </summary>
    public class StickGestureSequence
    {
        /// <summary>Ordered cardinal directions making up the gesture (no consecutive duplicates).</summary>
        public List<Direction> Sequence { get; set; } = new();

        /// <summary>Action executed when the stroke matches <see cref="Sequence"/> exactly.</summary>
        public ButtonAction Action { get; set; } = new();
    }

    /// <summary>
    /// Configuration for DInput fallback controller support.
    /// See PInvoke/DInputAdapter.cs for axis source semantics.
    /// </summary>
    public class DInputConfig
    {
        /// <summary>Axis deadzone in DInput units. Default 4000.</summary>
        public int Deadzone { get; set; } = 4000;
        /// <summary>DInput axis for left stick X. One of: X, Y, Z, Rx, Ry, Rz, Slider0, Slider1, None.</summary>
        public string AxisLX { get; set; } = "X";
        /// <summary>DInput axis for left stick Y.</summary>
        public string AxisLY { get; set; } = "Y";
        /// <summary>DInput axis for right stick X.</summary>
        public string AxisRX { get; set; } = "Z";
        /// <summary>DInput axis for right stick Y. Typically Rz for Xbox-style pads.</summary>
        public string AxisRY { get; set; } = "Rz";
        /// <summary>DInput axis for left trigger. Try Z or Slider0.</summary>
        public string AxisLT { get; set; } = "None";
        /// <summary>DInput axis for right trigger. Try Rz or Slider1.</summary>
        public string AxisRT { get; set; } = "None";
        /// <summary>When true, LT and RT share one axis (split at center).</summary>
        public bool TrigCombined { get; set; } = false;
    }
}
