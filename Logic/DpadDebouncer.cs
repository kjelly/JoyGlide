using System;

namespace JoyGlide
{
    /// <summary>
    /// Pure, side-effect-free DPad debounce state machine.
    ///
    /// Changes to any direction or neutral must persist for the debounce
    /// interval. The caller supplies a monotonic timestamp.
    /// </summary>
    public sealed class DpadDebouncer
    {
        public const ushort Up = 0x0001, Down = 0x0002, Left = 0x0004, Right = 0x0008;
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
