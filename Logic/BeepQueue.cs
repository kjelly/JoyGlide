using System.Threading.Channels;

namespace JoyGlide;

internal sealed class BeepQueue : IDisposable
{
    private readonly Channel<(int Frequency, int Duration)> _queue =
        Channel.CreateBounded<(int, int)>(new BoundedChannelOptions(8) { SingleReader = true });

    internal BeepQueue(Action<int, int> play) => _ = PlayAsync(play);

    internal bool Enqueue(int frequency, int duration) => _queue.Writer.TryWrite((frequency, duration));

    private async Task PlayAsync(Action<int, int> play)
    {
        await foreach (var beep in _queue.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try { play(beep.Frequency, beep.Duration); }
            catch { /* Audio may be unavailable. */ }
        }
    }

    public void Dispose() => _queue.Writer.TryComplete();
}
