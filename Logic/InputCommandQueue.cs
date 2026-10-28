using System.Collections.Concurrent;

namespace JoyGlide;

internal sealed class InputCommandQueue
{
    private readonly ConcurrentQueue<Action> _commands = new();
    internal void Post(Action command) => _commands.Enqueue(command);
    internal void Drain()
    {
        // Bound work per input frame even if producers keep posting.
        for (int i = 0; i < 64 && _commands.TryDequeue(out var command); i++) command();
    }
}
