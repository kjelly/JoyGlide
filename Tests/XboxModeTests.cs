using JoyGlide;
using Xunit;

public class XboxModeTests
{
    [Fact]
    public void ReadsAtLoginThenRefreshesWithoutPollingAtControllerRate()
    {
        bool active = true;
        int probes = 0;
        var messages = new List<string>();
        var monitor = new XboxModeMonitor(() => true, () => { probes++; return active; }, messages.Add);
        Assert.True(monitor.Poll(0));
        active = false;
        Assert.True(monitor.Poll(199));
        Assert.False(monitor.Poll(200));
        Assert.False(monitor.Poll(400));
        active = true;
        Assert.True(monitor.Poll(600));
        Assert.Equal(4, probes);
        Assert.Equal(3, messages.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnavailableContractOrExportFallsBackOnce(bool contract)
    {
        int calls = 0;
        var messages = new List<string>();
        var monitor = new XboxModeMonitor(() => contract,
            () => { calls++; throw new EntryPointNotFoundException(); }, messages.Add);
        Assert.False(monitor.Poll(0));
        Assert.False(monitor.Poll(5000));
        Assert.Equal(contract ? 1 : 0, calls);
        Assert.Single(messages);
    }

    [Fact]
    public void NativeProbeCanRunOnCurrentWindows()
    {
        var messages = new List<string>();
        new XboxModeMonitor(messages.Add).Poll(0);
        Assert.Single(messages);
        Assert.StartsWith("[XboxMode]", messages[0]);
    }

    private static MappingScope Scope(string name, bool xbox = true, bool full = true,
        HelperMode mode = HelperMode.Auto, bool paused = false, string? path = null, AppConfig? config = null)
        => ForegroundPolicy.Resolve(mode, paused, xbox, name, path, config ?? new AppConfig(),
            IntPtr.Zero, _ => full);

    [Theory]
    [InlineData("xboxpcapp")]
    [InlineData("xboxpcappce")]
    [InlineData("xboxpcappft")]
    public void XboxAppOwnsAllInputsEvenWithMouseOverrides(string name)
    {
        var config = TestHelpers.LoadRepoConfig();
        config.FullscreenWhitelist.Add(name);
        config.AppSpecificModes[name] = "Mouse";
        config.AppSpecificMappings[name] = new();
        foreach (bool xbox in new[] { false, true })
        foreach (var mode in Enum.GetValues<HelperMode>())
        {
            var scope = Scope(name, xbox, mode: mode, config: config);
            Assert.Equal(MappingScope.NativeXbox, scope);
            Assert.False(scope.MapsInput());
            Assert.Equal(scope, Scope(name, xbox, full: false, mode: mode));
            Assert.Equal(scope, Scope(name, xbox, mode: mode, paused: true));
        }
    }

    [Theory]
    [InlineData("gamebar")]
    [InlineData("xboxgamebarwidgets")]
    public void GameBarRemainsSeparateFromXboxApp(string name)
    {
        Assert.Equal(MappingScope.Pointer, Scope(name));
        Assert.Equal(MappingScope.Pointer, Scope(name, full: false));
        Assert.Equal(MappingScope.Full, Scope(name, xbox: false, full: false));
        Assert.Equal(MappingScope.Full, Scope(name, mode: HelperMode.Mouse));
        Assert.Equal(MappingScope.Suspended, Scope(name, mode: HelperMode.Gamepad));
        Assert.Equal(MappingScope.Suspended, Scope(name, mode: HelperMode.Mouse, paused: true));
    }

    [Fact]
    public void HomeGameOskBrowserDesktopAndReentry()
    {
        var config = TestHelpers.LoadRepoConfig();
        Assert.Equal(MappingScope.Suspended, Scope(""));
        Assert.Equal(MappingScope.NativeXbox, Scope("xboxpcappce"));
        Assert.Equal(MappingScope.Suspended, Scope("racinggame"));
        Assert.Equal(MappingScope.Full, Scope("racinggame", mode: Program.ResolveForegroundMode("racinggame", true)));
        Assert.Equal(MappingScope.Suspended, Scope("racinggame"));
        Assert.Equal(MappingScope.NativeXbox, Scope("xboxpcappce"));
        Assert.Equal(MappingScope.Full, Scope("msedge", config: config));
        Assert.Equal(MappingScope.Full, Scope("brave", config: config));
        Assert.Equal(MappingScope.Full, Scope("explorer", xbox: false));
        Assert.Equal(MappingScope.Full, Scope("editor", xbox: false, full: false));
        Assert.Equal(MappingScope.Suspended, Scope("racinggame", xbox: false));
        Assert.Equal(MappingScope.NativeXbox, Scope("xboxpcappce"));
    }

    [Theory]
    [InlineData(@"D:\SteamLibrary\steamapps\common\Example\bin\game.exe")]
    [InlineData(@"C:\XBOXGAMES\Example\Content\game.exe")]
    public void WindowedGamesInKnownLibrariesAndExplicitOverrides(string path)
    {
        Assert.Equal(MappingScope.Suspended, Scope("game", full: false, path: path));
        Assert.Equal(MappingScope.Full, Scope("game", xbox: false, full: false, path: path));
        Assert.Equal(MappingScope.Full, Scope("game", mode: HelperMode.Mouse, path: path));
        var config = new AppConfig { FullscreenWhitelist = new() { "Game" } };
        Assert.Equal(MappingScope.Full, Scope("game", path: path, config: config));
        Assert.Equal(MappingScope.Suspended, Scope("game", mode: HelperMode.Gamepad, config: config));
    }

    [Fact]
    public void GameBarFiltersKeysAndLeftStickButKeepsMouse()
    {
        var gate = new XboxInputGate();
        var pad = new XInputNative.XINPUT_GAMEPAD
        {
            wButtons = 0xffff, bLeftTrigger = 255, bRightTrigger = 222,
            sThumbLX = 18000, sThumbLY = -14000, sThumbRX = 15000, sThumbRY = -16000
        };
        gate.Filter(ref pad, 30, MappingScope.Pointer, true);
        Assert.Equal(Program.XInputButtons["RB"], pad.wButtons);
        Assert.Equal(222, pad.bRightTrigger);
        Assert.Equal(0, pad.bLeftTrigger);
        Assert.Equal((0, 0), ((int)pad.sThumbLX, (int)pad.sThumbLY));
        Assert.Equal((15000, -16000), ((int)pad.sThumbRX, (int)pad.sThumbRY));
    }

    [Fact]
    public void HeldGameInputsRemainBlockedThroughHomeAndOskUntilRelease()
    {
        var gate = new XboxInputGate();
        var held = new XInputNative.XINPUT_GAMEPAD { wButtons = 0x1200, bRightTrigger = 255, bLeftTrigger = 255 };
        var pad = held;
        gate.Filter(ref pad, 30, MappingScope.Suspended, true);
        foreach (var scope in new[] { MappingScope.NativeXbox, MappingScope.Full, MappingScope.Full })
        {
            pad = held;
            gate.Filter(ref pad, 30, scope, true);
            Assert.Equal(0, pad.wButtons);
            Assert.Equal(0, pad.bRightTrigger);
            Assert.Equal(0, pad.bLeftTrigger);
        }
        pad = default;
        Assert.False(gate.Filter(ref pad, 30, MappingScope.Full, true));
        pad = held;
        gate.Filter(ref pad, 30, MappingScope.Full, true);
        Assert.Equal(held, pad);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void XboxAppBlocksMouseChordsAndLauncherUntilPhysicalRelease(bool xbox)
    {
        var gate = new XboxInputGate();
        var native = Scope("xboxpcapp", xbox);
        var held = new XInputNative.XINPUT_GAMEPAD
        {
            wButtons = 0xffff, bLeftTrigger = 255, bRightTrigger = 255,
            sThumbLX = short.MinValue, sThumbLY = 12000, sThumbRX = 12000, sThumbRY = short.MinValue
        };
        var pad = default(XInputNative.XINPUT_GAMEPAD);
        gate.Filter(ref pad, 30, MappingScope.Full, xbox);
        Assert.True(gate.Filter(ref pad, 30, native, xbox));
        Assert.False(gate.ShouldOpenLauncher(0x0120, native, xbox));
        foreach (var scope in new[] { native, native, MappingScope.Full, MappingScope.Full })
        {
            pad = held;
            gate.Filter(ref pad, 30, scope, xbox);
            Assert.Equal(default(XInputNative.XINPUT_GAMEPAD), pad);
            Assert.Equal(0, gate.GameButtons);
        }
        gate.Filter(ref pad, 30, MappingScope.Full, xbox);
        pad = held;
        gate.Filter(ref pad, 30, MappingScope.Full, xbox);
        Assert.Equal(held, pad);
        Assert.Equal(held.wButtons, gate.GameButtons);
    }

    [Theory]
    [InlineData("chrome")]
    [InlineData("tabby")]
    [InlineData("chatgpt")]
    public void SwitchingFromXboxHomeToAnAppAndBackInOneSession(string name)
    {
        var config = TestHelpers.LoadRepoConfig();
        var gate = new XboxInputGate();
        var pad = default(XInputNative.XINPUT_GAMEPAD);
        foreach (var process in new[] { "xboxpcapp", name, "xboxpcapp" })
        {
            var scope = Scope(process, config: config);
            Assert.True(gate.Filter(ref pad, 30, scope, true));
            Assert.Equal(process == name, scope.MapsInput());
            Assert.Equal(process == name, gate.ShouldOpenLauncher(0x0120, scope, true));
            pad.wButtons = 0x6020;
            pad.bRightTrigger = 200;
            gate.Filter(ref pad, 30, scope, true);
            Assert.Equal(process == name ? 0x6020 : 0, gate.GameButtons);
            Assert.Equal(process == name ? 200 : 0, pad.bRightTrigger);
            pad = default;
        }
    }

    [Fact]
    public void FreshInputWorksImmediatelyAfterLeavingXboxHome()
    {
        var gate = new XboxInputGate();
        var pad = default(XInputNative.XINPUT_GAMEPAD);
        gate.Filter(ref pad, 30, MappingScope.NativeXbox, true);
        var fresh = new XInputNative.XINPUT_GAMEPAD
        {
            wButtons = 0x0200, bRightTrigger = 222, sThumbLX = 17000, sThumbRY = -16000
        };
        pad = fresh;
        gate.Filter(ref pad, 30, MappingScope.Full, true);
        Assert.Equal(fresh, pad);
    }

    [Theory]
    [InlineData("gamebar")]
    [InlineData("chrome")]
    [InlineData("tabby")]
    [InlineData("chatgpt")]
    public void LauncherChordIsGlobalAndFiresOnlyOnFreshViewPress(string process)
    {
        var scope = Scope(process, config: TestHelpers.LoadRepoConfig());
        var gate = new XboxInputGate();
        const ushort lb = 0x0100, view = 0x0020, chord = lb | view;
        var pad = new XInputNative.XINPUT_GAMEPAD { wButtons = lb };
        gate.Filter(ref pad, 30, scope, true);
        Assert.True(gate.ShouldOpenLauncher(chord, scope, true));
        Assert.False(gate.ShouldOpenLauncher(chord, scope, false));
        Assert.False(gate.ShouldOpenLauncher(chord | 0x0010, scope, true));
        Assert.False(gate.ShouldOpenLauncher(view | 0x4000, scope, true));
        Assert.False(gate.ShouldOpenLauncher(view | 0x2000, scope, true));
        pad.wButtons = chord;
        gate.Filter(ref pad, 30, scope, true);
        Assert.False(gate.ShouldOpenLauncher(chord, scope, true));
        pad.wButtons = view;
        gate.Filter(ref pad, 30, scope, true);
        Assert.False(gate.ShouldOpenLauncher(chord, scope, true));
    }

    [Fact]
    public void LauncherCannotOpenFromGameOrHeldButtonsOnReturn()
    {
        var gate = new XboxInputGate();
        var pad = new XInputNative.XINPUT_GAMEPAD { wButtons = 0x0100 };
        gate.Filter(ref pad, 30, MappingScope.Suspended, true);
        Assert.False(gate.ShouldOpenLauncher(0x0120, MappingScope.Suspended, true));
        Assert.False(gate.ShouldOpenLauncher(0x0120, MappingScope.Pointer, true));
        gate.Filter(ref pad, 30, MappingScope.Pointer, true);
        Assert.False(gate.ShouldOpenLauncher(0x0120, MappingScope.Pointer, true));
    }

    [Fact]
    public void CancellingWhileHoldingViewDoesNotFireBackBOnReturn()
    {
        var gate = new XboxInputGate();
        var pad = new XInputNative.XINPUT_GAMEPAD { wButtons = 0x2020 };
        gate.Filter(ref pad, 30, MappingScope.Launcher, true);
        Assert.Equal(0, gate.GameButtons);
        gate.Filter(ref pad, 30, MappingScope.Pointer, true);
        Assert.Equal(0, gate.GameButtons);
        pad = default;
        gate.Filter(ref pad, 30, MappingScope.Pointer, true);
        pad.wButtons = 0x2020;
        gate.Filter(ref pad, 30, MappingScope.Pointer, true);
        Assert.Equal(0x2020, gate.GameButtons);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MenuKeepsNavigationAndMouseButDoesNotTypeIntoNextApp(bool stayInXbox)
    {
        var gate = new XboxInputGate();
        var pad = default(XInputNative.XINPUT_GAMEPAD);
        gate.Filter(ref pad, 30, MappingScope.Pointer, true);
        pad.wButtons = 0x0120;
        Assert.True(gate.Filter(ref pad, 30, MappingScope.Launcher, true));
        var held = new XInputNative.XINPUT_GAMEPAD
        {
            wButtons = 0x1208, sThumbLX = 21000, sThumbRX = -12500, bRightTrigger = 200
        };
        pad = held;
        gate.Filter(ref pad, 30, MappingScope.Launcher, true);
        Assert.Equal(held, pad);
        Assert.True(gate.Filter(ref pad, 30, MappingScope.Full, stayInXbox));
        Assert.Equal(0, pad.wButtons);
        Assert.Equal(0, pad.sThumbLX);
        Assert.Equal(0, pad.bRightTrigger);
        Assert.Equal(held.sThumbRX, pad.sThumbRX);
        pad = default;
        gate.Filter(ref pad, 30, MappingScope.Full, stayInXbox);
        pad = held;
        gate.Filter(ref pad, 30, MappingScope.Full, stayInXbox);
        Assert.Equal(held, pad);
    }

    [Fact]
    public void LauncherAppsKeepFullMappingAndRespectExplicitModes()
    {
        var config = TestHelpers.LoadRepoConfig();
        Assert.Contains("chatgpt", new AppConfig().FullscreenWhitelist);
        Assert.Contains("chatgpt", config.FullscreenWhitelist);
        Assert.Equal(MappingScope.Full, Scope("chatgpt", xbox: false, config: config));
        foreach (var app in XboxLauncher.CreateActions())
        {
            var name = app.Label.ToLowerInvariant();
            Assert.Equal(MappingScope.Full, Scope(name, config: config));
            Assert.Equal(MappingScope.Suspended, Scope(name, mode: HelperMode.Gamepad, config: config));
        }
    }
}
