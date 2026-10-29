using JoyGlide;
using Xunit;

public class InputCommandQueueTests
{
    [Fact]
    public void PreviewFloodRetainsOnlyNewestSnapshotWhileConsumerIsStalled()
    {
        var queue = new InputCommandQueue();
        int applied = -1;
        int applications = 0;
        for (int i = 0; i < 10000; i++)
        {
            int value = i;
            queue.PostLatest("preview", () => { applied = value; applications++; });
        }
        Assert.Equal(1, queue.PendingCount);
        queue.Drain();
        Assert.Equal(9999, applied);
        Assert.Equal(1, applications);
    }

    [Fact]
    public void PreviewCoalescingCannotCrossExplicitSaveOrDiscard()
    {
        var queue = new InputCommandQueue();
        var applied = new List<int>();
        queue.PostLatest("preview", () => applied.Add(1));
        queue.Post(() => applied.Add(2));
        queue.PostLatest("preview", () => applied.Add(3));
        queue.PostLatest("preview", () => applied.Add(4));
        queue.Drain();
        Assert.Equal(new[] { 1, 2, 4 }, applied);
    }

    [Fact]
    public void ConcurrentProducersExecuteOnConsumerAndPreserveEachProducerOrder()
    {
        var queue = new InputCommandQueue();
        var seen = new List<(int Producer, int Sequence, int Thread)>();
        Parallel.For(0, 4, producer =>
        {
            for (int i = 0; i < 100; i++)
            {
                int sequence = i;
                queue.Post(() => seen.Add((producer, sequence, Environment.CurrentManagedThreadId)));
            }
        });
        Assert.Empty(seen);
        int consumer = Environment.CurrentManagedThreadId;
        for (int i = 0; i < 7; i++) queue.Drain();
        Assert.Equal(400, seen.Count);
        Assert.All(seen, item => Assert.Equal(consumer, item.Thread));
        for (int producer = 0; producer < 4; producer++)
            Assert.Equal(Enumerable.Range(0, 100), seen.Where(item => item.Producer == producer).Select(item => item.Sequence));
    }

    [Fact]
    public void SettingsAreNotPublishedUntilConsumerAppliesIndependentSnapshot()
    {
        var original = Program._config;
        var baseMode = Program._baseMode;
        var context = Program._uiSyncContext;
        try
        {
            Program._uiSyncContext = null;
            var draft = new ConfigurationSnapshot(original).Restore();
            draft.EnableRightStickMouse = false;
            draft.ButtonMappings["RB"] = TestHelpers.Key("A");
            Program.QueueConfiguration(new ConfigurationSnapshot(draft));
            draft.ButtonMappings.Clear();
            Assert.Same(original, Program._config);
            Program.DrainInputCommands();
            Assert.NotSame(original, Program._config);
            Assert.True(Program._config.EnableRightStickMouse);
            Assert.Equal("MouseLeftClick", Program._config.ButtonMappings["RB"].Action);
        }
        finally
        {
            Program._config = original;
            Program._baseMode = baseMode;
            Program._uiSyncContext = context;
            Program.ConfigureCalibrators();
        }
    }
}
