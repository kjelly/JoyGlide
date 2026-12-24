using System.Drawing;
using JoyGlide;
using Xunit;

public class CursorJumpRingTests
{
    [Fact]
    public void Ring_StartsWideAndEndsOnThePointer()
    {
        Assert.Equal(CursorJumpRing.StartRadius, CursorJumpRing.RadiusAt(0));
        Assert.Equal(CursorJumpRing.EndRadius, CursorJumpRing.RadiusAt(CursorJumpRing.DurationMs));
        Assert.Equal(CursorJumpRing.EndRadius, CursorJumpRing.RadiusAt(CursorJumpRing.DurationMs * 10));
        Assert.Equal(CursorJumpRing.StartRadius, CursorJumpRing.RadiusAt(-50));
    }

    [Fact]
    public void Ring_OnlyEverShrinks_AndSlowsDown()
    {
        int previous = CursorJumpRing.RadiusAt(0);
        for (int ms = 15; ms <= CursorJumpRing.DurationMs; ms += 15)
        {
            int radius = CursorJumpRing.RadiusAt(ms);
            Assert.True(radius <= previous);
            previous = radius;
        }
        int half = CursorJumpRing.DurationMs / 2;
        int firstHalf = CursorJumpRing.RadiusAt(0) - CursorJumpRing.RadiusAt(half);
        int secondHalf = CursorJumpRing.RadiusAt(half) - CursorJumpRing.RadiusAt(CursorJumpRing.DurationMs);
        Assert.True(firstHalf > secondHalf);
    }

    [Fact]
    public void Finished_OnlyAfterTheFullDuration()
    {
        Assert.False(CursorJumpRing.IsFinished(0));
        Assert.False(CursorJumpRing.IsFinished(CursorJumpRing.DurationMs - 1));
        Assert.True(CursorJumpRing.IsFinished(CursorJumpRing.DurationMs));
    }

    [Fact]
    public void Window_IsCentredOnTheCursor_AndHoldsTheLargestRing()
    {
        Rectangle b = CursorJumpRing.WindowBounds(new Point(500, -300));
        Assert.Equal(500, b.X + b.Width / 2);
        Assert.Equal(-300, b.Y + b.Height / 2);
        Assert.True(b.Width >= CursorJumpRing.StartRadius * 2);

        using var path = CursorJumpRingOverlay.RingPath(CursorJumpRing.StartRadius);
        RectangleF ring = path.GetBounds();
        Assert.True(ring.Left >= 0 && ring.Top >= 0);
        Assert.True(ring.Right <= b.Width && ring.Bottom <= b.Height);
    }

    [Fact]
    public void RingPath_LeavesTheCentreOpen()
    {
        using var path = CursorJumpRingOverlay.RingPath(40);
        int c = CursorJumpRing.WindowSize / 2;
        Assert.False(path.IsVisible(c, c));       // the pointer itself stays uncovered
        Assert.True(path.IsVisible(c + 38, c));   // on the ring
        Assert.False(path.IsVisible(c + 45, c));  // outside it
    }

    [Fact]
    public void RingIsOnByDefault()
    {
        Assert.True(new AppConfig().ShowCursorJumpRing);
    }
}
