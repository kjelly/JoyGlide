namespace JoyGlide;

internal sealed class PollingHeartbeat
{
    private readonly object _gate = new();
    private long _lastProgress;
    private string _operation = "startup";
    private bool _reported;

    internal void Progress(long nowMs, string operation)
    {
        lock (_gate)
        {
            _lastProgress = nowMs;
            _operation = operation;
            _reported = false;
        }
    }

    internal string? TryReportStall(long nowMs, long timeoutMs)
    {
        lock (_gate)
        {
            if (_reported || nowMs - _lastProgress < timeoutMs) return null;
            _reported = true;
            return $"{_operation}: no progress for {nowMs - _lastProgress} ms";
        }
    }
}
