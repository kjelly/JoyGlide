using System;

namespace JoyGlide
{
    /// <summary>
    /// Pure right-stick speed curve: maps a normalized deflection (0..1, after the
    /// deadzone has been removed) to a speed multiplier. Separated out so the curve
    /// math is unit-testable and so the input validation (clamps) lives in one place
    /// — a misconfigured exponent / piecewise value can no longer produce ∞ or a
    /// non-monotonic curve.
    /// </summary>
    public static class MouseCurve
    {
        public static double Multiplier(
            MouseCurveMode mode, double adjustedMag, double exponent,
            double piecewiseThreshold, double piecewiseLowSpeedMax)
        {
            double m = Math.Clamp(adjustedMag, 0.0, 1.0);
            switch (mode)
            {
                case MouseCurveMode.Linear:
                    return m;

                case MouseCurveMode.Piecewise:
                {
                    double threshold = Math.Clamp(piecewiseThreshold, 0.0, 1.0);
                    double low = Math.Clamp(piecewiseLowSpeedMax, 0.0, 1.0);
                    if (m <= threshold)
                        return threshold > 0 ? (m / threshold) * low : low;
                    double t = (1.0 - threshold) > 0 ? (m - threshold) / (1.0 - threshold) : 0.0;
                    return low + t * (1.0 - low);
                }

                case MouseCurveMode.SCurve:
                {
                    double s = m * m * (3.0 - 2.0 * m); // smoothstep
                    return s * s;                       // bias toward the ends
                }

                case MouseCurveMode.Exponential:
                default:
                    // Exponent must stay > 0, else Pow(0, ≤0) is ∞/NaN.
                    return Math.Pow(m, Math.Max(0.01, exponent));
            }
        }
    }
}
