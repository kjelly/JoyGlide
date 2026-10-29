using JoyGlide;
using Xunit;

public class KeyTapSchedulerTests
{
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
}
