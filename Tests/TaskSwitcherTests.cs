using JoyGlide;
using Xunit;

public class TaskSwitcherTests
{
    [Theory]
    [InlineData("XamlExplorerHostIslandWindow", true)]
    [InlineData("MultitaskingViewFrame", true)]
    [InlineData("TaskSwitcherWnd", true)]
    [InlineData("CabinetWClass", false)]
    [InlineData("", false)]
    public void RecognisesSwitcherWindowClasses(string className, bool expected)
        => Assert.Equal(expected, Program.IsTaskSwitcherClass(className));

    [Theory]
    [InlineData(100, 100, 160, 160)]   // full push lands on the switcher value
    [InlineData(250, 100, 160, 400)]   // a light push keeps its proportion
    [InlineData(250, 100, 0, 250)]     // 0 = off
    [InlineData(250, 100, 80, 250)]    // never speeds up
    [InlineData(50, 0, 160, 160)]      // no baseline to scale from: plain floor
    public void StretchKeepsStickDepthProportional(double current, double fullPush, double switcher, double expected)
        => Assert.Equal(expected, Program.StretchForTaskSwitcher(current, fullPush, switcher), 6);
}
