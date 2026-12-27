namespace JoyGlide;

partial class Program
{
    private static readonly PollingShutdown ShutdownFlow = new();

    internal static void Shutdown()
    {
        if (!ShutdownFlow.TryRequest()) return;
        bool pollingOwner = Thread.CurrentThread == _pollingThread;
        if (pollingOwner) _running = false;
        else if (_pollingThread?.IsAlive == true)
        {
            // Preserve queued settings saves before stopping their sole consumer.
            PostInputCommand(() => _running = false);
            if (!ShutdownFlow.Wait(2000))
            {
                _running = false;
                Log("[Shutdown] Polling did not stop within 2 s; releasing injected input without touching driver/state collections.");
                CleanupStep(InputSimulator.ReleaseInjectedInput, "emergency input release");
            }
        }
        else
        {
            _running = false;
            CompletePollingShutdown();
        }

        if (_keyboardHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = IntPtr.Zero;
        }
        CleanupStep(() => { _wmiWatcher?.Stop(); _wmiWatcher?.Dispose(); }, "WMI watcher");
        if (!pollingOwner) LogWriter.Dispose();
    }

    private static void CompletePollingShutdown() => ShutdownFlow.Complete(() =>
    {
        // Only the polling owner (or a caller after it has died) touches these.
        CleanupStep(() => TransitionTo(Direction.None), "stick release");
        CleanupStep(ReleaseAllButtons, "button release");
        CleanupStep(InputSimulator.ReleaseInjectedInput, "injected input release");
        CleanupStep(() => AllyGyro.Instance.Stop(), "gyro stop");
        CleanupStep(() =>
        {
            lock (_diDevices)
            {
                foreach (var device in _diDevices) CleanupStep(device.Dispose, "DirectInput device");
                _diDevices.Clear();
            }
        }, "DirectInput cleanup");
        CleanupStep(GHelper.Dispose, "G-Helper monitor");
        CleanupStep(Beeps.Dispose, "beep queue");
        CleanupStep(() =>
        {
            if (!Configuration.Stop(1200)) Log("[Shutdown] Pending settings could not be saved within the shutdown window.");
        }, "configuration flush");
        LogWriter.Dispose();
    });

    private static void CleanupStep(Action action, string step)
    {
        try { action(); }
        catch (Exception ex) { Log($"[Shutdown] {step} failed: {ex.Message}"); }
    }
}
