namespace JoyGlide;

internal sealed class InputCommandQueue
{
    private sealed class Command(Action action, object? key = null)
    {
        internal Action Action = action;
        internal readonly object? Key = key;
    }
    private readonly object _gate = new();
    private readonly Queue<Command> _commands = new();
    private readonly Dictionary<object, Command> _latest = new();
    internal int PendingCount { get { lock (_gate) return _commands.Count; } }

    internal void Post(Action command)
    {
        lock (_gate)
        {
            // Explicit commands are ordering fences: a later preview must not
            // replace work queued before a save/discard/restart command.
            _latest.Clear();
            _commands.Enqueue(new(command));
        }
    }

    internal void PostLatest(object key, Action action)
    {
        lock (_gate)
        {
            if (_latest.TryGetValue(key, out var existing)) existing.Action = action;
            else
            {
                var command = new Command(action, key);
                _latest[key] = command;
                _commands.Enqueue(command);
            }
        }
    }
    internal void Drain()
    {
        // Bound work per input frame even if producers keep posting.
        for (int i = 0; i < 64; i++)
        {
            Action action;
            lock (_gate)
            {
                if (!_commands.TryDequeue(out var command)) return;
                if (command.Key is { } key && _latest.TryGetValue(key, out var latest) && ReferenceEquals(latest, command))
                    _latest.Remove(key);
                action = command.Action;
            }
            action();
        }
    }
}
