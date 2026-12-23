using JoyGlide;
using Xunit;

public class XboxCursorCompositionTests
{
    private sealed class Desktop : IDesktopColorEffect
    {
        public readonly float[] Matrix = Enumerable.Range(0, 25).Select(i => i % 6 == 0 ? 1f : 0f).ToArray();
        public int Starts, Stops, Writes, Reads;
        public bool FailRead, FailWrite;
        public bool Initialize() { Starts++; return true; }
        public void Uninitialize() => Stops++;
        public bool Read(float[] matrix)
        {
            Reads++;
            Matrix.CopyTo(matrix, 0);
            return !FailRead;
        }
        public bool Write(float[] matrix)
        {
            Writes++;
            if (FailWrite) return false;
            matrix.CopyTo(Matrix, 0);
            return true;
        }
    }

    [Theory]
    [InlineData(false, "chrome")]
    [InlineData(false, "kkbox")]
    [InlineData(true, "chatgpt")]
    [InlineData(true, "tabby")]
    [InlineData(true, "chromehelper")]
    [InlineData(true, "xboxpcapp")]
    [InlineData(true, "gamebar")]
    [InlineData(true, "game")]
    [InlineData(true, "")]
    public void UnrelatedForegroundDoesNoWorkAndImmediatelyRestores(bool xbox, string app)
    {
        var desktop = new Desktop();
        var before = desktop.Matrix.ToArray();
        using var guard = new XboxCursorComposition(desktop, _ => { });
        guard.Update(xbox, app, 0);
        Assert.Equal(0, desktop.Starts);
        guard.Update(true, "chrome", 10);
        Assert.NotEqual(before, desktop.Matrix);
        guard.Update(true, "kkbox", 20);
        Assert.Equal(1, desktop.Writes);
        guard.Update(xbox, app, 30);
        Assert.Equal(before, desktop.Matrix);
        Assert.Equal(1, desktop.Stops);
        for (int tick = 40; tick < 5000; tick++) guard.Update(xbox, app, tick);
        Assert.Equal(1, desktop.Starts);
        Assert.Equal(2, desktop.Writes);
    }

    [Fact]
    public void ShutdownRestoresWhenKkboxIsStillFocused()
    {
        var desktop = new Desktop();
        var before = desktop.Matrix.ToArray();
        using (var guard = new XboxCursorComposition(desktop, _ => { }))
        {
            guard.Update(true, "kkbox", 0);
            Assert.NotEqual(before, desktop.Matrix);
        }
        Assert.Equal(before, desktop.Matrix);
        Assert.Equal(1, desktop.Stops);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void RespectsExistingAndSubsequentExternalTransforms(bool existing)
    {
        var desktop = new Desktop();
        using var guard = new XboxCursorComposition(desktop, _ => { });
        if (existing) desktop.Matrix[12] = 0.5f;
        guard.Update(true, "chrome", 0);
        if (!existing) desktop.Matrix[12] = 0.5f;
        guard.Update(false, "", 10);
        Assert.Equal(0.5f, desktop.Matrix[12]);
        Assert.Equal(existing ? 0 : 1, desktop.Writes);
        Assert.Equal(1, desktop.Stops);
    }

    [Fact]
    public void TransientRestoreFailureRetriesWithoutWritingBlindly()
    {
        var desktop = new Desktop();
        using var guard = new XboxCursorComposition(desktop, _ => { });
        guard.Update(true, "chrome", 0);
        desktop.FailRead = true;
        guard.Update(true, "game", 10);
        Assert.Equal(1, desktop.Writes);
        desktop.FailRead = false;
        desktop.FailWrite = true;
        guard.Update(true, "game", 260);
        Assert.Equal(0, desktop.Stops);
        desktop.FailWrite = false;
        guard.Update(true, "game", 510);
        Assert.Equal(1, desktop.Stops);
        Assert.Equal(1f, desktop.Matrix[0]);
    }
}
