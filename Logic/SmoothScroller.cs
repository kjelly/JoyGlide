using System;

namespace JoyGlide
{
    /// <summary>
    /// Turns a held scroll button into a stream of small wheel deltas instead of
    /// one full notch (120) per repeat. Pure logic: the caller supplies the
    /// clock and sends whatever <see cref="Tick"/> returns.
    ///
    /// Behaviour:
    ///  - A tap still scrolls exactly one notch in total, like a real wheel
    ///    click, but delivered as several small steps (the remainder keeps
    ///    flowing briefly after release).
    ///  - Holding scrolls at <c>startSpeed</c> for <c>holdDelayMs</c>, then
    ///    ramps linearly to <c>maxSpeed</c> over <c>accelMs</c>.
    /// </summary>
    internal sealed class SmoothScroller
    {
        /// <summary>One wheel notch (WHEEL_DELTA).</summary>
        public const int Notch = 120;

        /// <summary>Time at start speed before acceleration begins.</summary>
        public const int HoldDelayMs = 250;

        // A long gap between ticks (suspend, stalled poll) must not turn into one huge jump.
        private const long MaxTickGapMs = 100;

        private int _dirX, _dirY;
        private bool _active, _held;
        private long _pressMs, _lastMs;
        private double _pending;   // wheel units accrued but not yet sent
        private long _sent;        // wheel units sent since the press

        public bool IsActive => _active;

        /// <summary>Begin scrolling in the given direction (each component -1, 0 or +1).</summary>
        public void Press(int dirX, int dirY, long nowMs, int stepUnits)
        {
            _dirX = Math.Sign(dirX);
            _dirY = Math.Sign(dirY);
            _active = _dirX != 0 || _dirY != 0;
            _held = _active;
            _pressMs = _lastMs = nowMs;
            _sent = 0;
            // Send the first step on the very next tick so a press feels immediate.
            _pending = Math.Max(1, stepUnits);
        }

        /// <summary>
        /// The button for this direction was released. Scrolling stops once the
        /// tap's single notch has been delivered. A release for another
        /// direction (an older press that was since replaced) is ignored.
        /// </summary>
        public void Release(int dirX, int dirY)
        {
            if (_active && Math.Sign(dirX) == _dirX && Math.Sign(dirY) == _dirY)
                _held = false;
        }

        /// <summary>Stop immediately and discard anything not yet sent.</summary>
        public void Stop()
        {
            _active = false;
            _held = false;
            _pending = 0;
        }

        /// <summary>Speed in notches per second after the button has been held for <paramref name="heldMs"/>.</summary>
        public static double SpeedAt(long heldMs, double startSpeed, double maxSpeed, double accelMs)
        {
            startSpeed = Math.Max(0.1, startSpeed);
            maxSpeed = Math.Max(startSpeed, maxSpeed);
            if (heldMs <= HoldDelayMs) return startSpeed;
            if (accelMs <= 0) return maxSpeed;
            double t = Math.Min(1.0, (heldMs - HoldDelayMs) / accelMs);
            return startSpeed + (maxSpeed - startSpeed) * t;
        }

        /// <summary>
        /// Advance to <paramref name="nowMs"/> and return the wheel delta to send
        /// (horizontal, vertical); (0, 0) when nothing is due.
        /// </summary>
        /// <param name="stepUnits">Smallest delta sent while held; smaller is smoother.</param>
        /// <param name="speedMultiplier">Extra factor on the speed (e.g. from LT); 1 = none.</param>
        public (int dx, int dy) Tick(long nowMs, int stepUnits, double startSpeed, double maxSpeed,
            double accelMs, double speedMultiplier = 1.0)
        {
            if (!_active) return (0, 0);

            long gap = Math.Clamp(nowMs - _lastMs, 0, MaxTickGapMs);
            _lastMs = nowMs;
            stepUnits = Math.Clamp(stepUnits, 1, Notch);

            int emit;
            if (_held)
            {
                double speed = SpeedAt(nowMs - _pressMs, startSpeed, maxSpeed, accelMs)
                               * Math.Clamp(speedMultiplier, 0.1, 10.0);
                _pending += speed * Notch * gap / 1000.0;
                emit = (int)(_pending / stepUnits) * stepUnits;
            }
            else
            {
                // Released: finish the tap's notch at the start speed, then stop.
                long owed = Notch - _sent;
                if (owed <= 0) { Stop(); return (0, 0); }
                _pending += Math.Max(0.1, startSpeed) * Notch * gap / 1000.0;
                if (_pending >= owed) emit = (int)owed;                         // last piece, any size
                else emit = (int)(_pending / stepUnits) * stepUnits;
            }

            if (emit <= 0) return (0, 0);
            _pending -= emit;
            _sent += emit;
            if (!_held && _sent >= Notch) Stop();
            return (_dirX * emit, _dirY * emit);
        }
    }
}
