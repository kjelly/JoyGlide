using JoyGlide;
using Xunit;

public class GyroBaseVelocityTests
{
    // Default sign conventions used by the two call sites.
    private const double SwitchSignX = -1.0, SwitchSignY = -1.0; // GyroInvert* = false
    private const double AllySignX = -1.0, AllySignY = 1.0;       // AllyGyroInvert* = false

    [Fact] // The shared helper integrates angle: deg/s × dt = degrees, × px/deg = px.
    public void IntegratesAngleOverTime()
    {
        // 90 deg/s for 0.5 s = 45 degrees; at 8 px/deg = 360 px.
        var (mx, _) = GyroPipeline.BaseVelocity(90.0, 0.0, 0.5, 1.0, 1.0, 8.0, 8.0, 1.0);
        Assert.Equal(360.0, mx, 6);
    }

    [Fact] // The core cross-controller guarantee: the SAME angular velocity and the
           // SAME total time produce the SAME displacement regardless of how many
           // frames it was split into (i.e. report-rate independence). A Switch
           // reporting in 3 chunks and an Ally reporting in 10 must agree.
    public void SameMotion_SameTotalDisplacement_RegardlessOfFrameRate()
    {
        const double dps = 120.0, sens = 8.0;
        // One source: 3 frames of 1/3 s each.
        double a = 0;
        for (int i = 0; i < 3; i++)
            a += GyroPipeline.BaseVelocity(dps, 0, 1.0 / 3.0, 1, 1, sens, sens, 1.0).mx;
        // Other source: 10 frames of 1/10 s each.
        double b = 0;
        for (int i = 0; i < 10; i++)
            b += GyroPipeline.BaseVelocity(dps, 0, 1.0 / 10.0, 1, 1, sens, sens, 1.0).mx;
        Assert.Equal(a, b, 6);
    }

    [Fact] // Vertical axis carries the aspect-ratio correction; horizontal does not.
    public void VerticalAppliesAspectRatio()
    {
        var (_, my) = GyroPipeline.BaseVelocity(0.0, 100.0, 0.1, 1.0, 1.0, 8.0, 8.0, 1.2);
        Assert.Equal(100.0 * 0.1 * 8.0 * 1.2, my, 6);
    }

    [Fact] // With matching sensitivity/aspect, the Switch and Ally call patterns
           // yield identical magnitudes for the same physical motion (signs aside).
    public void SwitchAndAlly_AgreeInMagnitude()
    {
        const double horizDps = 60.0, vertDps = 30.0, dt = 0.012, sx = 8.0, sy = 8.0, yr = 1.15;

        var sw = GyroPipeline.BaseVelocity(horizDps, vertDps, dt, SwitchSignX, SwitchSignY, sx, sy, yr);
        var ally = GyroPipeline.BaseVelocity(horizDps, vertDps, dt, AllySignX, AllySignY, sx, sy, yr);

        Assert.Equal(System.Math.Abs(sw.mx), System.Math.Abs(ally.mx), 9);
        Assert.Equal(System.Math.Abs(sw.my), System.Math.Abs(ally.my), 9);
    }

    [Fact] // Zero motion or zero dt yields zero displacement.
    public void NoMotionOrNoTime_IsZero()
    {
        Assert.Equal(0.0, GyroPipeline.BaseVelocity(0, 0, 0.01, 1, 1, 8, 8, 1).mx, 9);
        Assert.Equal(0.0, GyroPipeline.BaseVelocity(100, 100, 0.0, 1, 1, 8, 8, 1).my, 9);
    }
}
