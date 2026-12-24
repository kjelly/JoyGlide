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
        private static readonly StatusToastTracker _statusToastTracker = new();
        private static StatusToastOverlay? _statusToastOverlay;

        /// <summary>
        /// Show a short on-screen note when mapping pauses, resumes or drops to
        /// pointer-only. Called every poll with the state UpdateMappingStatus just stored.
        /// </summary>
        private static void UpdateStatusToast(string activeProcess, long nowMs)
        {
            var key = new StatusToastKey(StatusToast.KindOf(_mappingActive, _pointerOnly), _manualSuspend);
            if (!_statusToastTracker.Update(key, nowMs)) return;
            if (!_config.ShowStatusToast) return;

            ShowToast(StatusToast.Describe(key, activeProcess, _config.EnableStartBackToggle));
        }

        private static void ShowToast(StatusToastMessage message)
        {
            _uiSyncContext?.Post(_ =>
            {
                try
                {
                    IntPtr foreground = GetForegroundWindow();
                    var screen = (foreground != IntPtr.Zero ? Screen.FromHandle(foreground) : Screen.PrimaryScreen)
                                 ?? Screen.PrimaryScreen;
                    if (screen == null) return;
                    if (_statusToastOverlay == null || _statusToastOverlay.IsDisposed)
                        _statusToastOverlay = new StatusToastOverlay();
                    _statusToastOverlay.ShowMessage(message, screen.Bounds);
                }
                catch (Exception ex)
                {
                    Log($"[UI] Error showing status toast: {ex.Message}");
                }
            }, null);
        }

        private static CursorJumpRingOverlay? _cursorJumpRingOverlay;

        /// <summary>Play the "here is the pointer" ring around a cursor-jump target.</summary>
        private static void ShowCursorJumpRing(Point cursor)
        {
            _uiSyncContext?.Post(_ =>
            {
                try
                {
                    if (_cursorJumpRingOverlay == null || _cursorJumpRingOverlay.IsDisposed)
                        _cursorJumpRingOverlay = new CursorJumpRingOverlay();
                    _cursorJumpRingOverlay.Play(cursor);
                }
                catch (Exception ex)
                {
                    Log($"[UI] Error showing cursor jump ring: {ex.Message}");
                }
            }, null);
        }

        private static KeyOverviewOverlay? _keyOverviewOverlay;

        /// <summary>
        /// Show the cheat sheet of every mapping in effect for the focused
        /// program, or close it if it is already up.
        /// </summary>
        /// <summary>The last program in front that was not the shell or JoyGlide itself.</summary>
        private static volatile string _lastUserProcess = "";

        /// <summary>
        /// Tray menu entry: the tray menu itself has focus at this point, so
        /// describe the program the user was in before opening it.
        /// </summary>
        internal static void ToggleKeyOverviewFromTray() => ToggleKeyOverview(_lastUserProcess);

        private static void ToggleKeyOverview(string? forProcess = null)
        {
            string process = forProcess ?? GetActiveProcessName().ToLowerInvariant();
            _uiSyncContext?.Post(_ =>
            {
                try
                {
                    if (_keyOverviewOverlay != null)
                    {
                        _keyOverviewOverlay.Close();
                        return;
                    }
                    IntPtr foreground = GetForegroundWindow();
                    var screen = (foreground != IntPtr.Zero ? Screen.FromHandle(foreground) : Screen.PrimaryScreen)
                                 ?? Screen.PrimaryScreen;
                    if (screen == null) return;

                    var overlay = new KeyOverviewOverlay(KeyOverview.Build(_config, process), process, screen.Bounds);
                    overlay.FormClosed += (_, _) =>
                    {
                        if (ReferenceEquals(_keyOverviewOverlay, overlay)) _keyOverviewOverlay = null;
                        overlay.Dispose();
                    };
                    _keyOverviewOverlay = overlay;
                    overlay.Show();
                }
                catch (Exception ex)
                {
                    Log($"[UI] Error showing key overview: {ex.Message}");
                }
            }, null);
        }

        /// <summary>Close the cheat sheet once focus has moved to another program: its content is stale.</summary>
        private static void HideKeyOverviewIfStale(string activeProcess)
        {
            // Passing through the taskbar or the tray menu is not a change of program.
            if (_keyOverviewOverlay == null || KeyOverview.IsShellProcess(activeProcess)) return;
            _uiSyncContext?.Post(_ =>
            {
                var overlay = _keyOverviewOverlay;
                if (overlay != null && !overlay.Process.Equals(activeProcess, StringComparison.OrdinalIgnoreCase))
                    overlay.Close();
            }, null);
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
                _uiSyncContext?.Post(_ => _quickActionOverlay?.Back(), null);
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
    }
}
