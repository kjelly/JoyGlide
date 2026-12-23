namespace JoyGlide;

// Polling-thread owner. A non-identity desktop color transform requires DWM
// composition on the Ally. Never replace an existing accessibility transform.
internal sealed class XboxCursorComposition(IDesktopColorEffect effect, Action<string> log) : IDisposable
{
    private static readonly float[] Identity = Matrix(1f);
    private static readonly float[] Composed = Matrix(0.9999f);
    private readonly float[] _current = new float[25];
    private bool _requested, _initialized, _owned, _unavailable;
    private long _retryAt;

    private static float[] Matrix(float rgb) =>
    [
        rgb, 0, 0, 0, 0,
        0, rgb, 0, 0, 0,
        0, 0, rgb, 0, 0,
        0, 0, 0, 1, 0,
        0, 0, 0, 0, 1
    ];

    internal void Update(bool xbox, string process, long now)
    {
        bool wanted = xbox && process is "chrome" or "kkbox";
        if (_unavailable || (wanted == _requested && (wanted || !_owned || now < _retryAt))) return;
        _requested = wanted;
        try
        {
            if (wanted)
            {
                if (_owned) return;
                _initialized = effect.Initialize();
                if (!_initialized || !effect.Read(_current) || !_current.AsSpan().SequenceEqual(Identity))
                {
                    log("[Composition] Skipped: desktop color effect unavailable or customized.");
                    Close();
                    return;
                }
                _owned = effect.Write(Composed);
                if (!_owned) Close();
                log($"[Composition] {process}: desktop transform applied={_owned}");
            }
            else if (!Restore())
            {
                if (now >= _retryAt) log("[Composition] Restore failed, retrying.");
                _retryAt = now + 250;
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            _unavailable = true;
            log($"[Composition] {e.GetType().Name}");
        }
    }

    private bool Restore()
    {
        if (_owned)
        {
            if (!effect.Read(_current)) return false;
            // A different tool may have changed the desktop while Chrome was active.
            if (_current.AsSpan().SequenceEqual(Composed))
            {
                if (!effect.Write(Identity)) return false;
                log("[Composition] Restored desktop transform.");
            }
            else log("[Composition] Left external desktop transform intact.");
            _owned = false;
        }
        Close();
        return true;
    }

    private void Close()
    {
        if (_initialized) effect.Uninitialize();
        _initialized = false;
    }

    public void Dispose()
    {
        for (int i = 0; i < 3; i++)
        {
            if (Restore()) return;
            Thread.Sleep(10);
        }
        log("[Composition] Could not verify restoration on shutdown.");
        Close();
    }
}
