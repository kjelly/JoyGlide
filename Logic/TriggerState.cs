using System;

namespace JoyGlide
{
    /// <summary>
    /// Per-trigger state that abstracts away the difference between controllers
    /// that DO and DON'T support linear (analog) trigger input, so LT and RT behave
    /// the same everywhere.
    ///
    /// • Analog triggers (e.g. ROG Ally / XInput, 0..255) → graduated by pressure.
    /// • Digital triggers (e.g. Switch Pro ZL/ZR, only 0 or 255) → graduated by
    ///   HOLD-TIME instead, since pressure is unavailable. The trigger is classified
    ///   automatically: any intermediate reading proves it is analog.
    ///
    /// It also provides a digital-friendly "hard zone": on an analog trigger the
    /// hard zone is a pressure threshold; on a digital trigger it is a dwell time
    /// (hold past N ms), so two-stage trigger bindings (LT/LT_Hard, RT/RT_Hard)
    /// remain usable on controllers without analog travel.
    ///
    /// The time-dependent methods take <c>nowMs</c> as a parameter (no internal
    /// clock) so the whole class is deterministic and unit-testable.
    /// </summary>
    public sealed class TriggerState
    {
        private bool _seenAnalog;
        private long _holdStartMs;   // when the value first crossed the light threshold; 0 = not held

        /// <summary>True once an intermediate (non 0/255) reading proved this is an analog trigger.</summary>
        public bool SeenAnalog => _seenAnalog;

        /// <summary>Call once per poll tick with the raw trigger value and current time.</summary>
        public void Update(int val, double lightThreshold, long nowMs)
        {
            if (val > 8 && val < 248) _seenAnalog = true;     // an in-between value can only be analog
            if (val < lightThreshold) _holdStartMs = 0;        // released
            else if (_holdStartMs == 0) _holdStartMs = nowMs;  // just crossed the light threshold
        }

        /// <summary>Graduated intensity [0..1]: pressure on analog, hold-time ramp on digital.</summary>
        public double Factor(int val, double lightThreshold, double digitalRampMs, long nowMs)
        {
            if (val < lightThreshold) return 0.0;
            if (_seenAnalog) return LtTuning.AnalogFactor(val, lightThreshold);
            long start = _holdStartMs == 0 ? nowMs : _holdStartMs;
            return LtTuning.DigitalRampFactor(nowMs - start, digitalRampMs);
        }

        /// <summary>
        /// Whether the trigger is in its "hard" zone. Analog: pressed past
        /// <paramref name="hardThreshold"/>. Digital: held past
        /// <paramref name="dwellMs"/> (since it cannot report a harder press).
        /// </summary>
        public bool IsHard(int val, double lightThreshold, double hardThreshold, double dwellMs, long nowMs)
        {
            if (val < lightThreshold) return false;
            if (_seenAnalog) return val >= hardThreshold;
            long start = _holdStartMs == 0 ? nowMs : _holdStartMs;
            return (nowMs - start) >= dwellMs;
        }

        public void Reset()
        {
            _seenAnalog = false;
            _holdStartMs = 0;
        }
    }
}
