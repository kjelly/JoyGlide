using System;

namespace JoyGlide
{
    partial class Program
    {
        // ── Letter wheel (hold LB, push the left stick, type with Y/X/B/A) ───
        // Until the left stick is pushed, a held LB is plain Layer 2. Once it
        // is, the wheel owns Y/X/B/A, RB (digits and symbols) and RT (capitals)
        // until LB is released, so a face button pressed as the stick springs
        // back never falls through to a Layer 2 shortcut such as Alt+F4.
        internal static LetterWheelOverlay? _letterWheelOverlay;
        internal static volatile bool _letterWheelEngaged;

        private const ushort WheelFaceMask = 0xF000;            // A, B, X, Y
        private const ushort WheelRbMask = 0x0200;
        private const ushort WheelButtonMask = WheelFaceMask | WheelRbMask;
        private const int WheelRepeatDelayMs = 400;
        private const int WheelRepeatIntervalMs = 60;

        private static readonly (ushort Mask, string Name, WheelButton Button)[] WheelFaceButtons =
        {
            (0x8000, "Y", WheelButton.Y), (0x4000, "X", WheelButton.X),
            (0x2000, "B", WheelButton.B), (0x1000, "A", WheelButton.A),
        };

        private static int _lwSector = -1;
        private static WheelPage _lwPage = WheelPage.Letters;
        private static bool _lwButtonsTaken;
        private static ushort _lwPrevButtons;
        // Wheel buttons still held from a wheel session: kept away from the
        // ordinary mappings until they are physically released.
        private static ushort _lwLatched;
        // RT is the right mouse button everywhere else (AGENTS.md §3); the wheel
        // borrows it for capitals only while engaged.
        private static bool _lwRtLatched;
        private static ushort _lwRepeatMask;
        private static WheelOutput _lwRepeat;
        private static long _lwRepeatStartMs, _lwRepeatLastMs;

        /// <summary>Sends one character as text. Replaced in tests.</summary>
        internal static Action<char> WheelCharSender = InputSimulator.SendUnicodeChar;

        private static bool LetterWheelAvailable => _layer2Active && _config.EnableLetterWheel;

        /// <summary>Track the left stick for the wheel. Called every poll while LB is held.</summary>
        internal static void UpdateLetterWheel(short lx, short ly)
        {
            var stick = StickReading.Circular(lx, ly,
                _learned.LStickDriftOffsetX, _learned.LStickDriftOffsetY, _config.Deadzone);
            int sector = LetterWheel.Sector(_lwSector, stick.AngleDegrees, stick.Magnitude, _config.Deadzone);

            // One wheel at a time: whichever stick moves first keeps the screen.
            if (sector >= 0 && !_letterWheelEngaged && !_shortcutWheelEngaged)
            {
                _letterWheelEngaged = true;
                _lwButtonsTaken = false;
                _lwPage = WheelPage.Letters;
                Log("[LetterWheel] Engaged");
                HideL2HintOverlay();
                ShowLetterWheelOverlay();
            }
            if (sector == _lwSector) return;

            _lwSector = sector;
            if (sector >= 0 && _config.HapticSectorChange) TriggerHapticRumble(15000, 15000, 25);
            PushLetterWheelState();
        }

        /// <summary>Face buttons, RB and RT while the wheel is engaged.</summary>
        private static void HandleLetterWheelButtons(ushort wButtons, bool rtDown)
        {
            ushort now = (ushort)(wButtons & WheelButtonMask);
            if (!_lwButtonsTaken)
            {
                // Let go of whatever these buttons were doing in Layer 2, and
                // do not type with one that was already held.
                _lwButtonsTaken = true;
                _lwPrevButtons = 0;
                foreach (var (mask, name, _) in WheelFaceButtons)
                    if (ReleaseForWheel(name)) _lwPrevButtons |= mask;
                ReleaseForWheel("RB");
                ReleaseForWheel("RT");
            }

            _lwLatched |= now;
            if (rtDown) _lwRtLatched = true;

            var page = LetterWheel.Page((now & WheelRbMask) != 0, rtDown);
            if (page != _lwPage)
            {
                _lwPage = page;
                PushLetterWheelState();
            }

            long nowMs = Environment.TickCount64;
            ushort pressed = (ushort)(now & ~_lwPrevButtons & WheelFaceMask);
            _lwPrevButtons = now;

            foreach (var (mask, _, button) in WheelFaceButtons)
            {
                if ((pressed & mask) == 0) continue;
                var output = LetterWheel.Press(page, _lwSector, button);
                SendWheelOutput(output);
                if (_config.HapticKeyType) TriggerHapticRumble(40000, 40000, 50);
                _lwRepeatMask = output.Repeats ? mask : (ushort)0;
                _lwRepeat = output;
                _lwRepeatStartMs = _lwRepeatLastMs = nowMs;
            }

            if (_lwRepeatMask == 0) return;
            if ((now & _lwRepeatMask) == 0) { _lwRepeatMask = 0; return; }
            if (nowMs - _lwRepeatStartMs >= WheelRepeatDelayMs && nowMs - _lwRepeatLastMs >= WheelRepeatIntervalMs)
            {
                _lwRepeatLastMs = nowMs;
                SendWheelOutput(_lwRepeat);
            }
        }

        /// <summary>End a button's ordinary press, if it has one. True when it was down.</summary>
        private static bool ReleaseForWheel(string name)
        {
            if (!Buttons.SetDown(name, false)) return false;
            Buttons.SetDown(name, true);
            ProcessButtonState(name, false);
            return true;
        }

        private static void SendWheelOutput(WheelOutput output)
        {
            if (output.IsNone) return;
            if (output.Key != WheelKey.None)
            {
                Output.Tap(LetterWheel.VirtualKey(output.Key));
                return;
            }

            // Typed text is never logged: it may be a password.
            if (_config.LetterWheelSendKeys && LetterWheel.TryKey(output.Character, out ushort vk, out bool shift))
                Output.Tap(vk, shift);
            else WheelCharSender(output.Character);
        }

        /// <summary>Leave the wheel (LB released, mapping reset). Held buttons stay latched until released.</summary>
        private static void ResetLetterWheel()
        {
            bool wasEngaged = _letterWheelEngaged;
            _letterWheelEngaged = false;
            _lwButtonsTaken = false;
            _lwSector = -1;
            _lwPage = WheelPage.Letters;
            _lwPrevButtons = 0;
            _lwRepeatMask = 0;
            if (!wasEngaged) return;
            Log("[LetterWheel] Released");
            HideLetterWheelOverlay();
        }

        private static void ShowLetterWheelOverlay()
        {
            _uiSyncContext?.Post(_ =>
            {
                try
                {
                    if (!_letterWheelEngaged || _letterWheelOverlay != null) return;
                    _letterWheelOverlay = new LetterWheelOverlay();
                    _letterWheelOverlay.SetState(_lwSector, _lwPage);
                    _letterWheelOverlay.Show();
                }
                catch (Exception ex) { Log($"[LetterWheel] Error showing overlay: {ex.Message}"); }
            }, null);
        }

        private static void HideLetterWheelOverlay()
        {
            _uiSyncContext?.Post(_ =>
            {
                try
                {
                    _letterWheelOverlay?.Close();
                    _letterWheelOverlay?.Dispose();
                    _letterWheelOverlay = null;
                }
                catch (Exception ex) { Log($"[LetterWheel] Error hiding overlay: {ex.Message}"); }
            }, null);
        }

        private static void PushLetterWheelState()
        {
            int sector = _lwSector;
            WheelPage page = _lwPage;
            _uiSyncContext?.Post(_ =>
            {
                try { _letterWheelOverlay?.SetState(sector, page); }
                catch (Exception ex) { Log($"[LetterWheel] Error updating overlay: {ex.Message}"); }
            }, null);
        }
    }
}
