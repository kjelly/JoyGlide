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
}
