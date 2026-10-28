using JoyGlide;
using Xunit;

public class ConfigurationSnapshotTests
{
    [Fact]
    public void DiscardRestoresEntireConfigurationAndParsedActions()
    {
        var config = TestHelpers.LoadRepoConfig();
        config.LeftStickGestures[Direction.Left] = new ButtonAction
        {
            Action = "ComboPress", VirtualKeys = new() { "Ctrl", "Tab" }, Label = "tab",
            DoubleTapAction = new() { Action = "RunProcess", Path = "tool.exe", Arguments = "--test" }
        };
        var expected = new ConfigurationSnapshot(config).Restore();
        var snapshot = new ConfigurationSnapshot(config);
        config.LeftStickGestures[Direction.Left].VirtualKeys.Clear();
        config.LeftStickGestures[Direction.Left].DoubleTapAction!.Path = "changed.exe";
        config.AppSpecificModes.Clear();
        config.GyroSensitivityX = 99;
        config.ActiveControllers.Clear();

        var restored = snapshot.Restore();
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(expected),
            System.Text.Json.JsonSerializer.Serialize(restored));
        Assert.Equal(new ushort[] { 0x11, 0x09 }, restored.LeftStickGestures[Direction.Left].ParsedVirtualKeys);
        Assert.Equal("tool.exe", restored.LeftStickGestures[Direction.Left].DoubleTapAction!.Path);
        Assert.NotEmpty(restored.ActiveKeys);
        restored.LeftStickGestures.Clear();
        Assert.NotEmpty(snapshot.Restore().LeftStickGestures);
    }
}
