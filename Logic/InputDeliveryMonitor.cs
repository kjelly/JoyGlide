namespace JoyGlide;

internal sealed class InputDeliveryMonitor
{
    private readonly object _gate = new();
    private long _failedCalls;
    private long _lastWarning = long.MinValue;
    internal long FailedCalls { get { lock (_gate) return _failedCalls; } }

    internal string? Record(uint requested, uint sent, int error, long nowMs)
    {
        if (requested == sent) return null;
        lock (_gate)
        {
            _failedCalls++;
            if (_lastWarning != long.MinValue && nowMs - _lastWarning < 5000) return null;
            _lastWarning = nowMs;
            return $"[InputDelivery] SendInput delivered {sent}/{requested} events; Win32Error={error}, failed calls={_failedCalls}. No automatic replay (would risk duplicate actions).";
        }
    }
}
