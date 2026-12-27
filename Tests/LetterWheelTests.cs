using System.Collections.Generic;
using System.Linq;
using JoyGlide;
using Xunit;

public class LetterWheelTests
{
    private const double Full = StickReading.FullScale;
    private const double Deadzone = 8000;

    private static IEnumerable<char> AllCells(WheelPage page) =>
        Enumerable.Range(0, LetterWheel.SectorCount).SelectMany(s => LetterWheel.Cells(page, s));

    [Fact]
    public void EverySectorHasFourCells()
    {
        foreach (WheelPage page in new[] { WheelPage.Letters, WheelPage.Shifted, WheelPage.Symbols })
            for (int s = 0; s < LetterWheel.SectorCount; s++)
                Assert.Equal(4, LetterWheel.Cells(page, s).Length);
    }

    [Fact]
    public void ThePagesTogetherCoverLettersDigitsAndEveryKeyboardSymbol()
    {
        var all = new HashSet<char>(AllCells(WheelPage.Letters)
            .Concat(AllCells(WheelPage.Shifted)).Concat(AllCells(WheelPage.Symbols)));

        const string expected = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789" +
                                "`~!@#$%^&*()-_=+[]{}\\|;:'\",.<>/?";
        Assert.All(expected, ch => Assert.Contains(ch, all));
    }

    [Fact]
    public void LettersPageHoldsTheWholeLowercaseAlphabetAndTheTerminalSymbols()
    {
        var cells = AllCells(WheelPage.Letters).ToList();
        Assert.Equal(32, cells.Distinct().Count());
        Assert.All("abcdefghijklmnopqrstuvwxyz-/.|~_", ch => Assert.Contains(ch, cells));
    }

    [Fact]
    public void CapitalsSitWhereTheirLowercaseLettersDo()
    {
        for (int s = 0; s < LetterWheel.SectorCount; s++)
        {
            string lower = LetterWheel.Cells(WheelPage.Letters, s);
            string upper = LetterWheel.Cells(WheelPage.Shifted, s);
            for (int i = 0; i < 4; i++)
                if (char.IsLetter(lower[i])) Assert.Equal(char.ToUpperInvariant(lower[i]), upper[i]);
        }
    }

    [Theory]
    [InlineData('(', ')')]
    [InlineData('[', ']')]
    [InlineData('{', '}')]
    [InlineData('<', '>')]
    public void BracketsMirrorLeftAndRightOnTheSameButton(char open, char close)
    {
        const int left = 6, right = 2;
        int button = LetterWheel.Cells(WheelPage.Symbols, left).IndexOf(open);
        Assert.True(button >= 0);
        Assert.Equal(close, LetterWheel.Cells(WheelPage.Symbols, right)[button]);
    }

    [Fact]
    public void Press_TypesTheCellForTheButton()
    {
        Assert.Equal('a', LetterWheel.Press(WheelPage.Letters, 0, WheelButton.Y).Character);
        Assert.Equal('d', LetterWheel.Press(WheelPage.Letters, 0, WheelButton.A).Character);
        Assert.Equal('D', LetterWheel.Press(WheelPage.Shifted, 0, WheelButton.A).Character);
        Assert.Equal('1', LetterWheel.Press(WheelPage.Symbols, 7, WheelButton.Y).Character);
    }

    [Fact]
    public void Press_WithTheStickCentred_SendsEditingKeys()
    {
        Assert.Equal(WheelKey.Enter, LetterWheel.Press(WheelPage.Letters, -1, WheelButton.A).Key);
        Assert.Equal(WheelKey.Escape, LetterWheel.Press(WheelPage.Letters, -1, WheelButton.B).Key);
        Assert.Equal(WheelKey.Backspace, LetterWheel.Press(WheelPage.Symbols, -1, WheelButton.X).Key);
        Assert.Equal(WheelKey.Space, LetterWheel.Press(WheelPage.Shifted, -1, WheelButton.Y).Key);
        Assert.True(LetterWheel.Press(WheelPage.Letters, -1, WheelButton.X).Repeats);
        Assert.False(LetterWheel.Press(WheelPage.Letters, -1, WheelButton.A).Repeats);
        Assert.False(LetterWheel.Press(WheelPage.Letters, 3, WheelButton.X).Repeats);
    }

    [Fact]
    public void Page_RbWinsOverRt()
    {
        Assert.Equal(WheelPage.Letters, LetterWheel.Page(rb: false, rt: false));
        Assert.Equal(WheelPage.Shifted, LetterWheel.Page(rb: false, rt: true));
        Assert.Equal(WheelPage.Symbols, LetterWheel.Page(rb: true, rt: false));
        Assert.Equal(WheelPage.Symbols, LetterWheel.Page(rb: true, rt: true));
    }

    [Theory]
    [InlineData(90, 0)]    // up
    [InlineData(45, 1)]
    [InlineData(0, 2)]     // right
    [InlineData(315, 3)]
    [InlineData(270, 4)]   // down
    [InlineData(225, 5)]
    [InlineData(180, 6)]   // left
    [InlineData(135, 7)]
    public void Sector_RunsClockwiseFromUp(double angle, int expected) =>
        Assert.Equal(expected, LetterWheel.Sector(-1, angle, Full, Deadzone));

    [Fact]
    public void Sector_NeedsADeliberatePushToStartAndHoldsUntilNearTheCentre()
    {
        double between = (LetterWheel.EnterDeflection + LetterWheel.ExitDeflection) / 2 * Full;
        Assert.Equal(-1, LetterWheel.Sector(-1, 90, between, Deadzone));
        Assert.Equal(0, LetterWheel.Sector(0, 90, between, Deadzone));
        Assert.Equal(-1, LetterWheel.Sector(0, 90, LetterWheel.ExitDeflection * Full - 500, Deadzone));
    }

    [Fact]
    public void Sector_DoesNotFlickerAtABoundary()
    {
        // 67.5° is the edge between up (0) and up-right (1).
        Assert.Equal(0, LetterWheel.Sector(0, 64, Full, Deadzone));
        Assert.Equal(1, LetterWheel.Sector(1, 71, Full, Deadzone));
        Assert.Equal(1, LetterWheel.Sector(0, 55, Full, Deadzone));
    }

    [Fact]
    public void Sector_ALargeDeadzoneRaisesBothThresholds()
    {
        Assert.Equal(-1, LetterWheel.Sector(-1, 90, 15000, 14000));
        Assert.Equal(0, LetterWheel.Sector(-1, 90, 20000, 14000));
        Assert.Equal(-1, LetterWheel.Sector(0, 90, 13000, 14000));
    }

    [Fact]
    public void TryKey_GivesLettersAndDigitsARealKey_ButNotSymbols()
    {
        Assert.True(LetterWheel.TryKey('a', out ushort vk, out bool shift));
        Assert.Equal(0x41, vk);
        Assert.False(shift);

        Assert.True(LetterWheel.TryKey('Z', out vk, out shift));
        Assert.Equal(0x5A, vk);
        Assert.True(shift);

        Assert.True(LetterWheel.TryKey('7', out vk, out shift));
        Assert.Equal(0x37, vk);
        Assert.False(shift);

        Assert.False(LetterWheel.TryKey('|', out _, out _));
    }
}
