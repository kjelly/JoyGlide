using JoyGlide;
using Xunit;

public class KeyTapSchedulerTests
{
    [Fact]
    public void ButtonCleanupPreservesIndependentHeldDirectionAndCompletesPendingTap()
    {
        var events = new List<(ushort, bool)>();
        using var scheduler = new KeyTapScheduler((key, _, up) => events.Add((key, up)), () => 0, false);
        scheduler.Key(37, true, false); // Left-stick direction, independently enabled.
        scheduler.Tap(65, false);
        scheduler.Cancel(releaseHeldKeys: false);
        scheduler.Cancel(releaseHeldKeys: false);
        Assert.Equal(new (ushort, bool)[] { (37, false), (65, false), (65, true) }, events);
        scheduler.Key(37, true, true);
        Assert.Equal(((ushort)37, true), events.Last());
    }

    [Fact]
    public void ScopedCancellationStillCompletesAnAlreadyRequestedRelease()
    {
        var events = new List<bool>();
        using var scheduler = new KeyTapScheduler((_, _, up) => events.Add(up), () => 0, false);
        scheduler.Key(37, true, false);
        scheduler.Sequence(new (Action, int)[] { (() => { }, 15), (() => { }, 0) }, () => { });
        scheduler.Key(37, true, true);
        scheduler.Cancel(releaseHeldKeys: false);
        Assert.Equal(new[] { false, true }, events);
    }

    [Fact]
    public void MacroWaitsWithoutBlockingAndDefersOtherKeysUntilModifiersAreReleased()
    {
        long now = 0;
        var events = new List<string>();
        using var scheduler = new KeyTapScheduler((key, _, up) => events.Add($"{key}:{up}"), () => now, false);
        scheduler.Sequence(new (Action, int)[]
        {
            (() => events.Add("WinDown"), 15), (() => events.Add("SpaceDown"), 15),
            (() => events.Add("SpaceUp"), 15), (() => events.Add("WinUp"), 0)
        }, () => events.Add("Cleanup"));
        scheduler.Key(65, false, false);
        Assert.Equal(new[] { "WinDown" }, events);
        for (now = 15; now <= 45; now += 15) scheduler.ProcessDue();
        Assert.Equal(new[] { "WinDown", "SpaceDown", "SpaceUp", "WinUp", "65:False" }, events);
        scheduler.Sequence(new (Action, int)[] { (() => { }, 15), (() => events.Add("Unexpected"), 0) }, () => events.Add("Cleanup"));
        scheduler.Cancel();
        now = 100;
        scheduler.ProcessDue();
        Assert.Contains("Cleanup", events);
        Assert.Equal("65:True", events.Last());
        Assert.DoesNotContain("Unexpected", events);
    }

    [Fact]
    public void CancellingMacroCannotLoseADeferredReleaseForAnAlreadyHeldKey()
    {
        var events = new List<bool>();
        using var scheduler = new KeyTapScheduler((_, _, up) => events.Add(up), () => 0, false);
        scheduler.Key(65, false, false);
        scheduler.Sequence(new (Action, int)[] { (() => { }, 15), (() => { }, 0) }, () => { });
        scheduler.Key(65, false, true);
        scheduler.Cancel();
        Assert.Equal(new[] { false, true }, events);
    }

    [Fact]
    public void RapidTapsCannotReleaseANewerHeldKey()
    {
        long now = 0;
        var events = new List<(ushort, bool)>();
        using var scheduler = new KeyTapScheduler((key, _, up) => events.Add((key, up)), () => now, false);
        scheduler.Tap(9, false);
        now = 10;
        scheduler.Tap(9, false);
        now = 15;
        scheduler.Key(9, false, false);
        now = 100;
        scheduler.ProcessDue();
        Assert.Equal(new (ushort, bool)[] { (9, false), (9, true), (9, false), (9, true), (9, false) }, events);
    }

    [Fact]
    public void ModifierReleaseCompletesActionBeforeReleasingModifier()
    {
        var events = new List<(ushort, bool)>();
        using var scheduler = new KeyTapScheduler((key, _, up) => events.Add((key, up)), () => 0, false);
        scheduler.Key(0x12, false, false);
        scheduler.Tap(9, false);
        scheduler.Key(0x12, false, true);
        Assert.Equal(new (ushort, bool)[] { (0x12, false), (9, false), (9, true), (0x12, true) }, events);
    }

    [Fact]
    public void TapReleasesOnceAtDeadlineAndFlushCancelsOldDeadline()
    {
        long now = 0;
        var events = new List<bool>();
        using var scheduler = new KeyTapScheduler((_, _, up) => events.Add(up), () => now, false);
        scheduler.Tap(9, false);
        now = 29;
        scheduler.ProcessDue();
        Assert.Single(events);
        now = 30;
        scheduler.ProcessDue();
        scheduler.ProcessDue();
        Assert.Equal(new[] { false, true }, events);
        scheduler.Tap(9, false);
        scheduler.Flush();
        now = 100;
        scheduler.ProcessDue();
        Assert.Equal(new[] { false, true, false, true }, events);
    }

    // G-Helper injects the left Alt with the extended-key flag, which a window books as
    // the right Alt and may never see released. Letting go of Alt or Ctrl therefore
    // lets go of the right-hand key as well; nothing else is touched.
    [Theory]
    [InlineData(0x12, 0xA5)] // Alt
    [InlineData(0xA4, 0xA5)] // left Alt
    [InlineData(0x11, 0xA3)] // Ctrl
    [InlineData(0xA2, 0xA3)] // left Ctrl
    [InlineData(0xA5, 0)]    // the right keys are released as themselves
    [InlineData(0xA3, 0)]
    [InlineData(0x10, 0)]    // Shift tells left from right by scan code, not by the flag
    [InlineData(0x5B, 0)]
    [InlineData(0x51, 0)]
    public void ReleasingAltOrCtrlAlsoReleasesTheRightHandKey(int key, int twin) =>
        Assert.Equal((ushort)twin, InputSimulator.RightTwin((ushort)key));

    // Hook flags: 0x01 extended, 0x10 injected, 0x20 Alt held, 0x80 key up.
    [Theory]
    [InlineData(0xA4, 0x31, true)]   // G-Helper's Alt going down
    [InlineData(0xA4, 0x91, true)]   // ... and up
    [InlineData(0xA2, 0x11, true)]   // the same mistake with Ctrl
    [InlineData(0xA4, 0x30, false)]  // JoyGlide's own Alt has no extended flag
    [InlineData(0xA4, 0x21, false)]  // not injected: leave the keyboard alone
    [InlineData(0xA5, 0x31, false)]  // a right Alt is meant to be extended
    [InlineData(0xA3, 0x11, false)]
    [InlineData(0x12, 0x31, false)]  // the generic Alt with the flag means the right one
    [InlineData(0x5B, 0x11, false)]  // the Windows keys are always extended
    [InlineData(0x26, 0x11, false)]  // and so are the arrows
    public void OnlyAnInjectedLeftAltOrCtrlWithTheExtendedFlagIsRewritten(int key, int flags, bool rewrite) =>
        Assert.Equal(rewrite, InputSimulator.IsMislabelledLeftModifier((uint)key, (uint)flags));
}
