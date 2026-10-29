namespace JoyGlide;

internal sealed class PollingShutdown
{
    private readonly ManualResetEventSlim _stopped = new(true);
    private int _requested, _cleanupStarted;
    internal bool IsRequested => Volatile.Read(ref _requested) != 0;
    internal bool TryRequest() => Interlocked.Exchange(ref _requested, 1) == 0;
    internal void PollingStarted() => _stopped.Reset();
    internal bool Wait(int milliseconds) => _stopped.Wait(milliseconds);

    internal void Complete(Action cleanup)
    {
        if (Interlocked.Exchange(ref _cleanupStarted, 1) != 0) return;
        try { cleanup(); }
        finally { _stopped.Set(); }
    }
}
