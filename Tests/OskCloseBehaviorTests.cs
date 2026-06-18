using JoyGlide;
using Xunit;

public class OskCloseBehaviorTests
{
    [Fact] // When an OSK is already visible, the toggle path must CLOSE it,
           // not open another one. This is the regression guard for the g3m/4
           // report that pressing B inside the OSK couldn't dismiss it.
    public void ShouldCloseOsk_whenVisible()
    {
        Assert.True(Program.ShouldCloseOsk(true));
    }

    [Fact] // When no OSK is visible, the toggle path must OPEN it.
    public void ShouldCloseOsk_whenHidden()
    {
        Assert.False(Program.ShouldCloseOsk(false));
    }

    [Fact] // The shipped B override still points at ShowOSK, so the same
           // close-by-WM_CLOSE behaviour also applies to non-OSK contexts (e.g.
           // the global LStickClick -> ShowOSK binding used to summon the
           // keyboard in the first place). The OSK override only widens the
           // set of buttons that trigger this action; it does not change the
           // action itself.
    public void ShippedConfig_bOskOverride_isShowOSK()
    {
        var c = TestHelpers.LoadRepoConfig();
        Assert.Equal("ShowOSK", c.OskButtonOverrides["B"].Action);
    }

    [Fact] // When PostMessage(WM_CLOSE) returns true (legacy OSK path succeeded),
           // the Esc fallback MUST NOT fire — the OSK is already gone.
    public void ShouldTryEscapeFallback_legacyWins()
    {
        Assert.False(Program.ShouldTryEscapeFallback(true));
    }

    [Fact] // When PostMessage(WM_CLOSE) returns false (UWP TextInputHost ignored
           // the message), the Esc fallback MUST fire. This is the regression
           // guard for the g3m/4 "B can't close OSK" report.
    public void ShouldTryEscapeFallback_uwpIgnored()
    {
        Assert.True(Program.ShouldTryEscapeFallback(false));
    }
}
