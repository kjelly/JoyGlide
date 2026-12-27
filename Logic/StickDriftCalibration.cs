namespace JoyGlide;

// Owned by the polling loop, including completion on a disconnected frame.
internal sealed class StickDriftCalibration
{
    private long? _deadline;
    private int _count;
    private long _lx, _ly, _rx, _ry;

    internal bool Start(long now)
    {
        if (_deadline.HasValue) return false;
        _deadline = now + 2000;
        _count = 0;
        _lx = _ly = _rx = _ry = 0;
        return true;
    }

    internal bool Update(long now, bool connected, short lx, short ly, short rx, short ry, LearnedConfig learned)
    {
        if (_deadline is not long deadline) return false;
        if (now < deadline)
        {
            if (connected)
            {
                _lx += lx;
                _ly += ly;
                _rx += rx;
                _ry += ry;
                _count++;
            }
            return false;
        }

        _deadline = null;
        if (_count == 0) return false;
        learned.LStickDriftOffsetX = (int)(_lx / _count);
        learned.LStickDriftOffsetY = (int)(_ly / _count);
        learned.RStickDriftOffsetX = (int)(_rx / _count);
        learned.RStickDriftOffsetY = (int)(_ry / _count);
        return true;
    }
}
