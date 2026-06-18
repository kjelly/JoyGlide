using System;
using System.Collections.Generic;

namespace JoyGlide
{
    /// <summary>
    /// Learns a single controller's actual right-stick reach and rescales its
    /// output so that full physical deflection maps to the canonical XInput
    /// full-scale (±32767), regardless of the device's native range.
    ///
    /// This is the device-independent normalization contract: every input source
    /// is rescaled to a common scale AT THE SOURCE (before MergeState fuses all
    /// controllers into one state), so the downstream mouse-speed math is
    /// identical for every controller and never needs to know which pad produced
    /// the value.
    ///
    /// Why it is needed: the Switch Pro Controller's 12-bit stick only reaches
    /// roughly center ±1700, well short of the assumed 0..4095 mechanical
    /// extremes that <c>ScaleSwitchAxis</c> divides by. Its full-deflection
    /// magnitude therefore lands near ~27000 instead of 32767, so the same
    /// physical push produced a slower cursor than the built-in XInput pad (which
    /// natively reaches 32767). Each source owns its own calibrator instance, so
    /// switching controllers mid-session never cross-contaminates the learned
    /// range (the previous code shared one only-grows-from-32767 global value).
    ///
    /// The learner is pure math with no I/O, so it is unit-testable in isolation.
    /// </summary>
    public sealed class StickRangeCalibrator
    {
        public const double FullScale = 32767.0;

        // Never amplify more than this. Bounds the factor so a device with an
        // unusually small reach (or a transient under-read) can't make the cursor
        // explode; the divisor is floored at FullScale / MaxBoost.
        private const double MaxBoost = 1.8;

        // A sustained, tight, high-deflection plateau means the stick is resting
        // against its mechanical stop — that magnitude IS this device's true reach.
        private const int PlateauWindow = 15;
        private const double PlateauTightness = 0.02;   // (max-min)/max across the window
        private const double ActiveRegionFraction = 0.35; // ignore near-center noise

        private double _learnedMax = 0.0;               // 0 => not yet learned
        private readonly List<double> _recent = new();

        /// <summary>The largest sustained reach observed so far (0 if unlearned).</summary>
        public double LearnedMax => _learnedMax;

        /// <summary>Seed a previously learned reach (e.g. from persisted config).</summary>
        public void Seed(double learnedMax)
        {
            if (learnedMax > 0) _learnedMax = learnedMax;
        }

        /// <summary>Forget everything (used by the manual recalibration command).</summary>
        public void Reset()
        {
            _learnedMax = 0.0;
            _recent.Clear();
        }

        // Until we've learned a reach we trust the nominal full-scale (so an
        // un-learned device behaves exactly as before — no early over-boost).
        private double Divisor =>
            _learnedMax > 0
                ? Math.Clamp(_learnedMax, FullScale / MaxBoost, FullScale)
                : FullScale;

        /// <summary>
        /// Observe one source-native (signed, roughly ±FullScale) right-stick
        /// sample and return it rescaled to the canonical full-scale. Learning
        /// happens as a side effect of observation.
        /// </summary>
        public (short x, short y) Normalize(short x, short y)
        {
            double mag = Math.Sqrt((double)x * x + (double)y * y);
            Learn(mag);

            double factor = FullScale / Divisor;
            if (factor == 1.0) return (x, y);

            double nx = Math.Clamp(x * factor, -FullScale, FullScale);
            double ny = Math.Clamp(y * factor, -FullScale, FullScale);
            return ((short)Math.Round(nx), (short)Math.Round(ny));
        }

        private void Learn(double mag)
        {
            // Only the outer region carries range information; near-center jitter
            // would pollute the plateau detector.
            if (mag < FullScale * ActiveRegionFraction)
            {
                _recent.Clear();
                return;
            }

            _recent.Add(mag);
            if (_recent.Count > PlateauWindow) _recent.RemoveAt(0);
            if (_recent.Count < PlateauWindow) return;

            double min = double.MaxValue, max = double.MinValue;
            foreach (var m in _recent)
            {
                if (m < min) min = m;
                if (m > max) max = m;
            }

            // Tight + sustained => the stick is pinned against its stop. Take the
            // max of all such plateaus so we converge UP to the true mechanical
            // reach (a partial hold yields a lower plateau and is ignored once a
            // fuller one has been seen). A lone spike never forms a tight window,
            // so it cannot inflate the learned reach.
            if (max > 0 && (max - min) <= max * PlateauTightness && max > _learnedMax)
            {
                _learnedMax = max;
            }
        }
    }
}
