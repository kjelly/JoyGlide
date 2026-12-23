using System.Runtime.InteropServices;

namespace JoyGlide;

// Owned by the controller thread. Read immediately at login and periodically
// thereafter, including when no controller is connected or Explorer isn't up.
internal sealed class XboxModeMonitor
{
    private const string Contract = "api-ms-win-gaming-experience-l1-1-0";
    private readonly Func<bool> _available;
    private readonly Func<bool> _active;
    private readonly Action<string> _log;
    private long _nextCheck;
    private bool? _last;

    internal XboxModeMonitor(Action<string> log)
        : this(() => IsApiSetImplemented(Contract), IsGamingFullScreenExperienceActive, log) { }

    internal XboxModeMonitor(Func<bool> available, Func<bool> active, Action<string> log)
        => (_available, _active, _log) = (available, active, log);

    internal bool Poll(long nowMs)
    {
        if (nowMs < _nextCheck) return _last == true;
        _nextCheck = nowMs + 200;
        try
        {
            if (_last == null && !_available())
                return Unavailable("API set not implemented");

            bool active = _active();
            if (_last != active) _log($"[XboxMode] Active={active}");
            _last = active;
            return active;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return Unavailable(ex.GetType().Name);
        }
    }

    private bool Unavailable(string reason)
    {
        _nextCheck = long.MaxValue;
        _last = false;
        _log($"[XboxMode] {reason}. Using desktop detection.");
        return false;
    }

    [DllImport("api-ms-win-core-apiquery-l2-1-0.dll", ExactSpelling = true, CharSet = CharSet.Ansi)]
    private static extern bool IsApiSetImplemented(string contract);

    [DllImport(Contract + ".dll", ExactSpelling = true)]
    private static extern bool IsGamingFullScreenExperienceActive();
}
