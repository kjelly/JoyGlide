using JoyGlide;
using Xunit;

public class MouseCurveTests
{
    [Fact] // Linear is identity over [0,1].
    public void Linear_isIdentity()
    {
        Assert.Equal(0.0, MouseCurve.Multiplier(MouseCurveMode.Linear, 0.0, 2, 0.6, 0.3), 9);
        Assert.Equal(0.5, MouseCurve.Multiplier(MouseCurveMode.Linear, 0.5, 2, 0.6, 0.3), 9);
        Assert.Equal(1.0, MouseCurve.Multiplier(MouseCurveMode.Linear, 1.0, 2, 0.6, 0.3), 9);
    }

    [Fact] // Exponential attenuates the low end and reaches 1.0 at full deflection.
    public void Exponential_attenuatesLowEnd()
    {
        Assert.Equal(0.0, MouseCurve.Multiplier(MouseCurveMode.Exponential, 0.0, 2.0, 0.6, 0.3), 9);
        Assert.Equal(0.25, MouseCurve.Multiplier(MouseCurveMode.Exponential, 0.5, 2.0, 0.6, 0.3), 9);
        Assert.Equal(1.0, MouseCurve.Multiplier(MouseCurveMode.Exponential, 1.0, 2.0, 0.6, 0.3), 9);
    }

    [Fact] // P4 guard: a non-positive exponent must not yield ∞/NaN at zero deflection.
    public void Exponential_nonPositiveExponent_isFinite()
    {
        double v = MouseCurve.Multiplier(MouseCurveMode.Exponential, 0.0, 0.0, 0.6, 0.3);
        Assert.True(double.IsFinite(v), $"expected finite, got {v}");
    }

    [Fact] // Piecewise: caps the low zone at lowSpeedMax, ramps to 1.0 at full.
    public void Piecewise_matchesShape()
    {
        // below threshold 0.6: at 0.3 (=half of 0.6) -> 0.5 * lowSpeedMax(0.3) = 0.15
        Assert.Equal(0.15, MouseCurve.Multiplier(MouseCurveMode.Piecewise, 0.3, 2, 0.6, 0.3), 9);
        // at threshold -> exactly lowSpeedMax
        Assert.Equal(0.30, MouseCurve.Multiplier(MouseCurveMode.Piecewise, 0.6, 2, 0.6, 0.3), 9);
        // full deflection -> 1.0
        Assert.Equal(1.0, MouseCurve.Multiplier(MouseCurveMode.Piecewise, 1.0, 2, 0.6, 0.3), 9);
    }

    [Fact] // P4 guard: out-of-range piecewise params are clamped (stays in [0,1], monotonic).
    public void Piecewise_clampsOutOfRangeParams()
    {
        // lowSpeedMax > 1 would make the low zone exceed full speed; clamp to 1.
        double atThreshold = MouseCurve.Multiplier(MouseCurveMode.Piecewise, 0.6, 2, 0.6, 5.0);
        Assert.Equal(1.0, atThreshold, 9);
    }

    [Fact] // Input deflection is clamped to [0,1].
    public void Multiplier_clampsInput()
    {
        Assert.Equal(1.0, MouseCurve.Multiplier(MouseCurveMode.Linear, 2.0, 2, 0.6, 0.3), 9);
        Assert.Equal(0.0, MouseCurve.Multiplier(MouseCurveMode.Linear, -1.0, 2, 0.6, 0.3), 9);
    }

    [Fact] // SCurve stays within [0,1] and is 0/1 at the ends.
    public void SCurve_endpoints()
    {
        Assert.Equal(0.0, MouseCurve.Multiplier(MouseCurveMode.SCurve, 0.0, 2, 0.6, 0.3), 9);
        Assert.Equal(1.0, MouseCurve.Multiplier(MouseCurveMode.SCurve, 1.0, 2, 0.6, 0.3), 9);
    }
}
