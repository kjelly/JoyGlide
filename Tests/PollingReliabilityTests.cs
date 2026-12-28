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
    private readonly InputState _buttons = Program.Buttons;
    private readonly OutputManager _output = Program.Output;
    private readonly List<string> _events = new();
    private readonly KeyTapScheduler _scheduler;
    private readonly Action<char> _charSender = Program.WheelCharSender;

    public PollingReliabilityTests()
    {
        foreach (string name in new[] { "_lastActiveProcess", "_lastOskVisible", "_mappingActive",
            "_lastResolvedMode", "_baseMode", "_layer2Active", "_lbPressStart", "_lbPressTickMs",
            "_quickActionOverlayVisible",
            "_customKeyboardOverlayVisible", "_lastLbReleaseTime", "_lbComboTriggered" })
        {
            var field = Field(name);
            _saved[field] = field.GetValue(null);
        }
        Program.Buttons = new();
        _scheduler = new((key, _, up) => _events.Add($"{key:X2}{(up ? "-" : "+")}"), () => 0, false);
        Program.Output = new(_scheduler, new(flags => { _events.Add($"mouse:{flags}"); return true; }),
            _ => { }, (x, y) => _events.Add($"wheel:{x},{y}"));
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

    public void Dispose()
    {
        Program.ReleaseMappedButtons();
        Set("_lwLatched", (ushort)0);
        Set("_lwRtLatched", false);
        Set("_swDpadLatched", false);
        Program.WheelCharSender = _charSender;
        Program.Buttons = _buttons;
        Program.Output = _output;
        _scheduler.Dispose();
        foreach (var pair in _saved) pair.Key.SetValue(null, pair.Value);
        Program._config = _config;
        Program._uiSyncContext = _context;
    }

    private static void LoadBindings()
    {
        Program._config = TestHelpers.LoadRepoConfig();
        Program._config.EnableOskRtSwitchInputMethod = false;
        Program.ParseConfigurationKeys(Program._config);
    }

    [Fact]
    public void BackReleasedWhileLbIsHeldReleasesBothOriginalKeys()
    {
        LoadBindings();
        Program.ProcessButtons(0x20, 0, 0);
        Program.ProcessButtons(0x120, 0, 0);
        Program.UpdateLayer2Hold(0x120, Environment.TickCount64 + 400);
        Assert.True(Get<bool>("_layer2Active"));
        Program.ProcessButtons(0x100, 0, 0);
        Assert.Equal(new[] { "5B+", "20+", "20-", "5B-" }, _events);
        Program.ProcessButtons(0, 0, 0);
        Assert.Equal(4, _events.Count);
    }

    [Fact]
    public void ReleasingLbBeforeStartDoesNotReleaseShiftTabTwice()
    {
        LoadBindings();
        PressLb();
        Program.UpdateLayer2Hold(0x100, 1300);
        Program.ProcessButtons(0x110, 0, 0);
        Program.ProcessButtons(0x10, 0, 0);
        Program.ProcessButtons(0, 0, 0);
        Assert.Equal(new[] { "10+", "09+", "09-", "10-" }, _events);
    }

    [Fact]
    public void SuspendKeepsGameChordUntilDisconnectAndReconnectStartsFresh()
    {
        LoadBindings();
        for (int i = 0; i < 5; i++)
        {
            Assert.Equal(0x4020, Program.ProcessGameModeCombos(0x4020));
            Program.ReleaseMappedButtons();
        }
        Assert.Equal(new[] { "12+", "52+" }, _events);
        Program.ReleaseAllButtons();
        Program.ReleaseAllButtons();
        Assert.Equal(new[] { "12+", "52+", "52-", "12-" }, _events);
        Assert.Equal(0, Program.ProcessGameModeCombos(0x20));
        Program.ProcessGameModeCombos(0x4020);
        Assert.Equal(0x20, Program.ProcessGameModeCombos(0x20));
        Assert.Equal(8, _events.Count);
    }

    [Fact]
    public void OverlappingChordsKeepAltUntilBothAreReleased()
    {
        LoadBindings();
        Program.ProcessGameModeCombos(0x4020);
        Program.ProcessGameModeCombos(0x6020);
        Program.ProcessGameModeCombos(0x2020);
        Assert.Equal(new[] { "12+", "52+", "5A+", "52-" }, _events);
        Program.ProcessGameModeCombos(0);
        Assert.Equal(new[] { "5A-", "12-" }, _events.TakeLast(2));
    }

    [Fact]
    public void ReloadReleasesOldGameKeysBeforeChangingProfiles()
    {
        LoadBindings();
        Program.ProcessGameModeCombos(0x2020);
        var next = TestHelpers.LoadRepoConfig();
        next.GameModeMappings.Clear();
        Program.QueueConfiguration(new ConfigurationSnapshot(next));
        Program.DrainInputCommands();
        Assert.Equal(new[] { "12+", "5A+", "5A-", "12-" }, _events);
        Assert.Equal(0, Program.ProcessGameModeCombos(0x2020));
    }

    [Fact]
    public void DpadScrollUsesTheConfiguredModeAndStopsOnReset()
    {
        LoadBindings();
        Program._config.EnableSmoothScroll = false;
        int delay = Program._config.DpadDebounceMs;
        Program.ProcessDpad(4, 0);
        Program.ProcessDpad(4, delay - 1);
        Assert.Empty(_events);
        Program.ProcessDpad(4, delay);
        Program.ProcessDpad(0, 100);
        Program.ProcessDpad(0, 100 + delay);
        Assert.Equal(new[] { "wheel:-120,0" }, _events);
        Program._config.EnableSmoothScroll = true;
        Program._config.SmoothScrollExcludedProcesses.Clear();
        Program.ProcessDpad(1, 200);
        Program.ProcessDpad(1, 200 + delay);
        Assert.True(Program.Output.IsScrolling);
        Program.ReleaseAllButtons();
        Assert.False(Program.Output.IsScrolling);
        Assert.Single(_events);
    }

    [Fact]
    public void MouseButtonsReleaseOnDisconnectEvenAtFullTriggerDepth()
    {
        LoadBindings();
        Program.ProcessButtons(0x200, 0, 255);
        Program.ProcessButtons(0x200, 0, 255);
        Program.ReleaseAllButtons();
        Program.ReleaseAllButtons();
        Assert.Equal(new[] { "mouse:2", "mouse:8", "mouse:4", "mouse:16" }, _events);
    }

    [Fact]
    public void OskInterceptsOnlyOneRtDownAndNormalClicksResumeAfterClose()
    {
        LoadBindings();
        Program._config.EnableOskRtSwitchInputMethod = true;
        var switches = new List<string>();
        void Rt(bool down, bool visible) => Program.ProcessButtonState("RT", down, () => visible, switches.Add);
        Rt(true, true);
        Rt(true, true);
        Rt(false, false);
        Assert.Equal(new[] { "RT" }, switches);
        Assert.Empty(_events);
        Rt(true, false);
        Rt(false, true);
        Program._config.EnableOskRtSwitchInputMethod = false;
        Rt(true, true);
        Rt(false, true);
        Assert.Single(switches);
        Assert.Equal(new[] { "mouse:8", "mouse:16", "mouse:8", "mouse:16" }, _events);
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
        Program.Buttons.Press("A", TestHelpers.Key("A"), layer2Repeat, 1000);
        Program.Buttons.StartRepeat("A", 1000);
        Assert.True(Program.Buttons.TryRepeat(1200, 200, 30, out _));
        Program.ProcessButtonState("LB", false);
        Assert.Equal(!layer2Repeat, Program.Buttons.TryRepeat(1230, 200, 30, out _));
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

    private void StartShortcutWheel()
    {
        var config = new AppConfig
        {
            EnableButtonMappings = true, EnableShortcutWheel = true, EnableHaptics = false, DpadDebounceMs = 0,
        };
        config.Layer2Mappings["DPadLeft"] = TestHelpers.Combo("undo", "Ctrl", "Z");
        config.ButtonMappings["DPadLeft"] = TestHelpers.Key("F9");
        config.ShortcutWheel["Up:Left"] = TestHelpers.Combo("close tab", "Ctrl", "W");
        config.ShortcutWheel["Up:Up"] = TestHelpers.Key("F2");
        config.ShortcutWheel["RB+Up:Up"] = TestHelpers.Key("F6");
        config.ButtonMappings["RB"] = new ButtonAction { Action = "MouseLeftClick" };
        config.Layer2Mappings["RB"] = TestHelpers.Key("F8");
        Program.ParseConfigurationKeys(config);
        Program._config = config;
        PressLb();
        Set("_layer2Active", true);
    }

    [Fact]
    public void ShortcutWheel_BeforeTheStickMoves_TheDpadIsPlainLayer2()
    {
        StartShortcutWheel();
        Program.UpdateShortcutWheel(0, 0);
        Program.ProcessButtons(0x0104, 0, 0);          // LB + D-pad left
        Assert.Equal(new[] { "11+", "5A+" }, _events);
    }

    [Fact]
    public void ShortcutWheel_OnceTheStickMoves_TheDpadRunsTheCellOfThatDirection()
    {
        StartShortcutWheel();
        Program.UpdateShortcutWheel(0, 32767);         // up
        Program.ProcessButtons(0x0104, 0, 0);          // D-pad left: close tab, tapped
        _scheduler.Flush();
        // Like every Layer 2 combo, Ctrl stays down until LB is released.
        Assert.Equal(new[] { "11+", "57+", "57-" }, _events);

        // Held: nothing more. Pressed again: once more.
        _events.Clear();
        Program.ProcessButtons(0x0104, 0, 0);
        Assert.Empty(_events);
        Program.ProcessButtons(0x0100, 0, 0);
        Program.ProcessButtons(0x0101, 0, 0);          // D-pad up: a plain key lets Ctrl go first
        Assert.Equal(new[] { "11-", "71+", "71-" }, _events);
    }

    [Fact]
    public void ShortcutWheel_WithTheStickBackInTheCentre_TheDpadNeverReachesLayer2()
    {
        StartShortcutWheel();
        Program.UpdateShortcutWheel(0, 32767);
        Program.UpdateShortcutWheel(0, 0);
        Program.ProcessButtons(0x0104, 0, 0);          // no centre cell: nothing, and no undo
        Assert.Empty(_events);
    }

    [Fact]
    public void ShortcutWheel_ADiagonalOrADirectionAlreadyHeldRunsNothing()
    {
        StartShortcutWheel();
        Program.ProcessButtons(0x0104, 0, 0);          // Layer 2 D-pad left held before the stick moves
        _scheduler.Flush();
        _events.Clear();
        Program.UpdateShortcutWheel(0, 32767);
        Program.ProcessButtons(0x0104, 0, 0);          // already held: the wheel runs nothing
        Assert.Empty(_events);

        _events.Clear();
        Program.ProcessButtons(0x0100, 0, 0);
        Program.ProcessButtons(0x0105, 0, 0);          // up + left together
        Assert.Empty(_events);
    }

    // A block with a diagonal cell: right stick pushed right.
    private void StartDiagonalBlock()
    {
        StartShortcutWheel();
        Program._config.ShortcutWheel["Right:Up"] = TestHelpers.Key("F3");
        Program._config.ShortcutWheel["Right:UpLeft"] = TestHelpers.Key("F4");
        Program.ParseConfigurationKeys(Program._config);
        Program.UpdateShortcutWheel(32767, 0);
    }

    [Fact]
    public void ShortcutWheel_ADiagonalRunsItsCellOnReleaseAndNeverItsNeighbours()
    {
        StartDiagonalBlock();
        Program.ProcessButtons(0x0101, 0, 0);          // up closes first
        Program.ProcessButtons(0x0105, 0, 0);          // then left: up + left
        Program.ProcessButtons(0x0104, 0, 0);          // up lifts first
        Assert.Empty(_events);
        Program.ProcessButtons(0x0100, 0, 0);          // released: the diagonal, once
        Assert.Equal(new[] { "73+", "73-" }, _events);
    }

    [Fact]
    public void ShortcutWheel_InABlockWithADiagonal_AStraightPressAlsoWaitsForTheRelease()
    {
        StartDiagonalBlock();
        Program.ProcessButtons(0x0101, 0, 0);
        Assert.Empty(_events);
        Program.ProcessButtons(0x0100, 0, 0);
        Assert.Equal(new[] { "72+", "72-" }, _events);
    }

    [Fact]
    public void ShortcutWheel_ADiagonalStillHeldWhenLbIsReleasedRunsNothing()
    {
        StartDiagonalBlock();
        Program.ProcessButtons(0x0105, 0, 0);
        Program.ProcessButtonState("LB", false);
        Program.ProcessButtons(0x0005, 0, 0);
        Program.ProcessButtons(0, 0, 0);
        Assert.Empty(_events);
    }

    [Fact]
    public void ShortcutWheel_InABlockWithoutDiagonals_RollingOnToADiagonalRunsNothingMore()
    {
        StartShortcutWheel();
        Program.UpdateShortcutWheel(0, 32767);
        Program.ProcessButtons(0x0101, 0, 0);          // up: F2, on the press
        Assert.Equal(new[] { "71+", "71-" }, _events);
        Program.ProcessButtons(0x0105, 0, 0);
        Program.ProcessButtons(0x0104, 0, 0);
        Program.ProcessButtons(0x0100, 0, 0);
        Assert.Equal(new[] { "71+", "71-" }, _events);
    }

    [Fact]
    public void ShortcutWheel_ADirectionStillHeldWhenLbIsReleasedDoesNotFireItsOwnMapping()
    {
        StartShortcutWheel();
        Program.UpdateShortcutWheel(0, 32767);
        Program.ProcessButtons(0x0104, 0, 0);
        _scheduler.Flush();
        Program.ProcessButtonState("LB", false);
        _events.Clear();

        Program.ProcessButtons(0x0004, 0, 0);          // still held: not F9
        Assert.Empty(_events);
        Program.ProcessButtons(0, 0, 0);
        Program.ProcessButtons(0x0004, 0, 0);
        Assert.Equal(new[] { "78+" }, _events);
    }

    [Fact]
    public void ShortcutWheel_HoldingRbRunsTheSecondPageAndNeverClicks()
    {
        StartShortcutWheel();
        Program.ProcessButtons(0x0300, 0, 0);          // before the stick moves: RB is its Layer 2 mapping
        Assert.Equal(new[] { "77+" }, _events);
        Program.ProcessButtons(0x0100, 0, 0);
        _scheduler.Flush();
        _events.Clear();

        Program.UpdateShortcutWheel(0, 32767);
        Program.ProcessButtons(0x0300, 0, 0);          // RB: the second page, nothing sent
        Assert.Empty(_events);
        Program.ProcessButtons(0x0301, 0, 0);          // RB + D-pad up
        Assert.Equal(new[] { "75+", "75-" }, _events);

        // RB still held when LB is released: no left click until it is pressed again.
        _events.Clear();
        Program.ProcessButtons(0x0200, 0, 0);
        Assert.Empty(_events);
        Program.ProcessButtons(0, 0, 0);
        Program.ProcessButtons(0x0200, 0, 0);
        Assert.Equal(new[] { $"mouse:{InputSimulator.MOUSEEVENTF_LEFTDOWN}" }, _events);
    }

    [Fact]
    public void Wheels_OnlyTheFirstStickToMoveOpensItsWheel()
    {
        StartShortcutWheel();
        Program._config.EnableLetterWheel = true;
        Program.UpdateLetterWheel(0, 32767);
        Program.UpdateShortcutWheel(0, 32767);
        Assert.True(Program._letterWheelEngaged);
        Assert.False(Program._shortcutWheelEngaged);
        Program.ProcessButtons(0x0104, 0, 0);          // the D-pad is still Layer 2
        Assert.Contains("5A+", _events);
    }

    private void StartLetterWheel()
    {
        var config = new AppConfig
        {
            EnableButtonMappings = true, EnableLetterWheel = true, EnableHaptics = false,
        };
        config.ButtonMappings["A"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Enter" };
        config.ButtonMappings["RT"] = new ButtonAction { Action = "MouseRightClick" };
        config.Layer2Mappings["B"] = TestHelpers.Combo("close", "Alt", "F4");
        Program.ParseConfigurationKeys(config);
        Program._config = config;
        Program.WheelCharSender = ch => _events.Add($"char:{ch}");
        PressLb();
        Set("_layer2Active", true);
    }

    [Fact]
    public void LetterWheel_BeforeTheStickMoves_Layer2ButtonsWorkAsUsual()
    {
        StartLetterWheel();
        Program.UpdateLetterWheel(0, 0);
        Program.ProcessButtons(0x2100, 0, 0);
        Assert.Contains("12+", _events);
        Assert.Contains("73+", _events);
    }

    [Fact]
    public void LetterWheel_OnceTheStickMoves_FaceButtonsTypeAndNeverReachLayer2()
    {
        StartLetterWheel();
        Program.UpdateLetterWheel(0, 32767);           // up: a b c d
        Program.ProcessButtons(0x2100, 0, 0);          // B
        Assert.Equal(new[] { "43+" }, _events);

        // The stick springs back while B is pressed again: Esc, not Alt+F4.
        Program.UpdateLetterWheel(0, 0);
        Program.ProcessButtons(0x0100, 0, 0);
        Program.ProcessButtons(0x2100, 0, 0);
        Assert.Equal(new[] { "43+", "43-", "1B+" }, _events);
    }

    [Fact]
    public void LetterWheel_RtTypesCapitalsAndRbTypesSymbols()
    {
        StartLetterWheel();
        Program.UpdateLetterWheel(0, 32767);
        Program.ProcessButtons(0x8100, 0, 255);        // RT + Y: a capital, and no right click
        Assert.Equal(new[] { "10+", "41+", "41-", "10-" }, _events);

        _events.Clear();
        Program.UpdateLetterWheel(0, -32767);          // down: $ & * =
        Program.ProcessButtons(0x0300, 0, 0);          // RB alone types nothing
        Program.ProcessButtons(0x8300, 0, 0);          // RB + Y
        Assert.Equal(new[] { "char:$" }, _events);
    }

    [Fact]
    public void LetterWheel_RtIsTheRightButtonAgainOnceLbIsReleased()
    {
        StartLetterWheel();
        Program.ProcessButtons(0x0100, 0, 255);        // before the stick moves: a right click
        Assert.Equal(new[] { $"mouse:{InputSimulator.MOUSEEVENTF_RIGHTDOWN}" }, _events);

        Program.UpdateLetterWheel(0, 32767);
        Program.ProcessButtons(0x0100, 0, 255);        // the wheel takes RT and lets the button go
        Assert.Equal($"mouse:{InputSimulator.MOUSEEVENTF_RIGHTUP}", _events[^1]);

        _events.Clear();
        Program.ProcessButtons(0, 0, 255);             // LB released with RT still down
        Assert.Empty(_events);
        Program.ProcessButtons(0, 0, 0);
        Program.ProcessButtons(0, 0, 255);
        Assert.Equal(new[] { $"mouse:{InputSimulator.MOUSEEVENTF_RIGHTDOWN}" }, _events);
    }

    [Fact]
    public void LetterWheel_AButtonStillHeldWhenLbIsReleasedDoesNotFireItsOwnMapping()
    {
        StartLetterWheel();
        Program.UpdateLetterWheel(0, 32767);
        Program.ProcessButtons(0x1100, 0, 0);          // A types d
        Program.ProcessButtons(0x1000, 0, 0);          // LB released, A still down
        Program.ProcessButtons(0x1000, 0, 0);
        Assert.DoesNotContain("0D+", _events);

        Program.ProcessButtons(0, 0, 0);
        Program.ProcessButtons(0x1000, 0, 0);          // a fresh press is Enter again
        Assert.Contains("0D+", _events);
    }

    [Fact]
    public void LetterWheel_AButtonAlreadyHeldWhenTheStickMovesDoesNotType()
    {
        StartLetterWheel();
        Program.UpdateLetterWheel(0, 0);
        Program.ProcessButtons(0x8100, 0, 0);          // Y held, unbound in Layer 2
        Program.UpdateLetterWheel(0, 32767);
        Program.ProcessButtons(0x8100, 0, 0);
        Assert.DoesNotContain("41+", _events);
    }

    private static void PressLb()
    {
        Set("_lbPressStart", DateTime.UtcNow);
        Set("_lbPressTickMs", 1000L);
        Program.Buttons.SetDown("LB", true);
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

    [Fact]
    public void ButtonPressedRightAfterLbUsesLayer2WithoutWaitingForTheHold()
    {
        LoadBindings();
        PressLb();
        Program.ProcessButtons(0x110, 0, 0);           // Start, well inside the 300 ms window
        Assert.True(Get<bool>("_layer2Active"));
        Program.ProcessButtons(0x10, 0, 0);
        Program.ProcessButtons(0, 0, 0);
        Assert.Equal(new[] { "10+", "09+", "09-", "10-" }, _events);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DisconnectClearsPendingAndActiveLayer2(bool active)
    {
        PressLb();
        Set("_layer2Active", active);
        Assert.Equal(1, Program.Buttons.UpdateDpad(1, 0, 0));
        Program.ReleaseAllButtons();

        Assert.False(Get<bool>("_layer2Active"));
        Assert.Equal(DateTime.MinValue, Get<DateTime>("_lbPressStart"));
        // A new diagonal must not inherit the old cardinal lock.
        Assert.Equal(5, Program.Buttons.UpdateDpad(5, 1, 0));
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
