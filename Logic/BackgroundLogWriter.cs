using System.Collections.Concurrent;

namespace JoyGlide;

internal sealed class BackgroundLogWriter : IDisposable
{
    private readonly BlockingCollection<string> _lines;
    private readonly Thread _worker;
    private long _dropped;
    private int _disposed;
    internal long Dropped => Interlocked.Read(ref _dropped);

    internal BackgroundLogWriter(Action<string> write, int capacity = 2048)
    {
        _lines = new BlockingCollection<string>(capacity);
        _worker = new Thread(() =>
        {
            foreach (string line in _lines.GetConsumingEnumerable())
                try { write(line); } catch { /* A failed log sink must not kill input. */ }
        }) { IsBackground = true, Name = "JoyGlide log writer" };
        _worker.Start();
    }

    internal bool TryWrite(string line)
    {
        try { if (_lines.TryAdd(line)) return true; } catch (InvalidOperationException) { }
        Interlocked.Increment(ref _dropped);
        return false;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _lines.CompleteAdding();
        // A blocked filesystem cannot prevent the application from shutting down.
        if (_worker.Join(2000)) _lines.Dispose();
    }
}
