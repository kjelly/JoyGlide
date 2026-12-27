using JoyGlide;
using Xunit;

public class InputStateTests
{
    [Fact]
    public void DoubleTapRetainsTheResolvedActionAndResetClearsHistory()
    {
        var input = new InputState();
        var key = TestHelpers.Key("Enter");
        key.DoubleTapAction = TestHelpers.Key("Space");
        Assert.Same(key, input.Press("A", key, false, 100).Mapping);
        input.Release("A", 200, out _);
        var second = input.Press("A", key, true, 599);
        Assert.Same(key.DoubleTapAction, second.Mapping);
        Assert.True(input.Release("A", 600, out var released));
        Assert.Equal(second, released);
        Assert.Same(key, input.Press("A", key, false, 1000).Mapping);
        input.Release("A", 1001, out _);
        input.Reset((_, _) => Assert.Fail("Already released"), true);
        Assert.Same(key, input.Press("A", key, false, 1002).Mapping);
    }

    [Fact]
    public void TurboUsesOriginalLayerAndMinimumChordIntervals()
    {
        var input = new InputState();
        var combo = TestHelpers.Combo("copy", "Ctrl", "C");
        var original = input.Press("Y", combo, true, 1000);
        input.StartRepeat("Y", 1000);
        Assert.False(input.TryRepeat(1399, 20, 10, out _));
        Assert.True(input.TryRepeat(1400, 20, 10, out var press));
        Assert.Equal(original, press);
        Assert.False(input.TryRepeat(1499, 20, 10, out _));
        Assert.True(input.TryRepeat(1500, 20, 10, out _));
        input.Release("Y", 1550, out _);
        Assert.False(input.TryRepeat(1600, 20, 10, out _));
    }

    [Fact]
    public void SuspendedMenuOpensOncePerPressAndRearmsOnDisconnect()
    {
        var input = new InputState();
        Assert.True(input.AlwaysChanged(0x100, true));
        input.Reset((_, _) => { }, false);
        Assert.False(input.AlwaysChanged(0x100, true));
        Assert.True(input.AlwaysChanged(0x100, false));
        Assert.True(input.AlwaysChanged(0x100, true));
        input.Reset((_, _) => { }, true);
        Assert.True(input.AlwaysChanged(0x100, true));
    }

    [Fact]
    public void ChangingLayer2CombosReleasesStaleModifiersBeforeTheNextTap()
    {
        var events = new List<string>();
        using var scheduler = new KeyTapScheduler((key, _, up) => events.Add($"{key:X2}{(up ? "-" : "+")}"), () => 0, false);
        var output = new OutputManager(scheduler, new(_ => true), _ => { }, (_, _) => Assert.Fail());
        var config = TestHelpers.LoadRepoConfig();
        Program.ParseConfigurationKeys(config);
        void Tap(string name)
        {
            var press = new ButtonPress(config.Layer2Mappings[name], true);
            output.TrySend(press, true);
            output.TrySend(press, false);
        }
        Tap("Y");
        Tap("X");
        Tap("Start");
        output.ReleaseLayer2();
        Assert.Equal(new[] { "11+", "43+", "43-", "58+", "58-", "11-", "10+", "09+", "09-", "10-" }, events);
    }

    [Fact]
    public void DragLockSurvivesLbReleaseButDisconnectDropsItExactlyOnce()
    {
        var flags = new List<uint>();
        var states = new List<bool>();
        using var keys = new KeyTapScheduler((_, _, _) => Assert.Fail("Unexpected key"), () => 0, false);
        var output = new OutputManager(keys, new(f => { flags.Add(f); return true; }), states.Add, (_, _) => Assert.Fail());
        var drag = new ButtonPress(TestHelpers.LoadRepoConfig().Layer2Mappings["RB"], true);
        output.TrySend(drag, true);
        output.ReleaseLayer2();
        output.TrySend(drag, false);
        Assert.Single(flags);
        output.Reset(true);
        output.Reset(true);
        Assert.Equal(new[] { InputSimulator.MOUSEEVENTF_LEFTDOWN, InputSimulator.MOUSEEVENTF_LEFTUP }, flags);
        Assert.Equal(new[] { true, false }, states);
    }
}
