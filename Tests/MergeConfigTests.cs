using System.Collections.Generic;
using JoyGlide;
using Xunit;

// Guards the class of bug where a new config field is added but MergeConfiguration
// forgets to copy it (so it never reaches the live _config and silently no-ops).
public class MergeConfigTests
{
    [Fact]
    public void MergeConfiguration_copiesGesturesGroupsAndMappings()
    {
        var source = new AppConfig();
        source.EnableStickGestures = true;
        source.Layer2Mappings["A"] = TestHelpers.Combo("paste", "Ctrl", "V");
        source.LeftStickGestures[Direction.Up] = TestHelpers.Combo("newtab", "Ctrl", "T");
        source.RightStickGestures[Direction.Down] = TestHelpers.Combo("paste", "Ctrl", "V");
        source.LeftStickGestureSequences.Add(new StickGestureSequence
        {
            Sequence = new List<Direction> { Direction.Down, Direction.Right },
            Action = TestHelpers.Combo("reopen", "Ctrl", "Shift", "T"),
        });
        source.AppSpecificLeftStickGestures["terminal"] = new()
        {
            [Direction.Left] = TestHelpers.Combo("prevtab", "Ctrl", "Shift", "Tab"),
        };
        source.ProcessGroups["browser"] = new List<string> { "chrome", "firefox" };
        source.ActiveControllers = new List<string> { "XInput #1", "Switch Pro (HID)" };

        // Mimic the load path: deserialize a fresh copy, merge into a clean _config.
        var loaded = TestHelpers.RoundTrip(source);
        Program._config = new AppConfig();
        Program.MergeConfiguration(loaded);

        var c = Program._config;
        Assert.True(c.EnableStickGestures);
        Assert.True(c.Layer2Mappings.ContainsKey("A"));
        Assert.True(c.LeftStickGestures.ContainsKey(Direction.Up));
        Assert.True(c.RightStickGestures.ContainsKey(Direction.Down));
        Assert.Single(c.LeftStickGestureSequences);
        Assert.True(c.AppSpecificLeftStickGestures.ContainsKey("terminal"));
        Assert.Equal(new List<string> { "chrome", "firefox" }, c.ProcessGroups["browser"]);
        Assert.Equal(new List<string> { "XInput #1", "Switch Pro (HID)" }, c.ActiveControllers);
    }
}
