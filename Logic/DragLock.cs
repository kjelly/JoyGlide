namespace JoyGlide;

/// <summary>
/// Drag lock: keeps the left mouse button held so a drag can be steered with
/// the right stick alone, without holding RB the whole way.
///
///  - The MouseDragLock action toggles the lock.
///  - While locked, a press and release of the left-click button (RB) drops:
///    the press is absorbed and the release lets the button go.
///  - Locking while RB is already held takes over that press, so the user can
///    start a drag normally, lock it, and let go of RB.
///
/// Each method returns the mouse event to inject, or 0 for none.
/// </summary>
internal sealed class DragLock
{
    internal const string ActionName = "MouseDragLock";

    private const uint Down = 0x0002; // MOUSEEVENTF_LEFTDOWN
    private const uint Up = 0x0004;   // MOUSEEVENTF_LEFTUP

    private readonly object _gate = new();
    private bool _locked;
    private bool _buttonHeld;
    private bool _swallowRelease;

    internal bool Locked { get { lock (_gate) return _locked; } }

    /// <summary>The MouseDragLock action was pressed.</summary>
    internal uint Toggle()
    {
        lock (_gate)
        {
            if (_locked)
            {
                _locked = false;
                _swallowRelease = false;
                // If RB is down right now it owns the button again and its
                // release will let go.
                return _buttonHeld ? 0 : Up;
            }
            _locked = true;
            _swallowRelease = _buttonHeld;
            return _buttonHeld ? 0 : Down;
        }
    }

    /// <summary>The left-click button (MouseLeftClick) changed state.</summary>
    internal uint LeftButton(bool pressed)
    {
        lock (_gate)
        {
            _buttonHeld = pressed;
            if (!_locked) return pressed ? Down : Up;
            if (pressed) return 0;
            if (_swallowRelease) { _swallowRelease = false; return 0; }
            _locked = false;
            return Up;
        }
    }

    /// <summary>Mapping paused or reset: never leave the button stuck down.</summary>
    internal uint Release()
    {
        lock (_gate)
        {
            bool wasLocked = _locked;
            _locked = false;
            _swallowRelease = false;
            _buttonHeld = false;
            return wasLocked ? Up : 0;
        }
    }
}
