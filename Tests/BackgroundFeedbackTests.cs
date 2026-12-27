using JoyGlide;
using Xunit;

public class BackgroundFeedbackTests
{
    [Fact]
    public async Task SlowAudioIsBoundedOrderedAndRecoversFromErrors()
    {
        using var started = new ManualResetEventSlim();
        int playbackThread = 0;
        var played = new TaskCompletionSource<(int, int)>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var resume = new ManualResetEventSlim();
        using var queue = new BeepQueue((frequency, duration) =>
        {
            if (frequency == 800)
            {
                playbackThread = Environment.CurrentManagedThreadId;
                started.Set();
                resume.Wait(4000);
                throw new IOException("No audio device");
            }
            played.TrySetResult((frequency, duration));
        });
        int caller = Environment.CurrentManagedThreadId;
        try
        {
            Assert.True(queue.Enqueue(800, 250));
            Assert.True(started.Wait(3000));
            Assert.NotEqual(caller, playbackThread);
            Assert.True(queue.Enqueue(1200, 300));
            for (int i = 0; i < 7; i++) Assert.True(queue.Enqueue(1000, 200));
            Assert.False(queue.Enqueue(1000, 200));
            Assert.False(played.Task.IsCompleted);
        }
        finally { resume.Set(); }
        Assert.Equal((1200, 300), await played.Task.WaitAsync(TimeSpan.FromSeconds(3)));
        queue.Dispose();
        Assert.False(queue.Enqueue(1000, 200));
    }

    [Fact]
    public void GHelperUsesLatestHardwareCommandAndRetainsValidStatusDuringWrites()
    {
        var dir = Directory.CreateTempSubdirectory("JoyGlide-helper-");
        try
        {
            string config = Path.Combine(dir.FullName, "config.json");
            string log = Path.Combine(dir.FullName, "log.txt");
            using var monitor = new GHelperMonitor(dir.FullName);
            monitor.Refresh();
            Assert.Equal(new GHelperStatus(3, 3), monitor.Current);
            File.WriteAllText(config, "{\"controller_mode\":2}");
            File.WriteAllText(log, "Controller 1B4C|64: 5A-D1-01-01-03\r\nController 1B4C|64: 5A-D1-01-01-01\nother: 5A-D1-01-01-03\n");
            monitor.Refresh();
            Assert.Equal(new GHelperStatus(2, 1), monitor.Current);
            File.WriteAllText(config, "{");
            File.WriteAllText(log, "Controller 1B4C|64: 5A-D1-01-01-03\n" + new string('x', 4100));
            monitor.Refresh();
            Assert.Equal(new GHelperStatus(2, 1), monitor.Current);
            File.AppendAllText(log, "\nController 1B4C|64: 5A-D1-01-01-03");
            monitor.Refresh();
            Assert.Equal(new GHelperStatus(2, 3), monitor.Current);
        }
        finally { dir.Delete(true); }
    }
}
