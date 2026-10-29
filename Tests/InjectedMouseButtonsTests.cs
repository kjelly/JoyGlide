using JoyGlide;
using Xunit;

public class InjectedMouseButtonsTests
{
    [Fact]
    public void EmergencyReleaseOnlyTouchesInjectedButtonsAndRetriesFailedUps()
    {
        var sent = new List<uint>();
        bool failUp = true;
        var mouse = new InjectedMouseButtons(flags =>
        {
            sent.Add(flags);
            return flags != InputSimulator.MOUSEEVENTF_LEFTUP || !failUp;
        });
        mouse.Send(InputSimulator.MOUSEEVENTF_LEFTDOWN);
        mouse.Send(InputSimulator.MOUSEEVENTF_LEFTUP);
        failUp = false;
        mouse.ReleaseAll();
        mouse.ReleaseAll();
        Assert.Equal(new uint[] { InputSimulator.MOUSEEVENTF_LEFTDOWN, InputSimulator.MOUSEEVENTF_LEFTUP, InputSimulator.MOUSEEVENTF_LEFTUP }, sent);
    }

    [Fact]
    public void FailedDownDoesNotCreateAnInjectedHold()
    {
        int calls = 0;
        var mouse = new InjectedMouseButtons(_ => { calls++; return false; });
        mouse.Send(InputSimulator.MOUSEEVENTF_RIGHTDOWN);
        mouse.ReleaseAll();
        Assert.Equal(1, calls);
    }
}
