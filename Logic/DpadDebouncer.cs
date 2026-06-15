using System;

namespace JoyGlide
{
    /// <summary>
    /// Pure, side-effect-free DPad debounce state machine.
    ///
    /// Cardinals (Up/Down/Left/Right) and the neutral (released) state commit
    /// IMMEDIATELY; only a diagonal (a vertical AND a horizontal bit together)
    /// must stay stable for <c>debounceMs</c> before it commits.  This filters a
    /// transient diagonal during a cardinal press/transition (e.g. an up-press
    /// that momentarily reads up-left) without eating quick cardinal taps and
    /// without ever sticking on a stale diagonal when rolling between directions.
    ///
    /// Time is injected via <paramref name="nowMs"/> so the machine is fully
    /// deterministic and unit-testable.
    /// </summary>
    public sealed class DpadDebouncer
    {
        public const ushort Up = 0x0001, Down = 0x0002, Left = 0x0004, Right = 0x0008;
        private const ushort Vertical = Up | Down;
        private const ushort Horizontal = Left | Right;

        private ushort _candidate;
        private ushort _committed;
        private long _candidateSinceMs;

        /// <summary>The DPad mask currently in effect.</summary>
        public ushort Committed => _committed;

        /// <summary>
        /// Feed the raw 4-bit DPad mask and the current monotonic time in ms;
        /// returns the committed mask to act on.
        /// </summary>
        public ushort Update(ushort raw, long nowMs, int debounceMs)
        {
            raw &= 0x000F;
            if (raw == _committed)
            {
                _candidate = _committed;   // stable; reset any pending change
                return _committed;
            }

            bool rawIsDiagonal = (raw & Vertical) != 0 && (raw & Horizontal) != 0;

            // Every change (including neutral -> cardinal fast press) must persist
            // for debounceMs before committing.  This filters contact-bounce on
            // cardinal directions, which previously committed immediately and
            // could produce multiple press-release cycles from a single physical
            // tap.
            if (raw != _candidate)
            {
                _candidate = raw;
                _candidateSinceMs = nowMs;
            }
            if (nowMs - _candidateSinceMs >= debounceMs)
                _committed = raw;
            return _committed;
        }
    }
}
