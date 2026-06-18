using System;

namespace JoyGlide
{
    /// <summary>
    /// Shared post-processing for gyro-driven mouse movement, used by BOTH the
    /// Switch-Pro controller gyro and the ROG Ally built-in gyro so they feel
    /// identical.  Each gyro source owns its own instance (independent smoothing
    /// and sub-pixel state).
    ///
    /// The caller supplies the base per-frame pixel velocity (already deadzoned-
    /// free, signed, player-space combined and scaled by that source's
    /// sensitivity) AND the angular speed in degrees/second.  All curve decisions
    /// — soft tightening, the two-point sensitivity curve and dynamic smoothing —
    /// are made in deg/s, so they behave identically regardless of the source's
    /// report rate or raw units.
    ///
    /// Applied in order:
    ///   • per-app sensitivity multiplier,
    ///   • soft tightening (a smooth low-speed deadzone that kills jitter without
    ///     a hard on/off edge),
    ///   • two-point sensitivity curve (slow speed → precise, fast → faster),
    ///   • dynamic smoothing (heavier when slow, near pass-through when fast),
    ///   • sub-pixel accumulation.
    /// </summary>
    public sealed class GyroPipeline
    {
        /// <summary>
        /// Convert an angular velocity (deg/s, per axis) into this frame's base
        /// pixel velocity, shared by BOTH gyro sources so they are guaranteed
        /// identical. Integrates over the real elapsed time (deg/s × dt = degrees
        /// actually rotated) and scales by px-per-degree sensitivity, so the result
        /// is independent of how fast the source reports. The vertical axis gets the
        /// same widescreen aspect-ratio correction the stick-mouse path uses, so a
        /// given rotation feels equally fast horizontally and vertically.
        /// </summary>
        public static (double mx, double my) BaseVelocity(
            double horizDps, double vertDps, double dt,
            double signX, double signY,
            double sensX, double sensY, double yAspectRatio)
        {
            double mx = signX * horizDps * dt * sensX;
            double my = signY * vertDps * dt * sensY * yAspectRatio;
            return (mx, my);
        }

        private double _smoothX, _smoothY;
        private double _remX, _remY;

        /// <summary>Clear all state — call when the gyro deactivates so no stale momentum carries over.</summary>
        public void Reset()
        {
            _smoothX = _smoothY = 0;
            _remX = _remY = 0;
        }

        /// <param name="pxX">Base horizontal pixel velocity for this frame (signed, scaled).</param>
        /// <param name="pxY">Base vertical pixel velocity for this frame (signed, scaled).</param>
        /// <param name="speedDps">Angular speed of the motion in degrees/second.</param>
        public (int dx, int dy) Process(double pxX, double pxY, double speedDps, AppConfig c, double appMul)
        {
            pxX *= appMul;
            pxY *= appMul;

            // Soft tightening: a smooth low-speed deadzone. Below the threshold the
            // output is scaled down toward zero (linear), so micro-jitter fades out
            // instead of being hard-clipped.
            if (c.GyroEnableTightening)
            {
                double tt = c.GyroTighteningThreshold > 0 ? c.GyroTighteningThreshold : 0.0001;
                if (speedDps < tt)
                {
                    double scale = speedDps / tt;
                    pxX *= scale;
                    pxY *= scale;
                }
            }

            // Two-point sensitivity curve (replaces a flat acceleration multiplier):
            // gain = SlowSens below SlowThreshold, FastSens above FastThreshold,
            // linearly interpolated in between — all in deg/s.
            if (c.GyroEnableAcceleration)
            {
                double lo = c.GyroSlowThreshold;
                double hi = Math.Max(c.GyroFastThreshold, lo + 0.0001);
                double t = Math.Clamp((speedDps - lo) / (hi - lo), 0.0, 1.0);
                double gain = c.GyroSlowSens + (c.GyroFastSens - c.GyroSlowSens) * t;
                pxX *= gain;
                pxY *= gain;
            }

            // Dynamic smoothing: alpha small (heavy smoothing) when slow,
            // approaching 1 (pass-through) when fast. Normalised by FastThreshold.
            if (c.GyroEnableSmoothing)
            {
                double norm = Math.Clamp(speedDps / Math.Max(c.GyroFastThreshold, 0.0001), 0.0, 1.0);
                double strength = Math.Clamp(c.GyroSmoothingStrength, 0.0, 0.95);
                double minAlpha = 1.0 - strength;
                double alpha = minAlpha + (1.0 - minAlpha) * norm;
                _smoothX = _smoothX * (1.0 - alpha) + pxX * alpha;
                _smoothY = _smoothY * (1.0 - alpha) + pxY * alpha;
            }
            else
            {
                _smoothX = pxX;
                _smoothY = pxY;
            }

            _remX += _smoothX;
            _remY += _smoothY;
            int dx = (int)Math.Truncate(_remX);
            int dy = (int)Math.Truncate(_remY);
            _remX -= dx;
            _remY -= dy;
            return (dx, dy);
        }
    }
}
