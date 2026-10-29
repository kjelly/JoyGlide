namespace JoyGlide;

internal sealed class PollingPerformance
{
    private readonly object _gate = new();
    private readonly double[] _samples;
    private int _next, _count;
    internal PollingPerformance(int capacity = 512) => _samples = new double[capacity];

    internal void Record(double milliseconds)
    {
        lock (_gate)
        {
            _samples[_next] = milliseconds;
            _next = (_next + 1) % _samples.Length;
            _count = Math.Min(_count + 1, _samples.Length);
        }
    }

    internal (double Mean, double P99, double Maximum) Snapshot()
    {
        lock (_gate)
        {
            if (_count == 0) return default;
            var copy = _samples.AsSpan(0, _count).ToArray();
            Array.Sort(copy);
            return (copy.Average(), copy[(int)Math.Ceiling(copy.Length * .99) - 1], copy[^1]);
        }
    }
}
