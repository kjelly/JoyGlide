using System.Collections.Generic;
using System.Linq;
using JoyGlide;
using Xunit;

public class SmoothScrollerTests
{
    private const int Step = 30;
    private const double Start = 6, Max = 36, Accel = 1800;

    private static List<int> Run(SmoothScroller s, long fromMs, long toMs)
    {
        var deltas = new List<int>();
        for (long t = fromMs; t <= toMs; t += 10)
        {
            var (dx, dy) = s.Tick(t, Step, Start, Max, Accel);
            Assert.Equal(0, dx);
            if (dy != 0) deltas.Add(dy);
        }
        return deltas;
    }

    [Fact]
    public void TapScrollsExactlyOneNotchInSmallStepsThenStops()
    {
        var s = new SmoothScroller();
        s.Press(0, -1, 0, Step);
        var deltas = Run(s, 10, 30);          // released after 30 ms
        s.Release(0, -1);
        deltas.AddRange(Run(s, 40, 1000));

        Assert.Equal(-SmoothScroller.Notch, deltas.Sum());
        Assert.True(deltas.Count >= 3, "a tap should arrive as several small steps");
        Assert.All(deltas, d => Assert.True(d < 0 && d >= -SmoothScroller.Notch / 2));
        Assert.False(s.IsActive);
    }

    [Fact]
    public void FirstStepIsSentOnTheFirstTick()
    {
        var s = new SmoothScroller();
        s.Press(0, 1, 0, Step);
        Assert.Equal((0, Step), s.Tick(10, Step, Start, Max, Accel));
    }

    [Fact]
    public void HoldingAcceleratesFromStartSpeedTowardsMaxSpeed()
    {
        var s = new SmoothScroller();
        s.Press(0, 1, 0, Step);
        int firstQuarter = Run(s, 10, 250).Sum();
        Run(s, 260, 2990);
        int lastQuarter = Run(s, 3000, 3250).Sum();

        // ~6 notches/s at first, ~36 notches/s once fully accelerated.
        Assert.InRange(firstQuarter, 150, 240);
        Assert.InRange(lastQuarter, 1000, 1150);
        Assert.True(s.IsActive);
    }

    [Fact]
    public void HeldDeltasAreWholeSteps()
    {
        var s = new SmoothScroller();
        s.Press(1, 0, 0, Step);
        for (long t = 10; t <= 3000; t += 10)
        {
            var (dx, dy) = s.Tick(t, Step, Start, Max, Accel);
            Assert.Equal(0, dy);
            Assert.True(dx >= 0 && dx % Step == 0);
        }
    }

    [Fact]
    public void ReleaseOfAReplacedDirectionIsIgnored()
    {
        var s = new SmoothScroller();
        s.Press(0, 1, 0, Step);
        s.Press(0, -1, 100, Step);            // direction changed before the old release arrives
        s.Release(0, 1);
        Run(s, 110, 1500);
        Assert.True(s.IsActive);
        Assert.True(s.Tick(1510, Step, Start, Max, Accel).dy <= 0);
    }

    [Fact]
    public void LongGapBetweenTicksDoesNotBecomeOneHugeJump()
    {
        var s = new SmoothScroller();
        s.Press(0, 1, 0, Step);
        s.Tick(10, Step, Start, Max, Accel);
        var (_, dy) = s.Tick(60_000, Step, Start, Max, Accel);
        Assert.True(dy <= 5 * SmoothScroller.Notch, $"jumped {dy}");
    }

    [Fact]
    public void StopDiscardsEverythingImmediately()
    {
        var s = new SmoothScroller();
        s.Press(0, 1, 0, Step);
        s.Stop();
        Assert.False(s.IsActive);
        Assert.Equal((0, 0), s.Tick(10, Step, Start, Max, Accel));
    }

    [Theory]
    [InlineData("MouseScrollUp", 0, 1)]
    [InlineData("MouseScrollDown", 0, -1)]
    [InlineData("MouseScrollLeft", -1, 0)]
    [InlineData("mousescrollright", 1, 0)]
    public void ScrollActionsMapToWheelDirections(string action, int x, int y)
    {
        Assert.True(Program.TryGetScrollDirection(action, out int dx, out int dy));
        Assert.Equal((x, y), (dx, dy));
    }

    [Fact]
    public void OtherActionsAreNotScrollActions() =>
        Assert.False(Program.TryGetScrollDirection("MouseLeftClick", out _, out _));
}
