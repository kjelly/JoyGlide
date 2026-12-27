using System.Text.Json;
using System.Text.Json.Serialization;

namespace JoyGlide;

internal sealed record PreparedConfiguration(AppConfig Values, HelperMode Mode, ConfigurationSnapshot? Save);

// Only mutates private candidates. Published configurations are never merged in place.
internal static class ConfigurationBuilder
{
    internal static readonly JsonSerializerOptions FileOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    internal static PreparedConfiguration FromFile(string json)
    {
        var source = JsonSerializer.Deserialize<AppConfig>(json, FileOptions)
            ?? throw new JsonException("Empty configuration.");
        var config = CreateDefaultConfiguration();
        bool migrated = MergeConfiguration(source, config);
        return Prepare(config, migrated);
    }

    internal static PreparedConfiguration FromEdit(ConfigurationSnapshot snapshot, bool save)
    {
        var config = snapshot.ReadValues();
        MigrateAndEnforceMappingInvariants(config.ConfigurationVersion, config);
        return Prepare(config, save);
    }

    internal static PreparedConfiguration Prepare(AppConfig config, bool save)
    {
        Program.ParseConfigurationKeys(config);
        ApplyModeMappings(config);
        if (!Enum.TryParse<HelperMode>(config.BaseMode, true, out var mode)) mode = HelperMode.Auto;
        config.BaseMode = mode.ToString();
        return new(config, mode, save ? new ConfigurationSnapshot(config) : null);
    }

    internal static AppConfig CreateDefaultConfiguration()
    {
        var config = new AppConfig();
        config.BaseMode = "Auto";
        config.ControlHardwareMode = true;
        config.EnableLStickDynamicRepeat = true;
        config.LStickRepeatIntervalMaxMs = 400;
        config.LStickRepeatDelayMaxMs = 400;
        config.TaskSwitcherRepeatDelayMs = 400;
        config.TaskSwitcherRepeatIntervalMs = 160;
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
            // Tab switching lives here because the letter wheel uses the left stick while LB is held.
            new()
            {
                Action = QuickActionMenu.SubmenuAction, Label = "分頁", Items = new()
                {
                    new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "Shift", "Tab" }, Label = "上一分頁 (Ctrl+Shift+Tab)" },
                    new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "Tab" }, Label = "下一分頁 (Ctrl+Tab)" },
                    new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "T" }, Label = "開新分頁 (Ctrl+T)" },
                    new() { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "W" }, Label = "關閉分頁 (Ctrl+W)" },
                }
            },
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
        // Hold LB and push the left stick to type. The left-stick gestures
        // below only take effect when the letter wheel is turned off.
        config.EnableLetterWheel = true;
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
        // Hold LB and push the right stick, then press the D-pad. The
        // right-stick gestures above only take effect when this is turned off.
        config.EnableShortcutWheel = true;
        config.ShortcutWheel = new()
        {
            ["Up:Up"] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "T" }, Label = "開新分頁 (Ctrl+T)" },
            ["Up:Left"] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "Shift", "Tab" }, Label = "上一分頁 (Ctrl+Shift+Tab)" },
            ["Up:Right"] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "Tab" }, Label = "下一分頁 (Ctrl+Tab)" },
            ["Up:Down"] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "W" }, Label = "關閉分頁 (Ctrl+W)" },
            ["Right:Up"] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "F" }, Label = "尋找 (Ctrl+F)" },
            ["Right:Left"] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Alt", "Left" }, Label = "返回 (Alt+←)" },
            ["Right:Right"] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Alt", "Right" }, Label = "前進 (Alt+→)" },
            ["Right:Down"] = new ButtonAction { Action = "ComboPress", VirtualKeys = new() { "Ctrl", "R" }, Label = "重新整理 (Ctrl+R)" },
        };
        config.ShortcutWheelTitles = new() { ["Up"] = "分頁", ["Right"] = "瀏覽" };
        return config;
    }

    internal static bool MergeConfiguration(AppConfig source, AppConfig config)
    {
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
        config.TaskSwitcherRepeatDelayMs = source.TaskSwitcherRepeatDelayMs;
        config.TaskSwitcherRepeatIntervalMs = source.TaskSwitcherRepeatIntervalMs;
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
        config.EnableSmoothScroll = source.EnableSmoothScroll;
        config.SmoothScrollStep = Math.Clamp(source.SmoothScrollStep, 1, SmoothScroller.Notch);
        config.SmoothScrollStartSpeed = source.SmoothScrollStartSpeed;
        config.SmoothScrollMaxSpeed = source.SmoothScrollMaxSpeed;
        config.SmoothScrollAccelMs = source.SmoothScrollAccelMs;
        if (source.SmoothScrollExcludedProcesses != null)
            config.SmoothScrollExcludedProcesses = new List<string>(source.SmoothScrollExcludedProcesses);
        config.EnableLtMouseSpeedTransition = source.EnableLtMouseSpeedTransition;
        config.LtMouseDecelFactor = source.LtMouseDecelFactor;
        config.LtMouseAccelFactor = source.LtMouseAccelFactor;

        config.EnableRtMouseSpeedTransition = source.EnableRtMouseSpeedTransition;
        config.RtMouseDecelFactor = source.RtMouseDecelFactor;
        config.RtMouseAccelFactor = source.RtMouseAccelFactor;

        config.EnableLtSmoothingControl = source.EnableLtSmoothingControl;
        config.LtExtremeSmoothingTarget = source.LtExtremeSmoothingTarget;

        config.EnableOskRtSwitchInputMethod = source.EnableOskRtSwitchInputMethod;
        config.EnableOskCcSwitchInputMethod = source.EnableOskCcSwitchInputMethod;
        config.EnableOskAcSwitchInputMethod = source.EnableOskAcSwitchInputMethod;
        config.OskSwitchInputMethodVK = source.OskSwitchInputMethodVK;
        config.EnableOskCursorPrecision = source.EnableOskCursorPrecision;
        config.OskCursorSpeedMultiplier = source.OskCursorSpeedMultiplier;
        config.OskCursorEdgePaddingPx = source.OskCursorEdgePaddingPx;

        config.EnableLeftStickMapping = source.EnableLeftStickMapping;
        config.EnableRightStickMouse = source.EnableRightStickMouse;
        config.EnableButtonMappings = source.EnableButtonMappings;

        config.EnableHaptics = source.EnableHaptics;
        config.HapticIntensity = Math.Clamp(source.HapticIntensity, 0, 1);
        config.HapticSectorChange = source.HapticSectorChange;
        config.HapticKeyType = source.HapticKeyType;
        config.HapticStickSnap = source.HapticStickSnap;
        config.HapticGestureStroke = source.HapticGestureStroke;
        config.HapticGestureCommit = source.HapticGestureCommit;
        config.HapticStateToggle = source.HapticStateToggle;
        config.EnableVerboseLogging = source.EnableVerboseLogging;
        if (source.DInput != null) config.DInput = source.DInput;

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
        // by ConfigurationService right before ConfigureCalibrators() seeds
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
        // gesture maps in config.json never reached the runtime and never fired).
        config.EnableStickGestures = source.EnableStickGestures;
        config.EnableLetterWheel = source.EnableLetterWheel;
        config.LetterWheelSendKeys = source.LetterWheelSendKeys;
        config.EnableShortcutWheel = source.EnableShortcutWheel;
        // A config written before the wheel existed has no cells: keep the defaults.
        if (source.ShortcutWheel is { Count: > 0 })
            config.ShortcutWheel = source.ShortcutWheel
                .Where(cell => ShortcutWheel.IsKey(cell.Key) && cell.Value != null)
                .ToDictionary(cell => cell.Key, cell => cell.Value);
        if (source.ShortcutWheelTitles is { Count: > 0 })
            config.ShortcutWheelTitles = source.ShortcutWheelTitles
                .Where(title => ShortcutWheel.IsBlockKey(title.Key))
                .ToDictionary(title => title.Key, title => title.Value ?? "");
        if (source.AppSpecificShortcutWheelTitles != null)
        {
            config.AppSpecificShortcutWheelTitles.Clear();
            foreach (var (app, titles) in source.AppSpecificShortcutWheelTitles)
                if (titles != null)
                    config.AppSpecificShortcutWheelTitles[app] = titles
                        .Where(title => ShortcutWheel.IsBlockKey(title.Key))
                        .ToDictionary(title => title.Key, title => title.Value ?? "");
        }
        if (source.AppSpecificShortcutWheel != null)
        {
            config.AppSpecificShortcutWheel.Clear();
            foreach (var (app, cells) in source.AppSpecificShortcutWheel)
                if (cells != null)
                    config.AppSpecificShortcutWheel[app] = cells
                        .Where(cell => ShortcutWheel.IsKey(cell.Key) && cell.Value != null)
                        .ToDictionary(cell => cell.Key, cell => cell.Value);
        }
        config.ShowStickGestureOverlay = source.ShowStickGestureOverlay;
        config.ShowStatusToast = source.ShowStatusToast;
        config.ShowCursorJumpRing = source.ShowCursorJumpRing;
        config.GestureStartThreshold = source.GestureStartThreshold;
        config.GestureReleaseThreshold = source.GestureReleaseThreshold;
        config.GestureReversalDwellMs = source.GestureReversalDwellMs;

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

    /// <summary>Applies the non-negotiable controller-mapping rules to loaded settings.</summary>
    internal static bool MigrateAndEnforceMappingInvariants(int sourceVersion, AppConfig config)
    {
        string before = JsonSerializer.Serialize(config);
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
        MappingPolicy.Enforce(config);
        config.ConfigurationVersion = 2;
        return !string.Equals(before, JsonSerializer.Serialize(config), StringComparison.Ordinal);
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
}
