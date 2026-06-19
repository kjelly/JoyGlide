using System;

namespace JoyGlide
{
    /// <summary>
    /// Pure helpers for turning the left trigger (LT) into a [0..1] "intensity"
    /// and for converting that intensity into a key-repeat speed-up — written so
    /// they behave sensibly across controllers with very different trigger
    /// hardware, and so they can never produce a runaway repeat rate.
    ///
    /// Cross-controller note: the Switch Pro Controller's ZL/ZR are DIGITAL
    /// (on/off) — it has no analog triggers — whereas the ROG Ally's XInput
    /// triggers are analog (0..255). <see cref="DigitalRampFactor"/> recovers a
    /// graduated feel on digital triggers by ramping with hold-time instead of
    /// pressure, so the LT features are no longer all-or-nothing on the Switch.
    /// </summary>
    public static class LtTuning
    {
        /// <summary>Analog trigger pressure mapped to [0,1]; 0 below the light threshold.</summary>
        public static double AnalogFactor(int triggerVal, double lightThreshold)
        {
            if (triggerVal < lightThreshold) return 0.0;
            double span = 255.0 - lightThreshold;
            if (span <= 0) return 1.0;
            return Math.Clamp((triggerVal - lightThreshold) / span, 0.0, 1.0);
        }

        /// <summary>
        /// Digital trigger held for <paramref name="heldMs"/> ramps linearly to 1
        /// over <paramref name="rampMs"/> — restores a graduated response when the
        /// hardware can't report pressure.
        /// </summary>
        public static double DigitalRampFactor(double heldMs, double rampMs)
        {
            if (heldMs <= 0) return 0.0;
            if (rampMs <= 0) return 1.0;
            return Math.Clamp(heldMs / rampMs, 0.0, 1.0);
        }

        /// <summary>
        /// Scale (≤1, &gt;0) to apply to a base repeat interval given the LT factor.
        /// Interpolates the RATE (presses/second) — not the interval — linearly
        /// from the base rate up to <paramref name="maxRateHz"/>, so the speed-up is
        /// even across the trigger's travel instead of bunched at the top. The
        /// result is floored at both 1000/maxRateHz and <paramref name="absFloorMs"/>
        /// so it can never reach 0 (the old "1 - lt*limit" form flooded the target
        /// app when the limit was ≥ 1). Never slows below the base interval.
        /// </summary>
        public static double RepeatIntervalScale(double baseIntervalMs, double ltFactor, double maxRateHz, double absFloorMs)
        {
            if (baseIntervalMs <= 0) return 1.0;
            double baseRate = 1000.0 / baseIntervalMs;
            double maxRate = Math.Max(baseRate, maxRateHz);          // never go slower than base
            double rate = baseRate + Math.Clamp(ltFactor, 0.0, 1.0) * (maxRate - baseRate);
            double interval = rate > 0 ? 1000.0 / rate : baseIntervalMs;
            // rate is already bounded by maxRate, so interval is in
            // [1000/maxRate, baseIntervalMs]. Only the absolute safety floor is
            // needed (guards against an absurdly high configured max rate); it must
            // not raise the interval above an already-faster base.
            interval = Math.Max(interval, absFloorMs);
            return interval / baseIntervalMs;
        }
    }
}
