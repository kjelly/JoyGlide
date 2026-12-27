using System.Collections.Generic;
using JoyGlide;
using Xunit;

// Guards the class of bug where a new config field is added but MergeConfiguration
// forgets to copy it (so it never reaches the live _config and silently no-ops).
public class MergeConfigTests
{
    [Fact]
    public void ReloadKeepsOskPreferencesHapticsAndDeviceSettings()
    {
        var source = new AppConfig
        {
            EnableOskRtSwitchInputMethod = false,
            EnableOskAcSwitchInputMethod = true,
            EnableOskCcSwitchInputMethod = false,
            OskSwitchInputMethodVK = 0x86,
            EnableHaptics = false,
            HapticIntensity = 0.25,
            HapticKeyType = false,
            HapticSectorChange = false,
            HapticGestureStroke = false,
            HapticGestureCommit = false,
            HapticStickSnap = true,
            HapticStateToggle = false,
            EnableVerboseLogging = true,
            DInput = new() { Deadzone = 3100, AxisLT = "Slider0", AxisRT = "Slider1" }
        };
        var loaded = new AppConfig();
        ConfigurationBuilder.MergeConfiguration(TestHelpers.RoundTrip(source), loaded);
        Assert.False(loaded.EnableOskRtSwitchInputMethod);
        Assert.True(loaded.EnableOskAcSwitchInputMethod);
        Assert.False(loaded.EnableOskCcSwitchInputMethod);
        Assert.Equal(0x86u, loaded.OskSwitchInputMethodVK);
        Assert.False(loaded.EnableHaptics);
        Assert.Equal(0.25, loaded.HapticIntensity);
        Assert.False(loaded.HapticKeyType);
        Assert.False(loaded.HapticSectorChange);
        Assert.False(loaded.HapticGestureStroke);
        Assert.False(loaded.HapticGestureCommit);
        Assert.True(loaded.HapticStickSnap);
        Assert.False(loaded.HapticStateToggle);
        Assert.True(loaded.EnableVerboseLogging);
        Assert.Equal(3100, loaded.DInput.Deadzone);
        Assert.Equal("Slider0", loaded.DInput.AxisLT);
        Assert.Equal("Slider1", loaded.DInput.AxisRT);
    }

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
        var c = new AppConfig();
        ConfigurationBuilder.MergeConfiguration(loaded, c);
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
