using JoyGlide;
using Xunit;

public class BackgroundLogWriterTests
{
    [Fact]
    public void SlowDiskDoesNotBlockProducerAndShutdownDrainsAcceptedLines()
    {
        using var entered = new ManualResetEventSlim();
        using var unblock = new ManualResetEventSlim();
        var written = new List<string>();
        var writer = new BackgroundLogWriter(line =>
        {
            entered.Set();
            Assert.True(unblock.Wait(2000));
            written.Add(line);
        }, capacity: 1);
        try
        {
            Assert.True(writer.TryWrite("first"));
            Assert.True(entered.Wait(2000));
            Assert.True(writer.TryWrite("second"));
            Assert.False(writer.TryWrite("overflow"));
            Assert.Equal(1, writer.Dropped);
        }
        finally { unblock.Set(); writer.Dispose(); }
        writer.Dispose(); // UI shutdown and owner completion may both drain it.
        Assert.Equal(new[] { "first", "second" }, written);
    }
}
