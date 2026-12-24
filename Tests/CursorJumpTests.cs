using System.Drawing;
using JoyGlide;
using Xunit;

public class CursorJumpTests
{
    private static readonly Rectangle Screen = new(0, 0, 1920, 1200);

    [Theory]
    [InlineData("CursorToTopLeft", 320, 200)]
    [InlineData("CursorToTop", 960, 200)]
    [InlineData("CursorToTopRight", 1600, 200)]
    [InlineData("CursorToLeft", 320, 600)]
    [InlineData("CursorToCenter", 960, 600)]
    [InlineData("CursorToRight", 1600, 600)]
    [InlineData("CursorToBottomLeft", 320, 1000)]
    [InlineData("CursorToBottom", 960, 1000)]
    [InlineData("cursortobottomright", 1600, 1000)]
    public void ZoneActionsLandOnTheCentreOfTheirGridCell(string action, int x, int y)
    {
        Assert.True(CursorJump.TryResolve(action, Screen, null, out Point p));
        Assert.Equal(new Point(x, y), p);
    }

    [Fact]
    public void ZonesAreRelativeToTheMonitorNotTheDesktopOrigin()
    {
        var second = new Rectangle(1920, 0, 1920, 1200);
        Assert.True(CursorJump.TryResolve("CursorToTopLeft", second, null, out Point p));
        Assert.Equal(new Point(1920 + 320, 200), p);
    }

    [Fact]
    public void WindowCentreUsesTheFocusedWindow()
    {
        var window = new Rectangle(100, 200, 800, 600);
        Assert.True(CursorJump.TryResolve(CursorJump.WindowCenter, Screen, window, out Point p));
        Assert.Equal(new Point(500, 500), p);
    }

    [Fact]
    public void WindowCentreStaysOnTheVisiblePartOfAWindowHangingOffScreen()
    {
        var window = new Rectangle(1520, 0, 800, 1200);   // right half is off-screen
        Assert.True(CursorJump.TryResolve(CursorJump.WindowCenter, Screen, window, out Point p));
        Assert.Equal(new Point(1720, 600), p);
        Assert.True(Screen.Contains(p));
    }

    [Theory]
    [InlineData(-32000, -32000, 160, 28)]   // minimised
    [InlineData(0, 0, 0, 0)]                // no usable rectangle
    public void WindowCentreFallsBackToScreenCentre(int x, int y, int w, int h)
    {
        Assert.True(CursorJump.TryResolve(CursorJump.WindowCenter, Screen, new Rectangle(x, y, w, h), out Point p));
        Assert.Equal(new Point(960, 600), p);
    }

    [Fact]
    public void MissingWindowFallsBackToScreenCentre()
    {
        Assert.True(CursorJump.TryResolve(CursorJump.WindowCenter, Screen, null, out Point p));
        Assert.Equal(new Point(960, 600), p);
    }

    [Theory]
    [InlineData("MouseLeftClick")]
    [InlineData("")]
    [InlineData(null)]
    public void OtherActionsAreNotCursorJumps(string? action)
    {
        Assert.False(CursorJump.IsCursorJump(action));
        Assert.False(CursorJump.TryResolve(action, Screen, null, out _));
    }

    [Fact]
    public void EveryListedActionResolves()
    {
        Assert.Equal(10, CursorJump.Actions.Length);
        foreach (string action in CursorJump.Actions)
        {
            Assert.True(CursorJump.IsCursorJump(action));
            Assert.True(CursorJump.TryResolve(action, Screen, null, out Point p));
            Assert.True(Screen.Contains(p));
        }
    }
}
