namespace JoyGlide;

internal sealed class GestureReleaseGate
{
    private long? _belowSince;
    internal void Reset() => _belowSince = null;
    internal bool ShouldCommit(double magnitude, double centerDeadzone, double releaseThreshold, long nowMs)
    {
        if (magnitude < centerDeadzone) { Reset(); return true; }
        if (magnitude >= releaseThreshold) { Reset(); return false; }
        _belowSince ??= nowMs;
        return nowMs - _belowSince.Value >= 30;
    }
}
