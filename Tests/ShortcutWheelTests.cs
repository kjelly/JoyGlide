using System.Linq;
using JoyGlide;
using Xunit;

public class ShortcutWheelTests
{
    [Fact]
    public void Key_NamesTheSectorAndTheDpadDirection()
    {
        Assert.Equal("Up:Up", ShortcutWheel.Key(0, 0));
        Assert.Equal("Right:Left", ShortcutWheel.Key(2, 1));
        Assert.Equal("UpLeft:Down", ShortcutWheel.Key(7, 3));
        Assert.Equal("Center:Right", ShortcutWheel.Key(-1, 2));
        Assert.Equal("RB+Up:Left", ShortcutWheel.Key(0, 1, rb: true));
    }

    [Theory]
    [InlineData(0x0001, 0)]   // up
    [InlineData(0x0004, 1)]   // left
    [InlineData(0x0008, 2)]   // right
    [InlineData(0x0002, 3)]   // down
    [InlineData(0x0005, 4)]   // up + left
    [InlineData(0x0009, 5)]   // up + right
    [InlineData(0x0006, 6)]   // down + left
    [InlineData(0x000A, 7)]   // down + right
    [InlineData(0x0003, -1)]  // opposites are not a direction
    [InlineData(0x000D, -1)]
    [InlineData(0x0000, -1)]
    public void Pad_AcceptsOneDirectionOrADiagonal(int dpad, int expected) =>
        Assert.Equal(expected, ShortcutWheel.Pad((ushort)dpad));

    // However the two contacts of a diagonal close and open, the press means the diagonal.
    [Theory]
    [InlineData(0x0, 0x1, 0x1)]   // first contact
    [InlineData(0x1, 0x5, 0x5)]   // the second one makes it a diagonal
    [InlineData(0x5, 0x4, 0x5)]   // one lifts first: still the diagonal
    [InlineData(0x5, 0x9, 0x5)]   // rolled on to the next diagonal: the first one stands
    [InlineData(0x1, 0x3, 0x1)]   // an impossible state changes nothing
    public void Peak_KeepsTheDiagonalOnceSeen(int peak, int dpad, int expected) =>
        Assert.Equal(expected, ShortcutWheel.Peak((ushort)peak, (ushort)dpad));

    [Theory]
    [InlineData("Up:Left", true)]
    [InlineData("Center:Down", true)]
    [InlineData("RB+UpLeft:Up", true)]
    [InlineData("Up:UpLeft", true)]
    [InlineData("UpLeft:DownRight", true)]
    [InlineData("RT+Up:Up", false)]
    [InlineData("Up", false)]
    [InlineData("North:Left", false)]
    [InlineData("Up:LeftUp", false)]
    public void IsKey_RejectsNamesThatAreNotCells(string key, bool expected) =>
        Assert.Equal(expected, ShortcutWheel.IsKey(key));

    [Fact]
    public void ShortLabel_DropsTheKeyNamesInBrackets()
    {
        Assert.Equal("上一分頁", ShortcutWheel.ShortLabel(TestHelpers.Combo("上一分頁 (Ctrl+Shift+Tab)", "Ctrl", "Shift", "Tab")));
        Assert.Equal("Alt+.", ShortcutWheel.ShortLabel(TestHelpers.Combo("Alt+.", "Alt", "OemPeriod")));
        Assert.Equal("", ShortcutWheel.ShortLabel(new ButtonAction { Action = "None", Label = "x" }));
        Assert.Equal("", ShortcutWheel.ShortLabel(null));
    }

    [Fact]
    public void Resolver_AnAppCellReplacesTheGlobalOneAndNoneEmptiesIt()
    {
        var config = new AppConfig();
        config.ShortcutWheel["Right:Up"] = TestHelpers.Key("F1");
        config.ShortcutWheel["Right:Down"] = TestHelpers.Key("F2");
        config.ProcessGroups["terminal"] = new() { "wezterm" };
        config.AppSpecificShortcutWheel["terminal"] = new()
        {
            ["Right:Up"] = TestHelpers.Key("F3"),
            ["Right:Down"] = new ButtonAction { Action = "None" },
        };

        var plain = new MappingResolver(config, "notepad");
        Assert.Equal("F1", plain.Wheel(2, 0).action!.VirtualKey);
        Assert.Null(plain.Wheel(2, 1).action);

        var terminal = new MappingResolver(config, "wezterm");
        Assert.Equal(("F3", true), (terminal.Wheel(2, 0).action!.VirtualKey, terminal.Wheel(2, 0).appSpecific));
        Assert.Equal("None", terminal.Wheel(2, 3).action!.Action);
    }

    // AGENTS.md §4: what a block does to the left, its mirror does to the right.
    [Theory]
    [InlineData("Up:Left", "Ctrl+Shift+Tab", "Up:Right", "Ctrl+Tab")]
    [InlineData("Right:Left", "Alt+Left", "Right:Right", "Alt+Right")]
    public void ShippedWheel_PairsOppositesLeftAndRight(string left, string leftKeys, string right, string rightKeys)
    {
        var wheel = TestHelpers.LoadRepoConfig().ShortcutWheel;
        Assert.Equal(leftKeys, string.Join("+", wheel[left].VirtualKeys));
        Assert.Equal(rightKeys, string.Join("+", wheel[right].VirtualKeys));
    }

    [Fact]
    public void ShippedWheel_PutsEveryCursorJumpInOneBlockWithEachCornerOnItsDiagonal()
    {
        var wheel = TestHelpers.LoadRepoConfig().ShortcutWheel;
        Assert.Equal("CursorToTopLeft", wheel["UpLeft:UpLeft"].Action);
        Assert.Equal("CursorToTopRight", wheel["UpLeft:UpRight"].Action);
        Assert.Equal("CursorToBottomLeft", wheel["UpLeft:DownLeft"].Action);
        Assert.Equal("CursorToBottomRight", wheel["UpLeft:DownRight"].Action);
        Assert.Equal("CursorToWindowCenter", wheel["UpLeft:Up"].Action);
        Assert.DoesNotContain(wheel, cell => cell.Value.Action.StartsWith("CursorTo") && !cell.Key.StartsWith("UpLeft:"));
    }

    // AGENTS.md §5: a shortcut that reaches beyond the program is never placed per app.
    [Fact]
    public void ShippedWheel_HasNoSystemShortcutInAnAppCell()
    {
        var config = TestHelpers.LoadRepoConfig();
        Program.ParseConfigurationKeys(config);
        Assert.All(config.AppSpecificShortcutWheel.Values, cells =>
            Assert.All(cells.Values, cell => Assert.False(MappingPolicy.IsSystemShortcut(cell))));
        Assert.All(config.ShortcutWheel.Keys, key => Assert.True(ShortcutWheel.IsKey(key)));
    }

    [Fact]
    public void ShippedWheel_EveryCellNamesKeysTheParserKnows()
    {
        var config = TestHelpers.LoadRepoConfig();
        Program.ParseConfigurationKeys(config);
        var cells = config.ShortcutWheel.Concat(config.AppSpecificShortcutWheel.Values.SelectMany(app => app));
        Assert.All(cells, cell =>
        {
            var action = cell.Value;
            if (action.Action == "KeyPress") Assert.True(action.ParsedVirtualKey != 0, cell.Key);
            if (action.Action == "ComboPress")
                Assert.True(action.ParsedVirtualKeys.Count == action.VirtualKeys.Count && action.VirtualKeys.Count > 1, cell.Key);
        });
    }

    [Fact]
    public void ShippedWheel_TheRbPageHasTheTwelveFunctionKeysInOrderAcrossTheTop()
    {
        var wheel = TestHelpers.LoadRepoConfig().ShortcutWheel;
        var keys = new[] { "UpLeft", "Up", "UpRight" }
            .SelectMany(block => ShortcutWheel.Pads.Take(ShortcutWheel.StraightPadCount).Select(pad => wheel[$"RB+{block}:{pad}"].VirtualKey));
        Assert.Equal(Enumerable.Range(1, 12).Select(n => $"F{n}"), keys);
    }

    // The user's terminals already send Alt+Q from LB+X; the wheel must not repeat it.
    [Fact]
    public void ShippedWheel_TerminalCellsAreOnlySeenInTerminals()
    {
        var config = TestHelpers.LoadRepoConfig();
        Assert.Equal("Alt+D", string.Join("+", new MappingResolver(config, "wezterm").Wheel(4, 0, rb: true).action!.VirtualKeys));
        Assert.Equal("Ctrl+Delete", string.Join("+", new MappingResolver(config, "chrome").Wheel(4, 0, rb: true).action!.VirtualKeys));
        // Tabby has Ctrl+C on LB+B; the cell no longer repeats it, so Tabby keeps the cell.
        Assert.Equal("Alt+D", string.Join("+", new MappingResolver(config, "tabby").Wheel(4, 0, rb: true).action!.VirtualKeys));
        Assert.Equal("None", new MappingResolver(config, "tabby").Wheel(3, 3).action!.Action);
        Assert.Equal("指令列", new MappingResolver(config, "wezterm").WheelTitle(4, rb: true));
        Assert.Equal("文字", new MappingResolver(config, "chrome").WheelTitle(4, rb: true));
    }

    // Blocks whose keys are the same in every program are never placed per
    // app, so they stay where they are whatever has the focus.
    [Fact]
    public void ShippedWheel_AppCellsStayInTheBlocksThatVaryByApp()
    {
        var config = TestHelpers.LoadRepoConfig();
        var varying = new[] { "Up", "Right", "Down", "UpRight", "DownLeft", "DownRight", "RB+Down", "RB+DownRight" };
        var cells = config.AppSpecificShortcutWheel.SelectMany(app => app.Value.Keys.Select(key => (app: app.Key, key)));
        Assert.All(cells, cell => Assert.True(varying.Contains(cell.key[..cell.key.IndexOf(':')]), $"{cell.app}/{cell.key}"));
        var titles = config.AppSpecificShortcutWheelTitles.SelectMany(app => app.Value.Keys.Select(key => (app: app.Key, key)));
        Assert.All(titles, title => Assert.True(varying.Contains(title.key), $"{title.app}/{title.key}"));
    }

    // Moving by a word and deleting a word sit in one block in every program.
    [Fact]
    public void ShippedWheel_WordKeysShareOneBlockInEveryProgram()
    {
        var config = TestHelpers.LoadRepoConfig();
        string Keys(string process, int pad) =>
            string.Join("+", new MappingResolver(config, process).Wheel(4, pad, rb: true).action!.VirtualKeys);
        Assert.Equal(("Ctrl+Left", "Ctrl+Right"), (Keys("notepad", 1), Keys("notepad", 2)));
        Assert.Equal(("Ctrl+Left", "Ctrl+Right"), (Keys("chrome", 1), Keys("chrome", 2)));
        Assert.Equal(("Alt+B", "Alt+F"), (Keys("wezterm", 1), Keys("wezterm", 2)));
    }

    [Theory]
    [InlineData(0, 'C')]
    [InlineData(1, 'V')]
    [InlineData(2, 'S')]
    [InlineData(3, 'X')]
    public void TerminalTmuxBlock_ReleasesPrefixBeforeCommand(int pad, char command)
    {
        var config = TestHelpers.LoadRepoConfig();
        MappingPolicy.Enforce(config);
        Program.ParseConfigurationKeys(config);
        var terminal = new MappingResolver(config, "windowsterminal");
        Assert.Equal("tmux 指令", terminal.WheelTitle(5));
        var action = terminal.Wheel(5, pad).action!;
        Assert.Equal("TmuxCommand", action.Action);
        Assert.Equal((ushort)command, action.ParsedVirtualKey);
        Assert.False(terminal.Wheel(5, pad, rb: true).appSpecific);
        Assert.Null(new MappingResolver(config, "chrome").Wheel(5, pad).action);

        var events = new List<string>();
        using var keys = new KeyTapScheduler((key, _, up) => events.Add($"{key:X2}{(up ? "-" : "+")}"), () => 0, false);
        var output = new OutputManager(keys, new(_ => true), _ => { }, (_, _) => Assert.Fail());
        var press = new ButtonPress(action, true);
        output.TrySend(press, true);
        output.TrySend(press, false);
        keys.Flush(); // LB is still held.
        Assert.Equal(new[] { "11+", "42+", "42-", "11-", $"{(int)command:X2}+", $"{(int)command:X2}-" }, events);
    }

    // Any key can follow the prefix, a punctuation key included.
    [Theory]
    [InlineData(1, 0, 0x5A)] // tmux tools, up: z zooms the pane.
    [InlineData(3, 1, 0x4F)] // clipboard, left: o enters copy mode.
    [InlineData(3, 2, 0xDD)] // clipboard, right: ] lists the paste buffers.
    public void TerminalTmuxCells_SendAnyKeyAfterThePrefix(int sector, int pad, int key)
    {
        var config = TestHelpers.LoadRepoConfig();
        MappingPolicy.Enforce(config);
        Program.ParseConfigurationKeys(config);
        var action = new MappingResolver(config, "windowsterminal").Wheel(sector, pad).action!;
        Assert.Equal("TmuxCommand", action.Action);
        Assert.Equal((ushort)key, action.ParsedVirtualKey);
        Assert.Null(new MappingResolver(config, "chrome").Wheel(sector, pad).action);

        var events = new List<string>();
        using var keys = new KeyTapScheduler((vk, _, up) => events.Add($"{vk:X2}{(up ? "-" : "+")}"), () => 0, false);
        var output = new OutputManager(keys, new(_ => true), _ => { }, (_, _) => Assert.Fail());
        var press = new ButtonPress(action, true);
        output.TrySend(press, true);
        output.TrySend(press, false);
        keys.Flush();
        Assert.Equal(new[] { "11+", "42+", "42-", "11-", $"{key:X2}+", $"{key:X2}-" }, events);
    }

    // A cell without a key sends nothing, the prefix included.
    [Fact]
    public void TmuxCommand_WithoutAKeySendsNothing()
    {
        var events = new List<string>();
        using var keys = new KeyTapScheduler((vk, _, up) => events.Add($"{vk:X2}{(up ? "-" : "+")}"), () => 0, false);
        var output = new OutputManager(keys, new(_ => true), _ => { }, (_, _) => Assert.Fail());
        var press = new ButtonPress(new ButtonAction { Action = "TmuxCommand", VirtualKey = "" }, true);
        output.TrySend(press, true);
        output.TrySend(press, false);
        keys.Flush();
        Assert.Empty(events);
    }

    // In the user's tmux, Ctrl+B is the prefix key, Alt+, and Alt+. switch
    // windows, and Alt+H/J/K/L move between panes.
    [Fact]
    public void ShippedWheel_TerminalCellsFollowTheTmuxBindings()
    {
        var config = TestHelpers.LoadRepoConfig();
        var terminal = new MappingResolver(config, "wezterm");
        string Keys(int sector, int pad, bool rb = false) =>
            string.Join("+", terminal.Wheel(sector, pad, rb).action!.VirtualKeys);

        Assert.Equal("Alt+Oemcomma", Keys(0, 1));
        Assert.Equal("Alt+OemPeriod", Keys(0, 2));
        Assert.Equal(new[] { "Alt+K", "Alt+H", "Alt+L", "Alt+J" }, Enumerable.Range(0, 4).Select(pad => Keys(2, pad)));
        Assert.Equal("tmux 視窗", terminal.WheelTitle(0));

        var cells = Enumerable.Range(0, 2).SelectMany(page => Enumerable.Range(-1, 9).SelectMany(sector =>
            Enumerable.Range(0, 4).Select(pad => terminal.Wheel(sector, pad, page == 1).action)));
        Assert.DoesNotContain(cells, cell => cell != null && string.Join("+", cell.VirtualKeys) == "Ctrl+B");
    }

    [Fact]
    public void ShippedWheel_EveryBlockWithACellHasATitle()
    {
        var config = TestHelpers.LoadRepoConfig();
        var blocks = config.ShortcutWheel.Keys.Select(key => key[..key.IndexOf(':')]).Distinct();
        Assert.All(blocks, block => Assert.False(string.IsNullOrEmpty(config.ShortcutWheelTitles.GetValueOrDefault(block)), block));
        Assert.All(config.ShortcutWheelTitles.Keys, key => Assert.True(ShortcutWheel.IsBlockKey(key)));
    }

    // A cell sits where its meaning points: the D-pad direction is the arrow
    // key it sends, the side of the line it jumps to, the way the page turns.
    [Theory]
    [InlineData("RB+DownLeft:Up", "Up")]
    [InlineData("RB+DownLeft:Left", "Left")]
    [InlineData("RB+DownLeft:Right", "Right")]
    [InlineData("RB+DownLeft:Down", "Down")]
    [InlineData("RB+Right:Left", "Home")]
    [InlineData("RB+Right:Right", "End")]
    [InlineData("Left:Up", "Oemplus")]
    [InlineData("Left:Down", "OemMinus")]
    public void ShippedWheel_ACellSitsWhereItsMeaningPoints(string cell, string lastKey)
    {
        var action = TestHelpers.LoadRepoConfig().ShortcutWheel[cell];
        Assert.Equal(lastKey, action.VirtualKeys.Count > 0 ? action.VirtualKeys[^1] : action.VirtualKey);
    }

    [Fact]
    public void Policy_RemovesAnAppCellThatCarriesASystemShortcut()
    {
        var config = new AppConfig();
        config.AppSpecificShortcutWheel["chrome"] = new()
        {
            ["Up:Up"] = TestHelpers.Combo("switch", "Alt", "Tab"),
            ["Up:Down"] = TestHelpers.Combo("close tab", "Ctrl", "W"),
        };
        MappingPolicy.Enforce(config);
        Assert.Equal(new[] { "Up:Down" }, config.AppSpecificShortcutWheel["chrome"].Keys);
    }
}
