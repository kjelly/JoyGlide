using System;

namespace JoyGlide
{
    partial class Program
    {
        // ── Shortcut wheel (hold LB, push the right stick, press the D-pad) ──
        // Until the right stick is pushed, a held LB is plain Layer 2. Once it
        // is, the D-pad belongs to the wheel until LB is released, so a press
        // made as the stick springs back never reaches a Layer 2 D-pad
        // shortcut such as Alt+Tab. Holding RB shows the second page; RB may be
        // repurposed on Layer 2 (AGENTS.md §2), RT may not.
        internal static ShortcutWheelOverlay? _shortcutWheelOverlay;
        internal static volatile bool _shortcutWheelEngaged;

        private static int _swSector = -1;
        private static bool _swDpadTaken;
        private static ushort _swPrevDpad;
        // D-pad still held from a wheel session: kept away from the ordinary
        // mappings until it is physically released.
        private static bool _swDpadLatched;
        private static bool _swRbTaken;
        private static bool _swPage;
        private static string[] _swLabels = Array.Empty<string>();

        private static readonly (string Name, ushort Mask)[] DpadMappings =
        {
            ("DPadUp", 0x1), ("DPadDown", 0x2), ("DPadLeft", 0x4), ("DPadRight", 0x8),
            ("DPadLeftUp", 0x5), ("DPadRightUp", 0x9), ("DPadLeftDown", 0x6), ("DPadRightDown", 0xA),
        };

        private static bool ShortcutWheelAvailable => _layer2Active && _config.EnableShortcutWheel;

        /// <summary>Track the right stick for the wheel. Called every poll while LB is held.</summary>
        internal static void UpdateShortcutWheel(short rx, short ry)
        {
            var stick = StickReading.Circular(rx, ry,
                _learned.RStickDriftOffsetX, _learned.RStickDriftOffsetY, _config.Deadzone);
            int sector = LetterWheel.Sector(_swSector, stick.AngleDegrees, stick.Magnitude, _config.Deadzone);

            // One wheel at a time: whichever stick moves first keeps the screen.
            if (sector >= 0 && !_shortcutWheelEngaged && !_letterWheelEngaged)
            {
                _shortcutWheelEngaged = true;
                _swDpadTaken = false;
                _swRbTaken = false;
                _swPage = false;
                _swLabels = ShortcutWheelLabels();
                Log("[ShortcutWheel] Engaged");
                HideL2HintOverlay();
                ShowShortcutWheelOverlay();
            }
            if (sector == _swSector) return;

            _swSector = sector;
            if (!_shortcutWheelEngaged) return;
            if (sector >= 0 && _config.HapticSectorChange) TriggerHapticRumble(15000, 15000, 25);
            PushShortcutWheelState(-1);
        }

        /// <summary>
        /// What the overlay shows for the foreground program: per page, eight
        /// sectors then the centre, each as four cell labels and the block's title.
        /// </summary>
        private static string[] ShortcutWheelLabels()
        {
            var resolver = new MappingResolver(_config, GetActiveProcessName());
            return ShortcutWheelLabels(resolver);
        }

        internal static string[] ShortcutWheelLabels(MappingResolver resolver)
        {
            int perPage = (ShortcutWheel.Sectors.Length + 1) * ShortcutWheel.Slots;
            var labels = new string[perPage * ShortcutWheel.PageCount];
            for (int page = 0; page < ShortcutWheel.PageCount; page++)
                for (int s = 0; s <= ShortcutWheel.Sectors.Length; s++)
                {
                    int sector = s < ShortcutWheel.Sectors.Length ? s : -1;
                    int block = page * perPage + s * ShortcutWheel.Slots;
                    for (int p = 0; p < ShortcutWheel.PadCount; p++)
                        labels[block + p] = ShortcutWheel.ShortLabel(resolver.Wheel(sector, p, page == 1).action);
                    labels[block + ShortcutWheel.PadCount] = resolver.WheelTitle(sector, page == 1);
                }
            return labels;
        }

        /// <summary>RB while the wheel is engaged: held, it shows the second page.</summary>
        private static void HandleShortcutWheelRb(ushort wButtons)
        {
            if (!_swRbTaken)
            {
                _swRbTaken = true;
                ReleaseForWheel("RB");
            }
            bool rb = (wButtons & WheelRbMask) != 0;
            // Kept away from the ordinary RB mapping until it is released.
            if (rb) _lwLatched |= WheelRbMask;
            if (rb == _swPage) return;
            _swPage = rb;
            PushShortcutWheelState(-1);
        }

        /// <summary>The D-pad while the wheel is engaged: one press runs one shortcut.</summary>
        private static void HandleShortcutWheelDpad(ushort wButtons, long now)
        {
            ushort dpad = Buttons.UpdateDpad(wButtons, now, _config.DpadDebounceMs);
            if (!_swDpadTaken)
            {
                // Let go of whatever the D-pad was doing in Layer 2, and do
                // not run a shortcut with a direction that was already held.
                _swDpadTaken = true;
                _swPrevDpad = 0;
                foreach (var (name, mask) in DpadMappings)
                    if (ReleaseForWheel(name)) _swPrevDpad |= mask;
            }

            _swDpadLatched = dpad != 0;
            bool pressed = (dpad & ~_swPrevDpad) != 0;
            _swPrevDpad = dpad;
            if (!pressed) return;

            // A diagonal is two directions at once: too ambiguous to act on.
            int pad = ShortcutWheel.Pad(dpad);
            if (pad < 0) return;

            var action = new MappingResolver(_config, GetActiveProcessName()).Wheel(_swSector, pad, _swPage).action;
            string key = ShortcutWheel.Key(_swSector, pad, _swPage);
            if (action == null || action.Action.Equals("None", StringComparison.OrdinalIgnoreCase))
            {
                Log($"[ShortcutWheel] {key} has no shortcut");
                return;
            }

            ParseButtonAction(action);
            // A combo leaves its modifiers down until LB is released, for the
            // task and tab switchers. A plain key that follows must not
            // inherit them: Ctrl+W then F5 is F5, not Ctrl+F5.
            if (!action.Action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase)) Output.ReleaseLayer2();
            if (_config.HapticGestureCommit) TriggerHapticRumble(45000, 45000, 80);
            ExecuteButtonAction(action, true);
            ExecuteButtonAction(action, false);
            Log($"[ShortcutWheel] {key} -> {action.Action} ({action.Label})");
            PushShortcutWheelState(pad);
        }

        /// <summary>
        /// The D-pad for this poll: the wheel while it is engaged, nothing
        /// while a direction from a wheel session is still held, otherwise the
        /// ordinary mappings.
        /// </summary>
        private static void ProcessDpadOrWheel(ushort wButtons, long now)
        {
            if (_shortcutWheelEngaged && ShortcutWheelAvailable)
            {
                HandleShortcutWheelDpad(wButtons, now);
                return;
            }
            if (_swDpadLatched)
            {
                // Keep the debouncer in step so the release is seen.
                if (Buttons.UpdateDpad(wButtons, now, _config.DpadDebounceMs) == 0 && (wButtons & 0x000F) == 0)
                    _swDpadLatched = false;
                return;
            }
            ProcessDpad(wButtons, now);
        }

        /// <summary>Leave the wheel (LB released, mapping reset). A held D-pad stays latched until released.</summary>
        private static void ResetShortcutWheel()
        {
            bool wasEngaged = _shortcutWheelEngaged;
            _shortcutWheelEngaged = false;
            _swDpadTaken = false;
            _swRbTaken = false;
            _swPage = false;
            _swSector = -1;
            _swPrevDpad = 0;
            if (!wasEngaged) return;
            Log("[ShortcutWheel] Released");
            HideShortcutWheelOverlay();
        }

        private static void ShowShortcutWheelOverlay()
        {
            string[] labels = _swLabels;
            _uiSyncContext?.Post(_ =>
            {
                try
                {
                    if (!_shortcutWheelEngaged || _shortcutWheelOverlay != null) return;
                    _shortcutWheelOverlay = new ShortcutWheelOverlay(labels);
                    _shortcutWheelOverlay.SetState(_swSector, -1, _swPage);
                    _shortcutWheelOverlay.Show();
                }
                catch (Exception ex) { Log($"[ShortcutWheel] Error showing overlay: {ex.Message}"); }
            }, null);
        }

        private static void HideShortcutWheelOverlay()
        {
            _uiSyncContext?.Post(_ =>
            {
                try
                {
                    _shortcutWheelOverlay?.Close();
                    _shortcutWheelOverlay?.Dispose();
                    _shortcutWheelOverlay = null;
                }
                catch (Exception ex) { Log($"[ShortcutWheel] Error hiding overlay: {ex.Message}"); }
            }, null);
        }

        /// <param name="firedPad">The cell that just ran, to flash it; -1 for a plain move.</param>
        private static void PushShortcutWheelState(int firedPad)
        {
            int sector = _swSector;
            bool page = _swPage;
            _uiSyncContext?.Post(_ =>
            {
                try { _shortcutWheelOverlay?.SetState(sector, firedPad, page); }
                catch (Exception ex) { Log($"[ShortcutWheel] Error updating overlay: {ex.Message}"); }
            }, null);
        }
    }
}
