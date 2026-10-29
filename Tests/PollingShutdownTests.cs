using JoyGlide;
using Xunit;

public class PollingShutdownTests
{
    [Fact]
    public void StopRequestDoesNotCleanUpCollectionsWhileTheirOwnerIsRunning()
    {
        var lifetime = new PollingShutdown();
        lifetime.PollingStarted();
        Assert.True(lifetime.TryRequest());
        Assert.False(lifetime.TryRequest());
        int cleanupThread = 0;
        using var release = new ManualResetEventSlim();
        var owner = new Thread(() =>
        {
            release.Wait();
            lifetime.Complete(() => cleanupThread = Environment.CurrentManagedThreadId);
        });
        owner.Start();
        try
        {
            Assert.False(lifetime.Wait(1));
            Assert.Equal(0, cleanupThread);
        }
        finally { release.Set(); }
        Assert.True(lifetime.Wait(2000));
        Assert.True(owner.Join(2000));
        Assert.NotEqual(Environment.CurrentManagedThreadId, cleanupThread);
        int calls = 0;
        lifetime.Complete(() => calls++);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void CleanupCompletionIsSignaledEvenWhenOneStepFails()
    {
        var lifetime = new PollingShutdown();
        lifetime.PollingStarted();
        Assert.True(lifetime.TryRequest());
        Assert.Throws<InvalidOperationException>(() => lifetime.Complete(() => throw new InvalidOperationException()));
        Assert.True(lifetime.Wait(0));
    }
}
