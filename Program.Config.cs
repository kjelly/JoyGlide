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

        private static AppConfig CreateDefaultConfiguration()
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


        internal const string DefaultConfigResourceName = "JoyGlide.DefaultConfig.json";

        /// <summary>
        /// The repo's config.json as embedded at build time: the full default
        /// setup (Layer 2, stick gestures, process groups, quick actions), as
        /// opposed to the bare fallback in CreateDefaultConfiguration.
        /// </summary>
        internal static string? ReadEmbeddedDefaultConfig()
        {
            using var stream = typeof(Program).Assembly.GetManifestResourceStream(DefaultConfigResourceName);
            if (stream == null) return null;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        /// <summary>
        /// Write the embedded default config to <paramref name="path"/> if nothing
        /// is there yet. Never overwrites an existing file.
        /// </summary>
        internal static bool SeedDefaultConfig(string path)
        {
            if (File.Exists(path)) return false;
            string? json = ReadEmbeddedDefaultConfig();
            if (string.IsNullOrWhiteSpace(json)) return false;
            using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                writer.Write(json);
            return true;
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
                    else if (SeedDefaultConfig(ConfigFilePath))
                    {
                        Log($"[Config] First run: wrote the default configuration to \"{ConfigFilePath}\"");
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
    }
}
