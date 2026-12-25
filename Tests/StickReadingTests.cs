using JoyGlide;
using Xunit;

public class StickReadingTests
{
    [Fact]
    public void InsideTheDeadzoneThereIsNoDepth()
    {
        var r = StickReading.Circular(5000, 0, 0, 0, 8000);
        Assert.True(r.InDeadzone);
        Assert.Equal(0.0, r.Depth);
    }

    [Fact]
    public void DepthRunsFromTheDeadzoneEdgeToFullDeflection()
    {
        Assert.Equal(0.0, StickReading.Circular(8000, 0, 0, 0, 8000).Depth, 9);
        Assert.Equal(0.5, StickReading.Circular(0, 20383, 0, 0, 8000).Depth, 3);
        Assert.Equal(1.0, StickReading.Circular(32767, 0, 0, 0, 8000).Depth, 9);
    }

    [Fact]
    public void DiagonalPastFullScaleIsClampedButKeepsAUnitDirection()
    {
        var r = StickReading.Circular(32767, 32767, 0, 0, 8000);
        Assert.Equal(1.0, r.Depth);
        Assert.Equal(1.0, r.Deflection);
        Assert.Equal(1.0, r.DirX * r.DirX + r.DirY * r.DirY, 9);
        Assert.Equal(45.0, r.AngleDegrees, 6);
    }

    [Fact]
    public void DriftOffsetIsRemovedBeforeTheDeadzone()
    {
        Assert.True(StickReading.Circular(9000, 0, 3000, 0, 8000).InDeadzone);
        Assert.False(StickReading.Circular(9000, 0, -3000, 0, 8000).InDeadzone);
    }

    [Theory]
    [InlineData(1, 0, 0.0)]
    [InlineData(0, 1, 90.0)]
    [InlineData(-1, 0, 180.0)]
    [InlineData(0, -1, 270.0)]
    public void AngleIsCounterClockwiseFromRight(int x, int y, double expected)
        => Assert.Equal(expected, StickReading.Circular(x * 20000, y * 20000, 0, 0, 8000).AngleDegrees, 6);

    [Fact]
    public void EllipticalDeadzoneHasItsOwnRadiusPerAxis()
    {
        Assert.True(StickReading.Elliptical(9000, 0, 0, 0, 10000, 4000).InDeadzone);
        Assert.False(StickReading.Elliptical(0, 9000, 0, 0, 10000, 4000).InDeadzone);
        // Equal radii behave like the circular deadzone.
        var e = StickReading.Elliptical(15000, 9000, 0, 0, 8000, 8000);
        var c = StickReading.Circular(15000, 9000, 0, 0, 8000);
        Assert.Equal(c.Depth, e.Depth, 9);
    }

    [Fact]
    public void CentredStickHasNoDirection()
    {
        var r = StickReading.Elliptical(0, 0, 0, 0, 8000, 8000);
        Assert.True(r.InDeadzone);
        Assert.Equal(0.0, r.DirX);
        Assert.Equal(0.0, r.DirY);
    }
}
