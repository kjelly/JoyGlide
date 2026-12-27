using System;

namespace JoyGlide;

/// <summary>Face button that picks one of the four characters in a wheel sector.</summary>
internal enum WheelButton { Y, X, B, A }

/// <summary>Which set of characters the wheel shows.</summary>
internal enum WheelPage { Letters, Shifted, Symbols }

/// <summary>Key sent by a face button while the stick rests in the centre.</summary>
internal enum WheelKey { None, Enter, Escape, Backspace, Space }

/// <summary>What one face-button press produces: a character, a key, or nothing.</summary>
internal readonly record struct WheelOutput(char Character, WheelKey Key)
{
    internal bool IsNone => Character == '\0' && Key == WheelKey.None;

    /// <summary>Holding the button keeps sending it (deleting, spacing).</summary>
    internal bool Repeats => Key is WheelKey.Backspace or WheelKey.Space;
}

/// <summary>
/// The letter wheel: while LB is held, the left stick picks one of eight
/// directions and Y/X/B/A type one of the four characters shown there, laid
/// out the way the buttons sit on the pad (Y top, X left, B right, A bottom).
/// RB switches to digits and symbols, RT to capitals. With the stick centred
/// the face buttons send Space, Backspace, Esc and Enter.
/// </summary>
internal static class LetterWheel
{
    internal const int SectorCount = 8;

    /// <summary>Stick deflection (0..1) that selects a sector, and the lower one that lets go of it.</summary>
    internal const double EnterDeflection = 0.40;
    internal const double ExitDeflection = 0.28;

    /// <summary>Extra degrees the stick must travel past a sector boundary to leave the current sector.</summary>
    internal const double HysteresisDegrees = 8.0;

    // Sector 0 is up, then clockwise. Each string is Y, X, B, A.
    // The symbols are chosen for a Linux terminal: the six that sit beside
    // the letters are the ones paths, options and pipes need most.
    private static readonly string[] Letters =
        { "abcd", "efgh", "ijkl", "mnop", "qrst", "uvwx", "yz.-", "/|~_" };

    // The least used symbols share the capitals page.
    private static readonly string[] Shifted =
        { "ABCD", "EFGH", "IJKL", "MNOP", "QRST", "UVWX", "YZ,?", "^`%+" };

    // Digits run left to right across the top; brackets and quotes mirror
    // left and right, so the same button opens on one side and closes on the other.
    private static readonly string[] Symbols =
        { "5678", "90.-", "}]>)", "\":!#", "$&*=", "';\\@", "{[<(", "1234" };

    internal static WheelPage Page(bool rb, bool rt) =>
        rb ? WheelPage.Symbols : rt ? WheelPage.Shifted : WheelPage.Letters;

    /// <summary>The four characters of a sector, in Y, X, B, A order.</summary>
    internal static string Cells(WheelPage page, int sector)
    {
        if (sector < 0 || sector >= SectorCount) return "";
        return page switch
        {
            WheelPage.Shifted => Shifted[sector],
            WheelPage.Symbols => Symbols[sector],
            _ => Letters[sector],
        };
    }

    /// <summary>What a face button produces; <paramref name="sector"/> is -1 with the stick centred.</summary>
    internal static WheelOutput Press(WheelPage page, int sector, WheelButton button)
    {
        if (sector < 0 || sector >= SectorCount)
        {
            return new WheelOutput('\0', button switch
            {
                WheelButton.A => WheelKey.Enter,
                WheelButton.B => WheelKey.Escape,
                WheelButton.X => WheelKey.Backspace,
                _ => WheelKey.Space,
            });
        }
        return new WheelOutput(Cells(page, sector)[(int)button], WheelKey.None);
    }

    /// <summary>
    /// Sector the stick points at, or -1 near the centre. The previous sector
    /// is kept until the stick clearly leaves it, so a hand resting on a
    /// boundary does not flicker between two sectors.
    /// </summary>
    /// <param name="angleDegrees">0 = right, 90 = up, as <see cref="StickReading.AngleDegrees"/>.</param>
    internal static int Sector(int previous, double angleDegrees, double magnitude, double deadzone)
    {
        double exit = Math.Max(ExitDeflection * StickReading.FullScale, deadzone);
        double enter = Math.Min(Math.Max(EnterDeflection * StickReading.FullScale, exit * 1.2),
            StickReading.FullScale * 0.95);
        bool held = previous >= 0 && previous < SectorCount;

        if (magnitude < (held ? exit : enter)) return -1;

        // Clockwise from up.
        double compass = ((90.0 - angleDegrees) % 360.0 + 360.0) % 360.0;
        if (held)
        {
            double off = Math.Abs(compass - previous * 45.0);
            if (off > 180.0) off = 360.0 - off;
            if (off <= 22.5 + HysteresisDegrees) return previous;
        }
        return (int)Math.Round(compass / 45.0) % SectorCount;
    }

    /// <summary>
    /// The real key for a letter or digit, so the input method and Caps Lock
    /// treat it like a typed key. False for symbols, which depend on the
    /// keyboard layout and are sent as characters instead.
    /// </summary>
    internal static bool TryKey(char ch, out ushort virtualKey, out bool shift)
    {
        shift = false;
        virtualKey = 0;
        if (ch >= 'a' && ch <= 'z') virtualKey = (ushort)(0x41 + (ch - 'a'));
        else if (ch >= 'A' && ch <= 'Z') { virtualKey = (ushort)(0x41 + (ch - 'A')); shift = true; }
        else if (ch >= '0' && ch <= '9') virtualKey = (ushort)(0x30 + (ch - '0'));
        return virtualKey != 0;
    }

    internal static ushort VirtualKey(WheelKey key) => key switch
    {
        WheelKey.Enter => 0x0D,
        WheelKey.Escape => 0x1B,
        WheelKey.Backspace => 0x08,
        WheelKey.Space => 0x20,
        _ => 0,
    };
}
