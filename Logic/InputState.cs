namespace JoyGlide;

// Capture the execution mode on the down edge. The foreground, profile and
// LB state can all change before the corresponding up edge arrives.
internal readonly record struct ButtonPress(ButtonAction Mapping, bool Layer2);

internal sealed class InputState
{
    private readonly HashSet<string> _down = new();
    private readonly Dictionary<string, ButtonPress> _buttons = new();
    private readonly Dictionary<string, long> _lastRelease = new();
    private readonly Dictionary<int, ButtonPress> _game = new();
    private readonly DpadDebouncer _dpad = new();
    private ushort _lockedDirection;
    private ushort _consumed;
    private ushort _alwaysDown;
    private string? _repeatButton;
    private long _repeatTick;
    private bool _repeating;

    // Unlike normal buttons the desktop menu is still available in suspended
    // mode. Preserve its edge detector across ordinary per-frame resets.
    internal bool AlwaysChanged(ushort mask, bool pressed)
    {
        if (((_alwaysDown & mask) != 0) == pressed) return false;
        _alwaysDown ^= mask;
        return true;
    }

    /// <param name="lockCardinal">False for the shortcut wheel, which decides
    /// itself whether a second direction turns a press into a diagonal.</param>
    internal ushort UpdateDpad(ushort buttons, long now, int debounceMs, bool lockCardinal = true)
    {
        ushort direction = _dpad.Update(buttons, now, debounceMs);
        if (!lockCardinal)
        {
            _lockedDirection = 0;
            return direction;
        }
        // Keep the first cardinal while it is still held, ignoring thumb
        // wobble. A diagonal pressed directly from neutral remains eligible.
        if ((_lockedDirection & direction) != 0) return _lockedDirection;
        _lockedDirection = direction is 1 or 2 or 4 or 8 ? direction : (ushort)0;
        return direction;
    }

    internal bool SetDown(string name, bool pressed) =>
        pressed ? _down.Add(name) : _down.Remove(name);

    internal ButtonPress Press(string name, ButtonAction mapping, bool layer2, long now)
    {
        if (mapping.DoubleTapAction != null && _lastRelease.TryGetValue(name, out long last) && now - last < 400)
        {
            mapping = mapping.DoubleTapAction;
            _lastRelease.Remove(name);
        }
        return _buttons[name] = new(mapping, layer2);
    }

    internal bool HasRepeat => _repeatButton != null;

    internal void StartRepeat(string name, long now)
    {
        _repeatButton = name;
        _repeatTick = now;
        _repeating = false;
    }

    internal void EndLayer2()
    {
        if (_repeatButton != null && _buttons.TryGetValue(_repeatButton, out var press) && press.Layer2)
            _repeatButton = null;
    }

    internal bool TryRepeat(long now, double delay, double interval, out ButtonPress press)
    {
        press = default;
        if (_repeatButton == null || !_buttons.TryGetValue(_repeatButton, out press)) return false;
        double wait = _repeating ? interval : delay;
        if (press.Mapping.Action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase))
            wait = Math.Max(wait, _repeating ? 100 : 400);
        if (now - _repeatTick < wait) return false;
        _repeatTick = now;
        _repeating = true;
        return true;
    }

    internal bool Release(string name, long now, out ButtonPress press)
    {
        if (_repeatButton == name) _repeatButton = null;
        _lastRelease[name] = now;
        return _buttons.Remove(name, out press);
    }

    internal ushort UpdateGame(IReadOnlyList<GameModeComboMapping>? mappings, ushort buttons,
        bool layer2, Action<ButtonPress, bool> execute)
    {
        mappings ??= Array.Empty<GameModeComboMapping>();
        for (int i = 0; i < mappings.Count; i++)
        {
            var mapping = mappings[i];
            ushort mask = mapping.ParsedTriggerMask;
            if (mask == 0) continue;
            if ((buttons & mask) == mask)
            {
                if (_game.ContainsKey(i)) continue;
                var press = new ButtonPress(mapping.Action, layer2);
                _game.Add(i, press);
                _consumed |= mask;
                execute(press, true);
            }
            else if (_game.Remove(i, out var held)) execute(held, false);
        }
        // A partial chord release must not become a late ordinary press.
        _consumed &= buttons;
        return _consumed;
    }

    internal void Reset(Action<ButtonPress, bool> execute, bool includeGame)
    {
        _repeatButton = null;
        _lockedDirection = 0;
        _dpad.Update(0, 0, 0);
        _down.Clear();
        _lastRelease.Clear();
        foreach (var press in _buttons.Values) execute(press, false);
        _buttons.Clear();
        // Suspended games still receive global chords. Only reset them on
        // disconnect, profile replacement, shutdown or an explicit reset.
        if (!includeGame) return;
        foreach (var press in _game.Values) execute(press, false);
        _game.Clear();
        _consumed = 0;
        _alwaysDown = 0;
    }
}
