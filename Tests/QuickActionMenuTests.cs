using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using JoyGlide;
using Xunit;

public class QuickActionMenuTests
{
    private static ButtonAction Key(string label) => new() { Action = "KeyPress", VirtualKey = label, Label = label };

    private static ButtonAction Sub(string label, params ButtonAction[] items) =>
        new() { Action = "Submenu", Label = label, Items = items.ToList() };

    private static QuickActionMenu Sample() => new(new List<ButtonAction>
    {
        Key("A"),
        Sub("功能鍵", Key("F1"), Key("F2"), Sub("更多", Key("F13"))),
        Key("B"),
    });

    [Fact]
    public void Move_WrapsAroundInBothDirections()
    {
        var m = Sample();
        m.Move(-1);
        Assert.Equal(2, m.Selected);
        m.Move(1);
        Assert.Equal(0, m.Selected);
        m.Move(-7);
        Assert.Equal(2, m.Selected);
    }

    [Fact]
    public void Choose_OnAPlainItem_ReturnsItAndStaysPut()
    {
        var m = Sample();
        Assert.Equal("A", m.Choose()!.Label);
        Assert.Equal(0, m.Depth);
    }

    [Fact]
    public void Choose_OnASubmenu_EntersItInsteadOfRunningAnything()
    {
        var m = Sample();
        m.Move(1);
        Assert.Null(m.Choose());
        Assert.Equal(1, m.Depth);
        Assert.Equal(new[] { "F1", "F2", "更多" }, m.Items.Select(i => i.Label));
        Assert.Equal(0, m.Selected);
        Assert.Equal(new[] { "功能鍵" }, m.Path);
    }

    [Fact]
    public void Back_ReturnsToTheParentWithItsSelectionRestored()
    {
        var m = Sample();
        m.Move(1); m.Choose();          // into 功能鍵
        m.Move(2); m.Choose();          // into 更多
        Assert.Equal(new[] { "功能鍵", "更多" }, m.Path);
        Assert.Equal("F13", m.Choose()!.Label);

        Assert.True(m.Back());
        Assert.Equal(2, m.Selected);
        Assert.True(m.Back());
        Assert.Equal(1, m.Selected);
        Assert.Equal(0, m.Depth);
        Assert.False(m.Back());         // top level: the caller closes the menu
    }

    [Fact]
    public void EmptySubmenu_DoesNothing()
    {
        var m = new QuickActionMenu(new List<ButtonAction> { Sub("空的"), new() { Action = "Submenu", Label = "沒有 Items" } });
        Assert.Null(m.Choose());
        Assert.Equal(0, m.Depth);
        m.Move(1);
        Assert.Null(m.Choose());
        Assert.Equal(0, m.Depth);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(4, 2)]
    [InlineData(9, 3)]
    [InlineData(12, 4)]
    [InlineData(35, 5)]
    public void Columns_StayBetweenTwoAndFive(int count, int columns)
    {
        Assert.Equal(columns, QuickActionMenu.ColumnsFor(count));
    }

    [Fact]
    public void Items_RoundTripThroughJson_AndStayOutOfPlainActions()
    {
        string json = JsonSerializer.Serialize(Sub("功能鍵", Key("F1")));
        var back = JsonSerializer.Deserialize<ButtonAction>(json)!;
        Assert.Equal("F1", back.Items![0].Label);
        Assert.DoesNotContain("\"Items\"", JsonSerializer.Serialize(Key("A")));
    }

    [Fact]
    public void KeysInsideSubmenus_AreParsed()
    {
        var sub = Sub("功能鍵", Key("F1"), Sub("更多", new ButtonAction
        {
            Action = "ComboPress", VirtualKeys = new List<string> { "Ctrl", "C" }, Label = "複製",
        }));
        Program.ParseButtonAction(sub);
        Assert.Equal(0x70, sub.Items![0].ParsedVirtualKey);
        Assert.Equal(new ushort[] { 0x11, 0x43 }, sub.Items[1].Items![0].ParsedVirtualKeys);
    }
}
