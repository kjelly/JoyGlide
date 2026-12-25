using System;

namespace JoyGlide;

/// <summary>
/// One stick sample with the drift offset removed and the deadzone applied.
/// The left stick (arrow keys), the right stick (pointer) and the stick
/// gestures all start from this, so "where is the stick and how far is it
/// pushed" is answered in one place.
/// </summary>
internal readonly struct StickReading
{
    /// <summary>Full physical deflection after per-device range calibration.</summary>
    internal const double FullScale = 32767.0;

    /// <summary>Drift-corrected position, each axis clamped to ±<see cref="FullScale"/>.</summary>
    internal double X { get; private init; }
    internal double Y { get; private init; }

    /// <summary>Length of (X, Y). A diagonal can exceed <see cref="FullScale"/>.</summary>
    internal double Magnitude { get; private init; }

    /// <summary>Unit direction, Y positive up; (0, 0) when the stick is exactly centred.</summary>
    internal double DirX { get; private init; }
    internal double DirY { get; private init; }

    internal bool InDeadzone { get; private init; }

    /// <summary>How far past the deadzone edge the stick is: 0 at the edge, 1 at full deflection.</summary>
    internal double Depth { get; private init; }

    /// <summary>Deflection from the centre, ignoring the deadzone: 0..1.</summary>
    internal double Deflection => Math.Min(1.0, Magnitude / FullScale);

    /// <summary>Direction in degrees [0, 360): 0 = right, 90 = up.</summary>
    internal double AngleDegrees
    {
        get
        {
            double angle = Math.Atan2(Y, X) * 180.0 / Math.PI;
            return angle < 0 ? angle + 360.0 : angle;
        }
    }

    /// <summary>A deadzone of the same radius in every direction.</summary>
    internal static StickReading Circular(int rawX, int rawY, int driftX, int driftY, double deadzone)
        => Create(rawX, rawY, driftX, driftY, deadzone, deadzone, elliptical: false);

    /// <summary>A deadzone with its own radius per axis, for sticks that drift more on one.</summary>
    internal static StickReading Elliptical(int rawX, int rawY, int driftX, int driftY,
        double deadzoneX, double deadzoneY)
        => Create(rawX, rawY, driftX, driftY, deadzoneX, deadzoneY, elliptical: true);

    private static StickReading Create(int rawX, int rawY, int driftX, int driftY,
        double deadzoneX, double deadzoneY, bool elliptical)
    {
        double x = Math.Clamp(rawX - driftX, -FullScale, FullScale);
        double y = Math.Clamp(rawY - driftY, -FullScale, FullScale);
        double magnitude = Math.Sqrt(x * x + y * y);
        double dirX = magnitude > 0.0 ? x / magnitude : 0.0;
        double dirY = magnitude > 0.0 ? y / magnitude : 0.0;

        // Deadzone radius in the direction the stick points.
        double radius = deadzoneX;
        if (elliptical)
        {
            radius = 0.0;
            if (deadzoneX > 0.0 && deadzoneY > 0.0 && magnitude > 0.0)
            {
                double termX = dirX / deadzoneX;
                double termY = dirY / deadzoneY;
                radius = 1.0 / Math.Sqrt(termX * termX + termY * termY);
            }
        }

        bool inDeadzone = magnitude < radius || (elliptical && magnitude <= 0.0);
        double depth = 0.0;
        if (!inDeadzone)
        {
            double span = FullScale - radius;
            depth = span > 0.0 ? Math.Clamp((magnitude - radius) / span, 0.0, 1.0) : 1.0;
        }

        return new StickReading
        {
            X = x, Y = y, Magnitude = magnitude,
            DirX = dirX, DirY = dirY,
            InDeadzone = inDeadzone, Depth = depth,
        };
    }
}
