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
        internal static List<string> GetScopeKeys(string activeProcess) =>
            MappingResolver.ScopeKeys(_config, activeProcess);

        private static ButtonAction? GetActiveMapping(string btnName) =>
            new MappingResolver(_config, GetActiveProcessName())
                .Button(btnName, _layer2Active && !_customKeyboardOverlayVisible).action;

        internal static void ProcessButtons(ushort wButtons, byte lt, byte rt, short thumbLX = 0, short thumbLY = 0)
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

            byte light = _config.TriggerLightThreshold;
            bool rtDown = rt >= light;

            // The letter wheel takes Y/X/B/A, RB and RT while it is engaged,
            // and keeps any of them that is still held afterwards away from
            // the ordinary mappings until it is released.
            if (_letterWheelEngaged && LetterWheelAvailable) HandleLetterWheelButtons(wButtons, rtDown);
            if (_shortcutWheelEngaged && ShortcutWheelAvailable) HandleShortcutWheelRb(wButtons);
            _lwLatched &= wButtons;
            if (!rtDown) _lwRtLatched = false;

            // --- Non-DPad buttons ---
            foreach (var kvp in XInputButtons)
            {
                string btnName = kvp.Key;
                if (btnName.StartsWith("DPad")) continue; // handled separately below
                if ((kvp.Value & _lwLatched) != 0) continue;

                bool isPressed = (wButtons & kvp.Value) != 0;

                // Skip Start and Back mappings if they are held together for the toggle
                if (_config.EnableStartBackToggle && (btnName == "Start" || btnName == "Back"))
                {
                    if ((wButtons & 0x0010) != 0 && (wButtons & 0x0020) != 0)
                        continue;
                }

                ProcessButtonState(btnName, isPressed);
            }

            ProcessDpadOrWheel(wButtons, Environment.TickCount64);

            // Only LT has a second zone. ZL uses hold time on digital controllers.
            ProcessButtonState("LT_Hard", _ltTrigger.IsHard(lt, light, _config.TriggerHardThreshold,
                _config.TriggerDigitalHardDwellMs, Environment.TickCount64));
            ProcessButtonState("LT", lt >= light);
            // AGENTS.md §3: RT is the right mouse button, except while the letter wheel has it.
            if (!_lwRtLatched) ProcessButtonState("RT", rtDown);

            LogTriggerValue("LT", lt);
            LogTriggerValue("RT", rt);
        }

        internal static void ProcessDpad(ushort buttons, long now)
        {
            ushort dpadCommitted = Buttons.UpdateDpad(buttons, now, _config.DpadDebounceMs);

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
            bool leftOut = Math.Abs((int)lx) > dz || Math.Abs((int)ly) > dz;
            bool rightOut = Math.Abs((int)rx) > dz || Math.Abs((int)ry) > dz;
            bool stickGesture = (_config.EnableStickGestures && (leftOut || rightOut)) ||
                                (_config.EnableLetterWheel && leftOut) ||
                                (_config.EnableShortcutWheel && rightOut);
            if (!stickGesture && nowMs - _lbPressTickMs < 300) return;

            ActivateLayer2(stickGesture ? "LB + Stick -> activating Layer 2 immediately"
                : "LB Hold 300ms -> activating Layer 2");
        }

        private static void ActivateLayer2(string reason)
        {
            _layer2Active = true;
            Log($"[Buttons] {reason}");
            ShowL2HintOverlay();
        }

        internal static void ProcessButtonState(string btnName, bool isPressed,
            Func<bool>? oskVisible = null, Action<string>? switchMethod = null)
        {
            if (!Buttons.SetDown(btnName, isPressed)) return;

            // ── OSK-only RT special case (AGENTS.md §3 exception) ──
            // While the on-screen keyboard is visible, RT cycles the input method
            // (Win+Space) instead of acting as a mouse right-click. The OSK eats
            // generic hotkeys sent via SendInput, so we have to fire the
            // activation on this thread before synthesising the key combo. This
            // only fires on the rising edge of the trigger.
            if (btnName == "RT" && isPressed && _config.EnableOskRtSwitchInputMethod &&
                (oskVisible ?? IsTouchKeyboardVisible)())
            {
                Log($"[OskRt] RT pressed while OSK visible -> switching input method");
                (switchMethod ?? SwitchInputMethod)("RT");
                return;
            }

            if (btnName == "LB")
            {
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
                    Buttons.EndLayer2();
                    Output.ReleaseLayer2();
                    HideL2HintOverlay();
                    CancelStickGestures();
                    HideStickGestureOverlay();
                    ResetLetterWheel();
                    ResetShortcutWheel();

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

            if (isPressed)
            {
                if (btnName != "LB" && _lbPressStart != DateTime.MinValue)
                {
                    _lbComboTriggered = true;
                    // A button pressed while LB is held is a Layer 2 chord even
                    // inside the 300 ms hold window; waiting for the hold sent the
                    // Layer 1 action when the second button followed LB quickly.
                    if (!_layer2Active && _mappingActive && _config.EnableButtonMappings)
                        ActivateLayer2($"LB + {btnName} -> activating Layer 2 immediately");
                }
                var mapping = GetActiveMapping(btnName);
                if (mapping != null)
                {
                    if (Output.TaskSwitcherOpen && (btnName.StartsWith("DPad") || btnName.StartsWith("LStick")))
                        return;
                    var press = Buttons.Press(btnName, mapping, _layer2Active, Environment.TickCount64);
                    var effectiveMapping = press.Mapping;
                    Log($"[Buttons] Press: {btnName} → {effectiveMapping.Action} ({effectiveMapping.Label}) [Process: {GetActiveProcessName()}]");
                    ExecutePress(press, true);

                    // Handle repeating trigger (KeyPress with Turbo, or MouseScroll actions)
                    bool isRepeatable = (effectiveMapping.Action.Equals("KeyPress", StringComparison.OrdinalIgnoreCase) && effectiveMapping.Turbo) ||
                                        (effectiveMapping.Action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase) && effectiveMapping.Turbo) ||
                                        // Smooth scrolling runs on its own clock (TickSmoothScroll);
                                        // only the legacy notch-per-repeat mode uses the repeat timer.
                                        (TryGetScrollDirection(effectiveMapping.Action, out _, out _) && !IsSmoothScrollActive());

                    if (isRepeatable) Buttons.StartRepeat(btnName, Environment.TickCount64);
                }
            }
            else if (Buttons.Release(btnName, Environment.TickCount64, out var released))
            {
                Log($"[Buttons] Release: {btnName} → {released.Mapping.Action} ({released.Mapping.Label})");
                ExecutePress(released, false);
            }
        }

        internal static ushort ProcessGameModeCombos(ushort wButtons) =>
            Buttons.UpdateGame(_config.GameModeMappings, wButtons, _layer2Active, ExecutePress);

        private static void ExecuteButtonAction(ButtonAction mapping, bool isPressed) =>
            ExecutePress(new ButtonPress(mapping, _layer2Active), isPressed);

        private static void ExecutePress(ButtonPress press, bool isPressed)
        {
            var mapping = press.Mapping;
            if (Output.TrySend(press, isPressed)) return;
            if (TryGetScrollDirection(mapping.Action, out int scrollX, out int scrollY))
            {
                Output.Scroll(scrollX, scrollY, isPressed, isPressed && IsSmoothScrollActive(),
                    Environment.TickCount64, _config.SmoothScrollStep);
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

        internal static void ReleaseAllButtons() => ResetButtons(includeGame: true);

        internal static void ReleaseMappedButtons() => ResetButtons(includeGame: false);

        private static void ResetButtons(bool includeGame)
        {
            Output.CancelPending();
            bool hadLayer2 = _layer2Active || _lbPressStart != DateTime.MinValue;
            _lbPressStart = DateTime.MinValue;
            _lbPressTickMs = 0;
            _layer2Active = false;
            Output.ReleaseLayer2();
            ResetLetterWheel();
                    ResetShortcutWheel();
            if (hadLayer2)
            {
                HideL2HintOverlay();
                CancelStickGestures();
                HideStickGestureOverlay();
            }
            Buttons.Reset(ExecutePress, includeGame);
            Output.Reset(includeGame);
        }

        private static void AnnounceDragLock(bool locked)
        {
            Log($"[DragLock] {(locked ? "Locked: left button held" : "Released")}");
            if (_config.ShowStatusToast) ShowToast(DragLockToast(locked));
        }

        internal static StatusToastMessage DragLockToast(bool locked) => locked
            ? new(ToastKind.Active, "拖曳鎖定", "左鍵已按住 · 按一下 RB 放開")
            : new(ToastKind.Paused, "拖曳結束", "左鍵已放開");

        // ── Smooth scrolling ────────────────────────────────────────────────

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
            if (!Output.IsScrolling) return;
            // LT speeds scrolling up the same way it speeds up key repeat.
            double ltBoost = 1.0 / Math.Max(0.01, GetLtFrequencyScale(_config.RepeatIntervalMs));
            Output.TickScroll(Environment.TickCount64, _config, ltBoost);
        }
    }
}
