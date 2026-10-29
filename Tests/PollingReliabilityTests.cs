using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using JoyGlide;
using Xunit;

public sealed class PollingReliabilityTests : IDisposable
{
    private readonly Dictionary<FieldInfo, object?> _saved = new();
    private readonly AppConfig _config = Program._config;
    private readonly SynchronizationContext? _context = Program._uiSyncContext;
    private readonly Dictionary<string, bool> _buttons;

    public PollingReliabilityTests()
    {
        foreach (string name in new[] { "_lastActiveProcess", "_lastOskVisible", "_mappingActive",
            "_lastResolvedMode", "_baseMode", "_layer2Active", "_lbPressStart", "_lbPressTickMs",
            "_dpadLockedDirection", "_l2TaskSwitcherOpen", "_quickActionOverlayVisible",
            "_customKeyboardOverlayVisible", "_repeatingButtonName", "_repeatingButtonLayer2",
            "_buttonIsRepeating", "_lastLbReleaseTime", "_lbComboTriggered" })
        {
            var field = Field(name);
            _saved[field] = field.GetValue(null);
        }
        _buttons = new Dictionary<string, bool>(Buttons);
        Buttons.Clear();
        Program._config = new AppConfig { EnableButtonMappings = true, EnableStickGestures = true };
        Program._uiSyncContext = null;
        Program._mappingActive = true;
        Set("_layer2Active", false);
        Set("_lbPressStart", DateTime.MinValue);
        Set("_quickActionOverlayVisible", false);
        Set("_customKeyboardOverlayVisible", false);
    }

    private static FieldInfo Field(string name) => typeof(Program).GetField(name,
        BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
    private static void Set(string name, object value) => Field(name).SetValue(null, value);
    private static T Get<T>(string name) => (T)Field(name).GetValue(null)!;
    private static Dictionary<string, bool> Buttons => Get<Dictionary<string, bool>>("_prevButtonStates");

    public void Dispose()
    {
        Buttons.Clear();
        foreach (var pair in _buttons) Buttons[pair.Key] = pair.Value;
        foreach (var pair in _saved) pair.Key.SetValue(null, pair.Value);
        Program._config = _config;
        Program._uiSyncContext = _context;
    }

    [Fact]
    public void StableOskFramesPublishOnlyOneTrayUpdate()
    {
        Set("_lastActiveProcess", "editor");
        Set("_lastOskVisible", false);
        Program._lastResolvedMode = HelperMode.Auto;
        var context = new CountingContext();
        Program._uiSyncContext = context;

        for (int i = 0; i < 500; i++)
            Program.UpdateMappingStatus("editor", true, true, HelperMode.Mouse);

        Assert.Equal(1, context.Posts);
        Assert.Equal("editor", Get<string>("_lastActiveProcess"));

        // Closing the OSK and changing apps must still publish real changes.
        Program.UpdateMappingStatus("editor", false, true, HelperMode.Auto);
        Program.UpdateMappingStatus("browser", false, true, HelperMode.Auto);
        Assert.Equal(3, context.Posts);
    }

    [Fact]
    public void QuickActionDoesNotClearInputStateOnTheUiProducerThread()
    {
        Set("_layer2Active", true);
        var action = new ButtonAction { Action = "ShowCustomKeyboard" };
        Program.QueueQuickAction(action);
        action.Action = "None";
        Assert.True(Get<bool>("_layer2Active"));
        Program.DrainInputCommands();
        Assert.False(Get<bool>("_layer2Active"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LbReleaseStopsOnlyRepeatsThatBelongToLayer2(bool layer2Repeat)
    {
        PressLb();
        Set("_layer2Active", true);
        Set("_repeatingButtonName", "A");
        Set("_repeatingButtonLayer2", layer2Repeat);
        Set("_buttonIsRepeating", true);
        typeof(Program).GetMethod("ProcessButtonState", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { "LB", false });
        Assert.Equal(layer2Repeat ? null : "A", Get<string?>("_repeatingButtonName"));
        Assert.Equal(!layer2Repeat, Get<bool>("_buttonIsRepeating"));
        Assert.False(Get<bool>("_layer2Active"));
    }

    [Theory]
    [InlineData(HelperMode.Auto)]
    [InlineData(HelperMode.Gamepad)]
    public void OskKeepsTranslationActiveAndRestoresProfileOnClose(HelperMode baseMode)
    {
        Program._baseMode = baseMode;
        Program._config.AppSpecificModes["osk"] = "Gamepad";
        Assert.Equal(HelperMode.Mouse, Program.ResolveForegroundMode("osk", true));
        Assert.Equal(HelperMode.Gamepad, Program.ResolveForegroundMode("osk", false));
        Assert.Equal(baseMode, Program.ResolveForegroundMode("editor", false));
    }

    private static void PressLb()
    {
        Set("_lbPressStart", DateTime.UtcNow);
        Set("_lbPressTickMs", 1000L);
        Buttons["LB"] = true;
    }

    [Fact]
    public void LbHoldActivatesAt300msOnlyWhilePhysicallyHeld()
    {
        PressLb();
        Program.UpdateLayer2Hold(0x0100, 1299);
        Assert.False(Get<bool>("_layer2Active"));
        Program.UpdateLayer2Hold(0, 1400);
        Assert.False(Get<bool>("_layer2Active"));
        Program.UpdateLayer2Hold(0x0100, 1400);
        Assert.True(Get<bool>("_layer2Active"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisconnectClearsPendingAndActiveLayer2(bool active)
    {
        PressLb();
        Set("_layer2Active", active);
        Set("_dpadLockedDirection", (ushort)1);
        Program.ReleaseAllButtons();

        Assert.False(Get<bool>("_layer2Active"));
        Assert.Equal(DateTime.MinValue, Get<DateTime>("_lbPressStart"));
        Assert.Equal((ushort)0, Get<ushort>("_dpadLockedDirection"));
        // A later poll/reconnect cannot revive the old LB hold.
        Program.UpdateLayer2Hold(0x0100, 2000, short.MinValue);
        Assert.False(Get<bool>("_layer2Active"));
    }

    [Theory]
    [InlineData(short.MinValue, 0, 0, 0)]
    [InlineData(0, short.MinValue, 0, 0)]
    [InlineData(0, 0, short.MinValue, 0)]
    [InlineData(0, 0, 0, short.MinValue)]
    public void FullNegativeStickDeflectionDoesNotAbortInput(short lx, short ly, short rx, short ry)
    {
        PressLb();
        Program.UpdateLayer2Hold(0, 1010, lx, ly, rx, ry);
        Assert.False(Get<bool>("_layer2Active"));
        Program.UpdateLayer2Hold(0x0100, 1010, lx, ly, rx, ry);
        Assert.True(Get<bool>("_layer2Active"));
    }

    private sealed class CountingContext : SynchronizationContext
    {
        public int Posts;
        public override void Post(SendOrPostCallback callback, object? state) => Posts++;
    }
}
