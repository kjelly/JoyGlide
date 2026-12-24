using System;
using System.IO;
using JoyGlide;
using Xunit;

public class StartupShortcutTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "JoyGlideTests_" + Guid.NewGuid().ToString("N"));
    private readonly string _exe;

    public StartupShortcutTests()
    {
        Directory.CreateDirectory(_folder);
        _exe = Path.Combine(_folder, "app", "JoyGlide.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(_exe)!);
        File.WriteAllText(_exe, "");
    }

    public void Dispose()
    {
        try { Directory.Delete(_folder, true); } catch { }
    }

    private string Startup => Path.Combine(_folder, "Startup");

    [Fact]
    public void Enable_CreatesAShortcutToTheExecutable()
    {
        Assert.False(StartupShortcut.IsEnabled(Startup, _exe));
        var made = StartupShortcut.Enable(Startup, _exe);
        Assert.Single(made);
        Assert.Equal(StartupShortcut.ShortcutName, Path.GetFileName(made[0]));
        Assert.True(StartupShortcut.SamePath(StartupShortcut.ReadTarget(made[0]), _exe));
        Assert.True(StartupShortcut.IsEnabled(Startup, _exe));
    }

    [Fact]
    public void Enable_ReusesAShortcutTheUserMade()
    {
        StartupShortcut.Enable(Startup, _exe);
        string custom = Path.Combine(Startup, "JoyGlide.exe - 捷徑.lnk");
        File.Move(Path.Combine(Startup, StartupShortcut.ShortcutName), custom);

        var found = StartupShortcut.Enable(Startup, _exe);
        Assert.Equal(new[] { custom }, found);
        Assert.Single(Directory.GetFiles(Startup));
    }

    [Fact]
    public void Disable_RemovesOnlyShortcutsToThisExecutable()
    {
        string other = Path.Combine(_folder, "app", "Other.exe");
        File.WriteAllText(other, "");
        StartupShortcut.Enable(Startup, other);
        File.Move(Path.Combine(Startup, StartupShortcut.ShortcutName), Path.Combine(Startup, "Other.lnk"));
        StartupShortcut.Enable(Startup, _exe);

        Assert.Equal(1, StartupShortcut.Disable(Startup, _exe));
        Assert.False(StartupShortcut.IsEnabled(Startup, _exe));
        Assert.True(StartupShortcut.IsEnabled(Startup, other));
        Assert.Equal(0, StartupShortcut.Disable(Startup, _exe));
    }

    [Fact]
    public void IsEnabled_IgnoresShortcutsWindowsHasSwitchedOff()
    {
        StartupShortcut.Enable(Startup, _exe);
        Assert.False(StartupShortcut.IsEnabled(Startup, _exe, name => name == StartupShortcut.ShortcutName));
        Assert.True(StartupShortcut.IsEnabled(Startup, _exe, _ => false));
    }

    [Fact]
    public void MissingFolder_IsSimplyNotEnabled()
    {
        Assert.False(StartupShortcut.IsEnabled(Path.Combine(_folder, "nope"), _exe));
        Assert.Equal(0, StartupShortcut.Disable(Path.Combine(_folder, "nope"), _exe));
    }

    [Theory]
    [InlineData(new byte[] { 2, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 6, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 3, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 7, 0, 0, 0 }, true)]
    [InlineData(new byte[0], false)]
    [InlineData(null, false)]
    public void ApprovalFlag_OddFirstByteMeansOff(byte[]? value, bool disabled)
    {
        Assert.Equal(disabled, StartupShortcut.IsApprovalDisabled(value));
    }
}
