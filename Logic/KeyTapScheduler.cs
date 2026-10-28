namespace JoyGlide;

// One pending tap and one timer, shared by all producers. A subsequent key event
// completes the previous tap before changing keys/modifiers, so an old delayed
// release cannot release a newer press of the same key.
internal sealed class KeyTapScheduler : IDisposable
{
    private readonly object _gate = new();
    private readonly Action<ushort, bool, bool> _send;
    private readonly Func<long> _clock;
    private readonly System.Threading.Timer? _timer;
    private (ushort Key, bool Extended, long Due)? _pending;

    internal KeyTapScheduler(Action<ushort, bool, bool> send, Func<long>? clock = null, bool automatic = true)
    {
        _send = send;
        _clock = clock ?? (() => Environment.TickCount64);
        if (automatic) _timer = new System.Threading.Timer(_ => ProcessDue(), null, Timeout.Infinite, Timeout.Infinite);
    }

    internal void Key(ushort key, bool extended, bool up)
    {
        lock (_gate)
        {
            CompletePending();
            _send(key, extended, up);
        }
    }

    internal void Tap(ushort key, bool extended)
    {
        lock (_gate)
        {
            CompletePending();
            _send(key, extended, false);
            _pending = (key, extended, _clock() + 30);
            _timer?.Change(30, Timeout.Infinite);
        }
    }

    internal void ProcessDue()
    {
        lock (_gate)
        {
            if (_pending is not { } pending) return;
            long remaining = pending.Due - _clock();
            if (remaining > 0) _timer?.Change((int)Math.Min(remaining, 30), Timeout.Infinite);
            else CompletePending();
        }
    }

    internal void Flush()
    {
        lock (_gate) CompletePending();
    }

    private void CompletePending()
    {
        if (_pending is not { } pending) return;
        _pending = null;
        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        _send(pending.Key, pending.Extended, true);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            CompletePending();
            _timer?.Dispose();
        }
    }
}
