using System.Collections.Generic;
using JoyGlide;
using Xunit;

public class ScopeKeysTests
{
    private static AppConfig MakeConfig()
    {
        var c = new AppConfig();
        c.ProcessGroups["browser"] = new List<string> { "chrome", "firefox", "msedge" };
        c.ProcessGroups["terminal"] = new List<string> { "windowsterminal", "wave", "tabby" };
        return c;
    }

    [Fact]
    public void GetScopeKeys_resolvesProcessThenGroup()
    {
        Program._config = MakeConfig();
        Assert.Equal(new List<string> { "chrome", "browser" }, Program.GetScopeKeys("chrome"));
        Assert.Equal(new List<string> { "wave", "terminal" }, Program.GetScopeKeys("wave"));
    }

    [Fact]
    public void GetScopeKeys_unknownProcess_isProcessOnly()
    {
        Program._config = MakeConfig();
        Assert.Equal(new List<string> { "explorer" }, Program.GetScopeKeys("explorer"));
    }

    [Fact]
    public void GetScopeKeys_empty_returnsEmpty()
    {
        Program._config = MakeConfig();
        Assert.Empty(Program.GetScopeKeys(""));
    }

    [Fact] // Matching is case-insensitive on group membership.
    public void GetScopeKeys_caseInsensitiveMembership()
    {
        Program._config = MakeConfig();
        Assert.Contains("browser", Program.GetScopeKeys("CHROME"));
    }
}
