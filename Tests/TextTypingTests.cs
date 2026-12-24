using System.Linq;
using System.Text.Json;
using JoyGlide;
using Xunit;

public class TextTypingTests
{
    [Fact]
    public void Steps_SendCharactersAsTheyAre()
    {
        var steps = TextTyping.Steps("Hi 你好");
        Assert.Equal("Hi 你好", new string(steps.Select(s => s.Character).ToArray()));
        Assert.All(steps, s => Assert.Equal(0, s.Key));
    }

    [Fact]
    public void Steps_TurnLineBreaksAndTabsIntoKeys()
    {
        var steps = TextTyping.Steps("a\r\nb\nc\td\re");
        Assert.Equal(new ushort[] { 0, TextTyping.VkEnter, 0, TextTyping.VkEnter, 0, TextTyping.VkTab, 0, TextTyping.VkEnter, 0 },
            steps.Select(s => s.Key));
    }

    [Fact]
    public void Steps_KeepSurrogatePairsTogether_AndDropControlCharacters()
    {
        var steps = TextTyping.Steps("😀\u0001x");
        Assert.Equal("😀x", new string(steps.Select(s => s.Character).ToArray()));
    }

    [Fact]
    public void Steps_EmptyOrNullText_SendsNothing()
    {
        Assert.Empty(TextTyping.Steps(null));
        Assert.Empty(TextTyping.Steps(""));
    }

    [Fact]
    public void Steps_AreCappedInLength()
    {
        Assert.Equal(TextTyping.MaxLength, TextTyping.Steps(new string('x', TextTyping.MaxLength + 500)).Count);
    }

    [Theory]
    [InlineData("plain")]
    [InlineData("line1\nline2")]
    [InlineData("a\tb")]
    [InlineData(@"C:\new\table")]
    [InlineData("back\\\\slash\n")]
    public void EscapeThenUnescape_GivesTheSameText(string text)
    {
        string escaped = TextTyping.Escape(text);
        Assert.DoesNotContain('\n', escaped);
        Assert.DoesNotContain('\t', escaped);
        Assert.Equal(text, TextTyping.Unescape(escaped));
    }

    [Fact]
    public void Unescape_ReadsWhatAUserTypes()
    {
        Assert.Equal("您好，\n謝謝", TextTyping.Unescape(@"您好，\n謝謝"));
        Assert.Equal(@"100\%", TextTyping.Unescape(@"100\%"));   // unknown escape kept
        Assert.Equal("end\\", TextTyping.Unescape("end\\"));
    }

    [Fact]
    public void DefaultLabel_IsShortAndOnOneLine()
    {
        Assert.Equal("hello", TextTyping.DefaultLabel("hello"));
        string label = TextTyping.DefaultLabel("first line\nsecond line that is long");
        Assert.Equal(16, label.Length);
        Assert.EndsWith("…", label);
        Assert.DoesNotContain('\n', label);
    }

    [Fact]
    public void Text_RoundTripsThroughJson_AndStaysOutOfOtherActions()
    {
        var action = new ButtonAction { Action = TextTyping.ActionName, Text = "a\nb", Label = "x" };
        var back = JsonSerializer.Deserialize<ButtonAction>(JsonSerializer.Serialize(action))!;
        Assert.Equal("a\nb", back.Text);
        Assert.DoesNotContain("\"Text\"", JsonSerializer.Serialize(new ButtonAction { Action = "KeyPress" }));
    }
}
