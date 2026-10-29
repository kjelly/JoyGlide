namespace JoyGlide;

internal sealed class InjectedMouseButtons(Func<uint, bool> send)
{
    private readonly object _gate = new();
    private uint _held;
    private static readonly (uint Down, uint Up)[] Buttons = { (0x0002, 0x0004), (0x0008, 0x0010), (0x0020, 0x0040) };

    internal void Send(uint flags)
    {
        lock (_gate)
        {
            if (!send(flags)) return;
            foreach (var button in Buttons)
            {
                if ((flags & button.Down) != 0) _held |= button.Down;
                if ((flags & button.Up) != 0) _held &= ~button.Down;
            }
        }
    }

    internal void ReleaseAll()
    {
        lock (_gate)
            foreach (var button in Buttons)
                if ((_held & button.Down) != 0 && send(button.Up)) _held &= ~button.Down;
    }
}
