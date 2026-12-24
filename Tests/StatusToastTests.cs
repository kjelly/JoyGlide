using JoyGlide;
using Xunit;

public class StatusToastTests
{
    private static readonly StatusToastKey Active = new(ToastKind.Active, false);
    private static readonly StatusToastKey AutoPaused = new(ToastKind.Paused, false);
    private static readonly StatusToastKey ManualPaused = new(ToastKind.Paused, true);
    private static readonly StatusToastKey Pointer = new(ToastKind.PointerOnly, false);

    [Theory]
    [InlineData(true, false, "Active")]
    [InlineData(true, true, "PointerOnly")]
    [InlineData(false, false, "Paused")]
    [InlineData(false, true, "Paused")]
    public void KindFollowsMappingState(bool mappingActive, bool pointerOnly, string expected) =>
        Assert.Equal(expected, StatusToast.KindOf(mappingActive, pointerOnly).ToString());

    [Fact]
    public void StartupStateIsNotAnnounced()
    {
        var tracker = new StatusToastTracker();
        Assert.False(tracker.Update(Active, 0));
        Assert.False(tracker.Update(Active, 5000));
    }

    [Fact]
    public void AutomaticChangeIsShownOnceItHasSettled()
    {
        var tracker = new StatusToastTracker();
        tracker.Update(Active, 0);
        Assert.False(tracker.Update(AutoPaused, 1000));
        Assert.False(tracker.Update(AutoPaused, 1000 + StatusToastTracker.SettleMs - 1));
        Assert.True(tracker.Update(AutoPaused, 1000 + StatusToastTracker.SettleMs));
        Assert.False(tracker.Update(AutoPaused, 5000));     // shown once, not repeated
    }

    [Fact]
    public void BriefFlickerDuringAFocusChangeIsNotShown()
    {
        var tracker = new StatusToastTracker();
        tracker.Update(Active, 0);
        Assert.False(tracker.Update(AutoPaused, 1000));
        Assert.False(tracker.Update(Active, 1100));          // back before it settled
        Assert.False(tracker.Update(Active, 5000));
        // A later pause starts its own settle period.
        Assert.False(tracker.Update(AutoPaused, 6000));
        Assert.True(tracker.Update(AutoPaused, 6000 + StatusToastTracker.SettleMs));
    }

    [Fact]
    public void PausingAndResumingByHandIsShownImmediately()
    {
        var tracker = new StatusToastTracker();
        tracker.Update(Active, 0);
        Assert.True(tracker.Update(ManualPaused, 1000));
        Assert.True(tracker.Update(Active, 1010));
    }

    [Fact]
    public void EveryKindOfChangeIsAnnounced()
    {
        var tracker = new StatusToastTracker();
        tracker.Update(Active, 0);
        long t = 0;
        foreach (var key in new[] { Pointer, AutoPaused, Active })
        {
            tracker.Update(key, t += 1000);
            Assert.True(tracker.Update(key, t += StatusToastTracker.SettleMs));
        }
    }

    [Fact]
    public void WordingNamesTheReasonForAPause()
    {
        Assert.Equal("映射已啟用", StatusToast.Describe(Active, "chrome", true).Title);
        Assert.Equal("僅游標模式", StatusToast.Describe(Pointer, "gamebar", true).Title);

        var game = StatusToast.Describe(AutoPaused, "eldenring", true);
        Assert.Equal("映射已暫停", game.Title);
        Assert.Contains("eldenring", game.Detail);

        Assert.Contains("Xbox", StatusToast.Describe(AutoPaused, "xboxpcapp", true).Detail);
        Assert.Contains("Start+Back", StatusToast.Describe(ManualPaused, "chrome", true).Detail);
        Assert.DoesNotContain("Start+Back", StatusToast.Describe(ManualPaused, "chrome", false).Detail);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void UnknownProcessStillGetsADetailLine(string? process) =>
        Assert.NotEqual("", StatusToast.Describe(AutoPaused, process, true).Detail);
}
