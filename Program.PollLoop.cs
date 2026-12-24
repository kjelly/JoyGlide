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
    // The steps of one PollControllerLoop iteration (Program.cs), in the order
    // the loop runs them.
    partial class Program
    {
        /// <summary>
        /// Timers and background work that persist across iterations of one run
        /// of the polling loop. A new instance is made each time the loop starts,
        /// including when the watchdog restarts it.
        /// </summary>
        private sealed class PollLoopState
        {
            public DateTime LastGHelperCheck = DateTime.MinValue;
            public DateTime LastBatteryCheck = DateTime.MinValue;
            public bool LastLowBatteryNotified;
            public long LastConfigFlushTickMs;
            public long LastLearnedFlushTickMs;
            public long LastConfigCheckTickMs = Environment.TickCount64 - ConfigFlushIntervalMs;
            public System.Threading.Tasks.Task<List<(Guid Guid, string Name)>>? DInputScan;
        }

        /// <summary>Reload config.json or the learned-config file when either was edited outside the program.</summary>
        private static void CheckExternalConfigEdits(PollLoopState loop, long pollTickMs)
        {
            if (pollTickMs - loop.LastConfigCheckTickMs >= ConfigFlushIntervalMs)
            {
                loop.LastConfigCheckTickMs = pollTickMs;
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
        }

        /// <summary>Slow periodic work: G-Helper mode (every 200 ms) and controller battery (every 30 s).</summary>
        private static void PollPeriodicStatus(PollLoopState loop)
        {
            // 2. Poll GHelper mode and state (every 200ms)
            PollHeartbeat.Progress(Environment.TickCount64, "GHelper/battery");
            if ((DateTime.UtcNow - loop.LastGHelperCheck).TotalMilliseconds >= 200)
            {
                UpdateGHelperStatus();
                loop.LastGHelperCheck = DateTime.UtcNow;
            }

            // 2b. Poll battery status (every 30 seconds)
            if ((DateTime.UtcNow - loop.LastBatteryCheck).TotalSeconds >= 30)
            {
                loop.LastBatteryCheck = DateTime.UtcNow;
                var battery = GetCurrentBatteryStatus();
                if (battery.Connected)
                {
                    if (battery.Percentage > 0 && battery.Percentage <= 20 && !battery.IsCharging)
                    {
                        if (!loop.LastLowBatteryNotified)
                        {
                            loop.LastLowBatteryNotified = true;
                            _uiSyncContext?.Post(o => _trayContext?.ShowLowBatteryNotification(battery.DeviceName, battery.LevelText, battery.Percentage), null);
                        }
                    }
                    else
                    {
                        loop.LastLowBatteryNotified = false;
                    }
                }
                else
                {
                    loop.LastLowBatteryNotified = false;
                }
                _uiSyncContext?.Post(o => _trayContext?.UpdateTrayUI(), null);
            }
        }

        /// <summary>Read every enabled XInput slot and merge the connected ones into <paramref name="state"/>.</summary>
        private static void ReadXInputControllers(long pollTickMs, ref XInputNative.XINPUT_STATE state, ref bool connected)
        {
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
        }

        /// <summary>Start a background DirectInput device scan every 5 s and apply a finished one: drop removed devices, open new ones.</summary>
        private static void RefreshDInputDevices(PollLoopState loop, bool xinputConnected)
        {
            // --- Read from DInput controllers ---
            if (loop.DInputScan == null && (DateTime.UtcNow - _lastDInputScanTime).TotalSeconds >= 5)
            {
                _lastDInputScanTime = DateTime.UtcNow;
                // Driver enumeration can stall during USB reconnect/resume.
                // Keep polling existing controllers while it runs.
                loop.DInputScan = System.Threading.Tasks.Task.Run(DInputDevice.EnumerateDevices);
            }
            if (loop.DInputScan?.IsCompleted == true)
            {
                var completedScan = loop.DInputScan;
                loop.DInputScan = null;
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
        }

        /// <summary>Read every open DirectInput device, normalise its sticks and merge it into <paramref name="state"/>.</summary>
        private static void ReadDInputControllers(bool xinputConnected, ref XInputNative.XINPUT_STATE state, ref bool connected, ref bool allyViaDInput)
        {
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
        }

        /// <summary>Merge the natively read Switch Pro controller, if one is connected and enabled.</summary>
        private static void ReadSwitchProController(ref XInputNative.XINPUT_STATE state, ref bool connected)
        {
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
        }

        /// <summary>Log one line when the live input source changes, and capture diagnostics off the poll thread.</summary>
        private static void LogInputSourceChange(bool allyRaw, bool xinputConnected, bool allyViaDInput, bool connected)
        {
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
        }

        /// <summary>Start+Back held for 800 ms pauses or resumes mapping.</summary>
        private static void HandleStartBackToggle(in XInputNative.XINPUT_STATE state, bool connected, bool nativeXbox, long pollTickMs)
        {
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
        }

        /// <summary>With ControlHardwareMode on, switch the ROG Ally to Gamepad mode while the on-screen keyboard or a Gamepad-profile program is in front.</summary>
        private static void UpdateHardwareModeOverride(string activeProcess, bool isOskVisible, bool nativeXbox)
        {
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
        }

        /// <summary>Full mapping for one tick: Layer 2, sticks, gyro, buttons, key repeat and smooth scrolling.</summary>
        private static void ProcessFullMapping(in XInputNative.XINPUT_STATE state, ushort gameModeConsumedButtons)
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

                ProcessButtonRepeat();

                TickSmoothScroll();
            }
            else
            {
                ReleaseAllButtons();
            }
        }

        /// <summary>Auto-repeat for the held button: an initial delay, then a steady interval, both scaled by LT.</summary>
        private static void ProcessButtonRepeat()
        {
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

        /// <summary>While mapping is suspended, a button bound to ShowQuickActions can still open the menu on the desktop.</summary>
        private static void HandleAlwaysOnQuickActions(in XInputNative.XINPUT_STATE state, bool connected, bool nativeXbox, bool xbox)
        {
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
        }

        /// <summary>Write pending config and learned-config changes at a fixed cadence, off the input hot path.</summary>
        private static void FlushPendingSaves(PollLoopState loop)
        {
            // Coalesced config flush: drain any pending SaveConfiguration() marks
            // at a fixed cadence (ConfigFlushIntervalMs).  Doing it here on the
            // polling thread keeps the writes off the input hot path and lets
            // us collapse bursts of changes (calibrator learning, mapping edits)
            // into a single atomic write per tick.
            long nowMs = Environment.TickCount64;
            if (_configDirty && nowMs - loop.LastConfigFlushTickMs >= ConfigFlushIntervalMs)
            {
                FlushPendingConfigSave();
                loop.LastConfigFlushTickMs = nowMs;
            }

            // Parallel flush for the learned-config file.  Independent dirty
            // flag, independent cadence (currently the same 250 ms).  The two
            // files are never written by the same flush helper, so a calibrator
            // event can never accidentally rewrite the user-edited config.json.
            if (_learnedDirty && nowMs - loop.LastLearnedFlushTickMs >= LearnedFlushIntervalMs)
            {
                FlushPendingLearnedSave();
                loop.LastLearnedFlushTickMs = nowMs;
            }
        }
    }
}
