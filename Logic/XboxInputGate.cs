namespace JoyGlide;

// Never turn a held game button into an extra click, Enter or OSK input-method
// switch when the foreground changes. Global chords use the original buttons
// except for inputs owned by Xbox or the launcher until physically released.
internal sealed class XboxInputGate
{
    private ushort _previous, _blocked;
    private ushort _reservedButtons;
    internal ushort GameButtons => (ushort)(_previous & ~_reservedButtons);
    private bool _lt, _rt, _blockLt, _blockRt;
    private MappingScope _scope;
    private bool _xbox;
    private bool _waitForStickCenter;
    private bool _waitForRightStickCenter;

    private static bool IsDeflected(short x, short y) =>
        Math.Abs((int)x) > 8000 || Math.Abs((int)y) > 8000;

    // LB alone already waits for a tap/hold decision. Require a fresh View
    // press so an existing Win+Space (View) never doubles as a launcher chord.
    internal bool ShouldOpenLauncher(ushort buttons, MappingScope scope, bool xbox)
    {
        const ushort lb = 0x0100, view = 0x0020;
        return xbox && _xbox && scope == _scope && (scope is MappingScope.Pointer or MappingScope.Full)
            && buttons == (lb | view) && (_previous & view) == 0 && (_blocked & lb) == 0;
    }

    internal bool Filter(ref XInputNative.XINPUT_GAMEPAD pad, byte threshold, MappingScope scope, bool xbox)
    {
        bool reset = _scope != scope && (_xbox || xbox ||
            _scope == MappingScope.NativeXbox || scope == MappingScope.NativeXbox);
        if (reset)
        {
            if (scope == MappingScope.Launcher || _scope == MappingScope.Launcher)
                _waitForStickCenter = true;
            _blocked |= _previous;
            _blockLt |= _lt;
            _blockRt |= _rt;
        }
        _scope = scope;
        _xbox = xbox;
        _previous = pad.wButtons;
        if (scope is MappingScope.Launcher or MappingScope.NativeXbox) _reservedButtons = _previous;
        else _reservedButtons &= _previous;
        _lt = pad.bLeftTrigger >= threshold;
        _rt = pad.bRightTrigger >= threshold;
        _blocked &= _previous;
        pad.wButtons &= (ushort)~_blocked;
        _blockLt &= _lt;
        _blockRt &= _rt;
        if (_blockLt) pad.bLeftTrigger = 0;
        if (_blockRt) pad.bRightTrigger = 0;
        if (scope == MappingScope.NativeXbox)
        {
            // Only wait for sticks already held in Xbox. A new movement in the
            // first frame of the next application must work immediately.
            _waitForStickCenter = IsDeflected(pad.sThumbLX, pad.sThumbLY);
            _waitForRightStickCenter = IsDeflected(pad.sThumbRX, pad.sThumbRY);
            // Only clear JoyGlide's local sample. Xbox reads the real controller.
            pad = default;
            return reset;
        }
        if (_waitForStickCenter)
        {
            _waitForStickCenter = IsDeflected(pad.sThumbLX, pad.sThumbLY);
            pad.sThumbLX = pad.sThumbLY = 0;
        }
        if (_waitForRightStickCenter)
        {
            _waitForRightStickCenter = IsDeflected(pad.sThumbRX, pad.sThumbRY);
            pad.sThumbRX = pad.sThumbRY = 0;
        }
        if (scope == MappingScope.Pointer)
        {
            pad.wButtons &= 0x0200; // RB only, leave navigation to Xbox
            pad.bLeftTrigger = 0;
            pad.sThumbLX = pad.sThumbLY = 0;
        }
        return reset;
    }
}
