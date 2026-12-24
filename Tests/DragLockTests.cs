using JoyGlide;
using Xunit;

public class DragLockTests
{
    private const uint Down = InputSimulator.MOUSEEVENTF_LEFTDOWN;
    private const uint Up = InputSimulator.MOUSEEVENTF_LEFTUP;

    [Fact]
    public void Unlocked_LeftButtonBehavesAsAPlainClick()
    {
        var d = new DragLock();
        Assert.Equal(Down, d.LeftButton(true));
        Assert.Equal(Up, d.LeftButton(false));
        Assert.False(d.Locked);
    }

    [Fact]
    public void Toggle_HoldsThenReleasesTheButton()
    {
        var d = new DragLock();
        Assert.Equal(Down, d.Toggle());
        Assert.True(d.Locked);
        Assert.Equal(Up, d.Toggle());
        Assert.False(d.Locked);
    }

    [Fact]
    public void Locked_ClickingDropsWithoutASecondButtonDown()
    {
        var d = new DragLock();
        d.Toggle();
        Assert.Equal(0u, d.LeftButton(true));
        Assert.True(d.Locked);
        Assert.Equal(Up, d.LeftButton(false));
        Assert.False(d.Locked);
        // Back to normal clicks afterwards.
        Assert.Equal(Down, d.LeftButton(true));
        Assert.Equal(Up, d.LeftButton(false));
    }

    [Fact]
    public void LockingWhileButtonHeld_TakesOverThatPress()
    {
        var d = new DragLock();
        Assert.Equal(Down, d.LeftButton(true));
        Assert.Equal(0u, d.Toggle());          // already down: nothing to send
        Assert.Equal(0u, d.LeftButton(false)); // letting go of RB keeps the drag
        Assert.True(d.Locked);
        Assert.Equal(0u, d.LeftButton(true));
        Assert.Equal(Up, d.LeftButton(false)); // next click drops
        Assert.False(d.Locked);
    }

    [Fact]
    public void UnlockingWhileButtonHeld_LeavesTheButtonToThatPress()
    {
        var d = new DragLock();
        d.Toggle();
        Assert.Equal(0u, d.LeftButton(true));
        Assert.Equal(0u, d.Toggle());
        Assert.False(d.Locked);
        Assert.Equal(Up, d.LeftButton(false));
    }

    [Fact]
    public void Release_LetsGoOnlyWhenLocked()
    {
        var d = new DragLock();
        Assert.Equal(0u, d.Release());
        d.Toggle();
        Assert.Equal(Up, d.Release());
        Assert.False(d.Locked);
        Assert.Equal(0u, d.Release());
    }

    [Fact]
    public void Release_AfterTakenOverPress_StillLetsGo()
    {
        var d = new DragLock();
        d.LeftButton(true);
        d.Toggle();
        Assert.Equal(0u, d.LeftButton(false));
        Assert.Equal(Up, d.Release());
    }
}
