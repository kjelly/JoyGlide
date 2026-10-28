namespace JoyGlide;

internal sealed class ControllerPollingPolicy
{
    private readonly long[] _nextProbe = new long[4];
    internal bool ShouldPoll(uint slot, long nowMs) => nowMs >= _nextProbe[slot];
    internal void Record(uint slot, bool connected, long nowMs) => _nextProbe[slot] = connected ? 0 : nowMs + 500;
    internal static uint GyroReportInterval(uint minimum, bool active) => Math.Max(minimum, active ? 10u : 100u);
}
