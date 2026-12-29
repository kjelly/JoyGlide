using System.Collections.Generic;
using System.Linq;
using JoyGlide;
using Xunit;

public class KeyOverviewTests
{
    private static AppConfig Config()
    {
        var c = new AppConfig();
        c.ProcessGroups["browser"] = new List<string> { "chrome", "msedge" };
        c.ButtonMappings["A"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Enter" };
        c.ButtonMappings["LT"] = new ButtonAction { Action = "None", Label = "unused" };
        c.ButtonMappings["RB"] = new ButtonAction { Action = "MouseLeftClick", Label = "左鍵" };
        c.ButtonMappings["DPadUp"] = new ButtonAction { Action = "MouseScrollUp", Label = "向上捲動" };
        c.ButtonMappings["DPadLeftUp"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Home" };
        c.AppSpecificMappings["browser"] = new() { ["DPadLeftUp"] = new ButtonAction { Action = "ComboPress", VirtualKeys = { "Ctrl", "Shift", "Tab" } } };
        c.Layer2Mappings["A"] = new ButtonAction { Action = "ComboPress", Label = "貼上" };
        c.AppSpecificLayer2Mappings["browser"] = new() { ["A"] = new ButtonAction { Action = "ComboPress", Label = "群組貼上" } };
        c.AppSpecificLayer2Mappings["chrome"] = new() { ["A"] = new ButtonAction { Action = "ComboPress", Label = "Chrome 貼上" } };
        c.EnableStickGestures = true;
        c.RightStickGestures[Direction.Up] = new ButtonAction { Action = "KeyPress", Label = "上一頁" };
        c.RightStickGestureSequences.Add(new StickGestureSequence
        {
            Sequence = new List<Direction> { Direction.Up, Direction.Left },
            Action = new ButtonAction { Action = "CursorToTopLeft", Label = "游標到左上" },
        });
        return c;
    }

    private static KeyOverviewSection Section(List<KeyOverviewSection> s, string title) => s.Single(x => x.Title == title);
    private static KeyOverviewItem Item(KeyOverviewSection s, string key) => s.Items.Single(i => i.Key == key);

    [Fact]
    public void GlobalMappingsAreListedAndUnusedControlsAreLeftOut()
    {
        var buttons = Section(KeyOverview.Build(Config(), "notepad"), "按鍵");
        Assert.Equal(new KeyOverviewItem("A", "Enter", false), Item(buttons, "A"));
        Assert.Equal("左鍵", Item(buttons, "RB").Label);
        Assert.DoesNotContain(buttons.Items, i => i.Key == "LT");   // Action None
        Assert.DoesNotContain(buttons.Items, i => i.Key == "X");    // not mapped
        Assert.Equal("滑鼠游標", Item(buttons, "右搖桿").Label);
        Assert.Equal("方向鍵", Item(buttons, "左搖桿").Label);
    }

    [Fact]
    public void GroupOverrideReplacesTheGlobalMappingAndIsMarked()
    {
        var config = Config();
        Assert.Equal(new KeyOverviewItem("↖", "Home", false), Item(Section(KeyOverview.Build(config, "notepad"), "十字鍵"), "↖"));
        Assert.Equal(new KeyOverviewItem("↖", "Ctrl+Shift+Tab", true), Item(Section(KeyOverview.Build(config, "msedge"), "十字鍵"), "↖"));
    }

    [Fact]
    public void ProcessOverrideWinsOverItsGroup()
    {
        var config = Config();
        Assert.Equal("Chrome 貼上", Item(Section(KeyOverview.Build(config, "chrome"), "按住 LB"), "A").Label);
        Assert.Equal("群組貼上", Item(Section(KeyOverview.Build(config, "msedge"), "按住 LB"), "A").Label);
        Assert.Equal(new KeyOverviewItem("A", "貼上", false), Item(Section(KeyOverview.Build(config, "notepad"), "按住 LB"), "A"));
    }

    [Fact]
    public void StartCanCarryALayer2Mapping()
    {
        var config = Config();
        config.Layer2Mappings["Start"] = new ButtonAction { Action = "ComboPress", Label = "Shift+Tab" };
        Assert.Equal("Shift+Tab", Item(Section(KeyOverview.Build(config, "notepad"), "按住 LB"), "Start").Label);
    }

    [Fact]
    public void GesturesListSingleDirectionsThenSequences()
    {
        var right = Section(KeyOverview.Build(Config(), "notepad"), "按住 LB＋右搖桿");
        Assert.Equal(new[] { "↑", "↑←" }, right.Items.Select(i => i.Key));
        Assert.Equal("游標到左上", right.Items[1].Label);
    }

    [Fact]
    public void AppSequencesComeFirstAndUnboundGlobalOnesStillApply()
    {
        var config = Config();
        config.AppSpecificRightStickGestureSequences["browser"] = new List<StickGestureSequence>
        {
            new() { Sequence = new List<Direction> { Direction.Right, Direction.Down }, Action = new ButtonAction { Action = "ComboPress", Label = "重新整理" } },
        };
        var right = Section(KeyOverview.Build(config, "chrome"), "按住 LB＋右搖桿");
        Assert.Equal(new[] { "↑", "→↓", "↑←" }, right.Items.Select(i => i.Key));
        Assert.True(right.Items[1].AppSpecific);
        Assert.False(right.Items[2].AppSpecific);
    }

    [Fact]
    public void AppSequenceRebindingAGlobalOneIsListedOnce()
    {
        var config = Config();
        config.AppSpecificRightStickGestureSequences["browser"] = new List<StickGestureSequence>
        {
            new() { Sequence = new List<Direction> { Direction.Up, Direction.Left }, Action = new ButtonAction { Action = "ComboPress", Label = "瀏覽器專用" } },
        };
        var right = Section(KeyOverview.Build(config, "chrome"), "按住 LB＋右搖桿");
        Assert.Equal(new KeyOverviewItem("↑←", "瀏覽器專用", true), right.Items.Single(i => i.Key == "↑←"));
    }

    [Fact]
    public void GestureSectionsDisappearWhenGesturesAreOffAndEmptySectionsAreDropped()
    {
        var config = Config();
        config.EnableStickGestures = false;
        var titles = KeyOverview.Build(config, "notepad").Select(s => s.Title).ToList();
        Assert.Equal(new[] { "按鍵", "十字鍵", "按住 LB" }, titles);
    }

    [Fact]
    public void UnknownProcessFallsBackToGlobalMappings()
    {
        var sections = KeyOverview.Build(Config(), "");
        Assert.All(sections.SelectMany(s => s.Items), i => Assert.False(i.AppSpecific));
    }

    [Fact]
    public void RepoConfigProducesASheetThatFitsTheOverlay()
    {
        var sections = KeyOverview.Build(TestHelpers.LoadRepoConfig(), "chrome");
        Assert.InRange(sections.Count, 3, 5);
        Assert.All(sections, s => Assert.InRange(s.Items.Count, 1, 20));
        // AGENTS.md: the right stick is the pointer, RB left click, RT right click.
        var buttons = Section(sections, "按鍵");
        Assert.Equal("滑鼠游標", Item(buttons, "右搖桿").Label);
        Assert.Contains(buttons.Items, i => i.Key == "RB");
        Assert.Contains(buttons.Items, i => i.Key == "RT");
    }

    [Theory]
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("explorer", true)]
    [InlineData("JoyGlide", true)]
    [InlineData("ShellExperienceHost", true)]
    [InlineData("chrome", false)]
    [InlineData("windowsterminal", false)]
    public void ShellProcesses_AreNotProgramsTheUserWorksIn(string? process, bool shell)
    {
        Assert.Equal(shell, KeyOverview.IsShellProcess(process));
    }

    // In a terminal a second Esc closes the menu the first one opened, so B
    // must not repeat while it is held there. Elsewhere it still does.
    [Fact]
    public void ShippedConfig_TerminalEscapeDoesNotRepeat()
    {
        var config = TestHelpers.LoadRepoConfig();
        MappingPolicy.Enforce(config);
        var (terminal, appSpecific) = new MappingResolver(config, "tabby").Button("B");
        Assert.True(appSpecific);
        Assert.Equal(("KeyPress", "Esc", false), (terminal!.Action, terminal.VirtualKey, terminal.Turbo));
        Assert.True(new MappingResolver(config, "chrome").Button("B").action!.Turbo);
    }
}
