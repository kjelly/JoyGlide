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
    private Queue<(Action Run, int DelayAfterMs)>? _sequence;
    private readonly Queue<(Action Run, Action? Cancel)> _deferred = new();
    private Action? _sequenceCleanup;
    private long _sequenceDue;
    private readonly HashSet<(ushort Key, bool Extended)> _held = new();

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
            if (_sequence != null)
            {
                _deferred.Enqueue((() => Key(key, extended, up), up ? () =>
                {
                    if (_held.Contains((key, extended))) SendTracked(key, extended, true);
                } : null));
                return;
            }
            CompletePending();
            SendTracked(key, extended, up);
        }
    }

    internal void Tap(ushort key, bool extended)
    {
        lock (_gate)
        {
            if (_sequence != null) { _deferred.Enqueue((() => Tap(key, extended), null)); return; }
            CompletePending();
            SendTracked(key, extended, false);
            _pending = (key, extended, _clock() + 30);
            _timer?.Change(30, Timeout.Infinite);
        }
    }

    internal void ProcessDue()
    {
        lock (_gate)
        {
            if (_sequence != null)
            {
                long wait = _sequenceDue - _clock();
                if (wait > 0) _timer?.Change((int)Math.Min(wait, 30), Timeout.Infinite);
                else RunSequenceStep();
                return;
            }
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

    internal void Sequence(IReadOnlyList<(Action Run, int DelayAfterMs)> steps, Action cleanup)
    {
        lock (_gate)
        {
            if (_sequence != null) { _deferred.Enqueue((() => Sequence(steps, cleanup), null)); return; }
            CompletePending();
            _sequence = new(steps);
            _sequenceCleanup = cleanup;
            RunSequenceStep();
        }
    }

    private void RunSequenceStep()
    {
        if (_sequence == null) return;
        var step = _sequence.Dequeue();
        step.Run();
        if (_sequence.Count > 0)
        {
            _sequenceDue = _clock() + step.DelayAfterMs;
            _timer?.Change(step.DelayAfterMs, Timeout.Infinite);
            return;
        }
        _sequence = null;
        _sequenceCleanup = null;
        while (_sequence == null && _deferred.TryDequeue(out var next)) next.Run();
    }

    internal void Cancel(bool releaseHeldKeys = true)
    {
        lock (_gate)
        {
            if (_pending == null && _sequence == null && _sequenceCleanup == null && _deferred.Count == 0 &&
                (!releaseHeldKeys || _held.Count == 0)) return;
            _timer?.Change(Timeout.Infinite, Timeout.Infinite);
            _sequence = null;
            while (_deferred.TryDequeue(out var deferred)) deferred.Cancel?.Invoke();
            var cleanup = _sequenceCleanup;
            _sequenceCleanup = null;
            cleanup?.Invoke();
            CompletePending();
            // Deferred releases may belong to keys pressed before the macro.
            // Cancelling the queue must still release those injected keys.
            if (releaseHeldKeys)
                foreach (var held in _held.ToArray()) SendTracked(held.Key, held.Extended, true);
        }
    }

    private void CompletePending()
    {
        if (_pending is not { } pending) return;
        _pending = null;
        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        SendTracked(pending.Key, pending.Extended, true);
    }

    private void SendTracked(ushort key, bool extended, bool up)
    {
        _send(key, extended, up);
        if (up) _held.Remove((key, extended));
        else _held.Add((key, extended));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            Cancel();
            _timer?.Dispose();
        }
    }
}
