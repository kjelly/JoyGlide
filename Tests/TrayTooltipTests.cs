using Xunit;

namespace JoyGlide.Tests;

public class TrayTooltipTests
{
    private const string Battery = "\n電量: 100% (滿電量 (Full)) [充電中]";

    [Fact]
    public void ShortProcessNameIsKeptWhole()
    {
        string text = TrayApplicationContext.BuildTooltip("自動 (Auto)", "映射中 (Active)", "chrome", Battery);
        Assert.Contains("前景: chrome\n", text);
        Assert.EndsWith(Battery, text);
    }

    [Fact]
    public void LongProcessNameIsShortenedToFitNotifyIconLimit()
    {
        string text = TrayApplicationContext.BuildTooltip("手把 (Gamepad)", "暫停映射 (Suspended)", new string('x', 300), Battery);
        Assert.True(text.Length <= 127);
        Assert.Contains("…", text);
        Assert.EndsWith(Battery, text);
    }
}
