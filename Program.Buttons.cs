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
        // DPad debounce (filters transient diagonals — see DpadDebouncer / ProcessButtons).
        private static readonly DpadDebouncer _dpadDebouncer = new();
        // Track modifier VKs held by Layer 2 combos so they stay down until LB is released
        private static readonly HashSet<ushort> _layer2HeldModifiers = new();
        private static readonly HashSet<string> _layer2Eligible = new()
        {
            "A", "B", "X", "Y", "RB", "Start",
            "DPadUp", "DPadDown", "DPadLeft", "DPadRight",
            "DPadLeftUp", "DPadLeftDown", "DPadRightUp", "DPadRightDown"
        };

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
                                        // Smooth scrolling runs on its own clock (TickSmoothScroll);
                                        // only the legacy notch-per-repeat mode uses the repeat timer.
                                        (TryGetScrollDirection(effectiveMapping.Action, out _, out _) && !IsSmoothScrollActive());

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
                bool wasLocked = _dragLock.Locked;
                uint flags = _dragLock.LeftButton(isPressed);
                if (flags != 0) InputSimulator.SendMouseButton(flags);
                if (wasLocked && !_dragLock.Locked) AnnounceDragLock(false);
            }
            else if (mapping.Action.Equals(DragLock.ActionName, StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed)
                {
                    uint flags = _dragLock.Toggle();
                    if (flags != 0) InputSimulator.SendMouseButton(flags);
                    AnnounceDragLock(_dragLock.Locked);
                }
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
            else if (TryGetScrollDirection(mapping.Action, out int scrollX, out int scrollY))
            {
                if (!isPressed)
                {
                    // Always forwarded, even if the mode changed since the press, so
                    // a smooth scroll can never be left running.
                    _smoothScroller.Release(scrollX, scrollY);
                }
                else if (IsSmoothScrollActive())
                {
                    _smoothScroller.Press(scrollX, scrollY, Environment.TickCount64, _config.SmoothScrollStep);
                }
                else
                {
                    // Legacy: one full notch per press / repeat.
                    if (scrollY != 0) InputSimulator.SendMouseScroll(scrollY * SmoothScroller.Notch);
                    if (scrollX != 0) InputSimulator.SendMouseScrollH(scrollX * SmoothScroller.Notch);
                }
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
            else if (mapping.Action.Equals(KeyOverview.ActionName, StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed) ToggleKeyOverview();
            }
            else if (CursorJump.IsCursorJump(mapping.Action))
            {
                if (isPressed) JumpCursor(mapping.Action);
            }
            else if (mapping.Action.Equals(TextTyping.ActionName, StringComparison.OrdinalIgnoreCase))
            {
                if (isPressed && !string.IsNullOrEmpty(mapping.Text))
                {
                    // Text content is never logged: it may be personal.
                    Log($"[TypeText] Typing {mapping.Text.Length} characters.");
                    InputSimulator.TypeText(mapping.Text);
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
            _smoothScroller.Stop();
            if (_dragLock.Release() is var dragUp && dragUp != 0)
            {
                InputSimulator.SendMouseButton(dragUp);
                AnnounceDragLock(false);
            }
        }

        // ── Drag lock ───────────────────────────────────────────────────────
        private static readonly DragLock _dragLock = new();

        private static void AnnounceDragLock(bool locked)
        {
            Log($"[DragLock] {(locked ? "Locked: left button held" : "Released")}");
            if (_config.ShowStatusToast) ShowToast(DragLockToast(locked));
        }

        internal static StatusToastMessage DragLockToast(bool locked) => locked
            ? new(ToastKind.Active, "拖曳鎖定", "左鍵已按住 · 按一下 RB 放開")
            : new(ToastKind.Paused, "拖曳結束", "左鍵已放開");

        // ── Smooth scrolling ────────────────────────────────────────────────
        private static readonly SmoothScroller _smoothScroller = new();

        /// <summary>Wheel direction of a MouseScroll* action: up and right are positive.</summary>
        internal static bool TryGetScrollDirection(string action, out int dirX, out int dirY)
        {
            dirX = 0; dirY = 0;
            if (action.Equals("MouseScrollUp", StringComparison.OrdinalIgnoreCase)) dirY = 1;
            else if (action.Equals("MouseScrollDown", StringComparison.OrdinalIgnoreCase)) dirY = -1;
            else if (action.Equals("MouseScrollRight", StringComparison.OrdinalIgnoreCase)) dirX = 1;
            else if (action.Equals("MouseScrollLeft", StringComparison.OrdinalIgnoreCase)) dirX = -1;
            else return false;
            return true;
        }

        /// <summary>Smooth scrolling is on and the focused program is not excluded from it.</summary>
        private static bool IsSmoothScrollActive()
        {
            if (!_config.EnableSmoothScroll) return false;
            var excluded = _config.SmoothScrollExcludedProcesses;
            if (excluded == null || excluded.Count == 0) return true;
            foreach (var key in GetScopeKeys(GetActiveProcessName()))
                foreach (var name in excluded)
                    if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase)) return false;
            return true;
        }

        /// <summary>Send whatever the smooth scroller has due. Called once per poll iteration.</summary>
        private static void TickSmoothScroll()
        {
            if (!_smoothScroller.IsActive) return;
            // LT speeds scrolling up the same way it speeds up key repeat.
            double ltBoost = 1.0 / Math.Max(0.01, GetLtFrequencyScale(_config.RepeatIntervalMs));
            var (dx, dy) = _smoothScroller.Tick(Environment.TickCount64, _config.SmoothScrollStep,
                _config.SmoothScrollStartSpeed, _config.SmoothScrollMaxSpeed, _config.SmoothScrollAccelMs, ltBoost);
            if (dy != 0) InputSimulator.SendMouseScroll(dy);
            if (dx != 0) InputSimulator.SendMouseScrollH(dx);
        }
    }
}
