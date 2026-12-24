namespace JoyGlide;

internal sealed class GestureReleaseGate
{
    /// <summary>How long a turn may dip below the release threshold before it counts as a release.</summary>
    internal const long TurnDipMs = 30;

    private long? _belowSince;
    internal void Reset() => _belowSince = null;

    /// <summary>How long the stick has been below the release threshold, or 0 if it is not.</summary>
    internal long BelowForMs(long nowMs) => _belowSince is long since ? nowMs - since : 0;

    /// <param name="reversalDwellMs">
    /// 0 commits the moment the stick reaches the centre.  A positive value
    /// keeps the stroke alive that long instead, so a stroke that reverses
    /// through the centre is not cut in half.
    /// </param>
    internal bool ShouldCommit(double magnitude, double centerDeadzone, double releaseThreshold, long nowMs,
        long reversalDwellMs = 0)
    {
        if (magnitude >= releaseThreshold) { Reset(); return false; }
        if (magnitude < centerDeadzone && reversalDwellMs <= 0) { Reset(); return true; }
        _belowSince ??= nowMs;
        return nowMs - _belowSince.Value >= System.Math.Max(TurnDipMs, reversalDwellMs);
    }
}
