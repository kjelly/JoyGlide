namespace JoyGlide;

// The polling thread owns mapped keys and mouse buttons. All producers use
// the same scheduler so a pending tap finishes before a modifier changes.
internal sealed class OutputManager(KeyTapScheduler keys, InjectedMouseButtons mouse,
    Action<bool> dragChanged, Action<int, int> wheel)
{
    private readonly HashSet<ushort> _modifiers = new();
    private readonly Dictionary<ushort, int> _owners = new();
    private readonly DragLock _drag = new();
    private readonly SmoothScroller _scroll = new();
    internal bool IsScrolling => _scroll.IsActive;
    internal bool TaskSwitcherOpen { get; private set; }

    private static bool Extended(ushort key) => key is >= 33 and <= 46 or 91 or 92;

    internal void Hold(ushort key, bool extended)
    {
        int count = _owners.GetValueOrDefault(key);
        _owners[key] = count + 1;
        if (count == 0) keys.Key(key, extended, false);
    }

    internal void Release(ushort key, bool extended)
    {
        if (!_owners.TryGetValue(key, out int count)) return;
        if (count > 1) _owners[key] = count - 1;
        else
        {
            keys.Key(key, extended, true);
            _owners.Remove(key);
        }
    }

    internal void RepeatKey(ushort key, bool? extended = null) => keys.Key(key, extended ?? Extended(key), false);

    /// <summary>A key pressed and let go at once, optionally under Shift (the letter wheel).</summary>
    internal void Tap(ushort key, bool shift = false)
    {
        const ushort Shift = 0x10;
        // A Shift some mapping already holds stays down; it is not ours to release.
        bool ownShift = shift && !_owners.ContainsKey(Shift);
        if (ownShift) keys.Key(Shift, false, false);
        keys.Tap(key, Extended(key));
        if (ownShift) keys.Key(Shift, false, true);
    }

    internal void RepeatCombo(ButtonPress press)
    {
        ushort key = press.Mapping.ParsedVirtualKeys[^1];
        if (press.Layer2) keys.Tap(key, Extended(key));
        else
        {
            keys.Key(key, Extended(key), true);
            keys.Key(key, Extended(key), false);
        }
    }

    internal bool TrySend(ButtonPress press, bool down)
    {
        var action = press.Mapping;
        if (action.Action.Equals("KeyPress", StringComparison.OrdinalIgnoreCase))
        {
            var key = action.ParsedVirtualKey;
            if (down) Hold(key, Extended(key));
            else Release(key, Extended(key));
        }
        else if (action.Action.Equals("TmuxCommand", StringComparison.OrdinalIgnoreCase))
        {
            // The prefix must end before the command, even while LB stays down.
            if (down && (Keys)action.ParsedVirtualKey is Keys.C or Keys.P or Keys.N or Keys.X or Keys.S or Keys.V)
            {
                TapLayer2([(ushort)Keys.ControlKey, (ushort)Keys.B]);
                ReleaseLayer2();
                Tap(action.ParsedVirtualKey);
            }
        }
        else if (action.Action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase))
        {
            var combo = action.ParsedVirtualKeys;
            if (combo.Count == 0) return true;
            if (press.Layer2)
            {
                if (down) TapLayer2(combo);
            }
            else if (down)
            {
                foreach (var key in combo) Hold(key, Extended(key));
            }
            else
            {
                for (int i = combo.Count - 1; i >= 0; i--) Release(combo[i], Extended(combo[i]));
            }
        }
        else if (action.Action.Equals("MouseLeftClick", StringComparison.OrdinalIgnoreCase))
        {
            bool locked = _drag.Locked;
            SendMouse(_drag.LeftButton(down));
            if (locked != _drag.Locked) dragChanged(_drag.Locked);
        }
        else if (action.Action.Equals(DragLock.ActionName, StringComparison.OrdinalIgnoreCase))
        {
            if (down)
            {
                SendMouse(_drag.Toggle());
                dragChanged(_drag.Locked);
            }
        }
        else if (action.Action.Equals("MouseRightClick", StringComparison.OrdinalIgnoreCase))
            SendMouse(down ? InputSimulator.MOUSEEVENTF_RIGHTDOWN : InputSimulator.MOUSEEVENTF_RIGHTUP);
        else if (action.Action.Equals("MouseMiddleClick", StringComparison.OrdinalIgnoreCase))
            SendMouse(down ? InputSimulator.MOUSEEVENTF_MIDDLEDOWN : InputSimulator.MOUSEEVENTF_MIDDLEUP);
        else return false;
        return true;
    }

    internal void Scroll(int x, int y, bool down, bool smooth, long now, int step)
    {
        // Release even if the foreground no longer uses smooth scrolling.
        if (!down) _scroll.Release(x, y);
        else if (smooth) _scroll.Press(x, y, now, step);
        else wheel(x * SmoothScroller.Notch, y * SmoothScroller.Notch);
    }

    internal void TickScroll(long now, AppConfig config, double speed)
    {
        var (x, y) = _scroll.Tick(now, config.SmoothScrollStep, config.SmoothScrollStartSpeed,
            config.SmoothScrollMaxSpeed, config.SmoothScrollAccelMs, speed);
        if (x != 0 || y != 0) wheel(x, y);
    }

    private void SendMouse(uint flags)
    {
        if (flags != 0) mouse.Send(flags);
    }

    private void TapLayer2(List<ushort> combo)
    {
        var modifiers = combo.GetRange(0, combo.Count - 1);
        foreach (var key in _modifiers.Except(modifiers).ToArray())
        {
            Release(key, Extended(key));
            _modifiers.Remove(key);
        }
        foreach (var key in modifiers)
            if (_modifiers.Add(key)) Hold(key, Extended(key));

        ushort last = combo[^1];
        keys.Tap(last, Extended(last));
        TaskSwitcherOpen = last == 0x09 && _modifiers.Any(k => k is 0x12 or 0xA4 or 0xA5);
    }

    internal void ReleaseLayer2()
    {
        keys.Flush();
        foreach (var key in _modifiers) Release(key, Extended(key));
        _modifiers.Clear();
        TaskSwitcherOpen = false;
    }

    internal void CancelPending() => keys.Cancel(releaseHeldKeys: false);

    internal void Reset(bool includeGame)
    {
        _scroll.Stop();
        var up = _drag.Release();
        if (up != 0)
        {
            SendMouse(up);
            dragChanged(false);
        }
        if (!includeGame) return;
        _owners.Clear();
        keys.Cancel();
        mouse.ReleaseAll();
    }
}
