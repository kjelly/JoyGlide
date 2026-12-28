using System;

namespace JoyGlide;

/// <summary>
/// The shortcut wheel: while LB is held, the right stick picks one of eight
/// directions and the D-pad runs one of the shortcuts shown there: up to
/// eight, the diagonals included. The left thumb presses the D-pad because
/// the right thumb is on the stick. Holding RB shows a second page. Bindings
/// are keyed "Sector:Pad", for example "Right:Up" or "UpLeft:DownRight", and
/// "RB+Sector:Pad" on the second page.
/// </summary>
internal static class ShortcutWheel
{
    /// <summary>Sector 0 is up, then clockwise, as in <see cref="LetterWheel.Sector"/>.</summary>
    internal static readonly string[] Sectors =
        { "Up", "UpRight", "Right", "DownRight", "Down", "DownLeft", "Left", "UpLeft" };

    /// <summary>Sector name for the stick at rest.</summary>
    internal const string Centre = "Center";

    /// <summary>D-pad directions: the four straight ones, then the four diagonals.</summary>
    internal static readonly string[] Pads =
        { "Up", "Left", "Right", "Down", "UpLeft", "UpRight", "DownLeft", "DownRight" };

    internal const int PadCount = 8;

    /// <summary>How long after the first direction a second one still makes the press a diagonal.</summary>
    internal const int DiagonalWindowMs = 150;

    /// <summary>Pads below this index are straight; the rest are diagonals.</summary>
    internal const int StraightPadCount = 4;

    /// <summary>Pages: the plain one, and the one shown while RB is held.</summary>
    internal const int PageCount = 2;

    /// <summary>Key prefix of the cells on the RB page.</summary>
    internal const string RbPrefix = "RB+";

    // XInput D-pad bits for Pads.
    private static readonly ushort[] PadMasks =
        { 0x0001, 0x0004, 0x0008, 0x0002, 0x0005, 0x0009, 0x0006, 0x000A };

    /// <summary>Config key of a cell; <paramref name="sector"/> is -1 with the stick centred.</summary>
    internal static string Key(int sector, int pad, bool rb = false) =>
        $"{(rb ? RbPrefix : "")}{(sector >= 0 && sector < Sectors.Length ? Sectors[sector] : Centre)}:{Pads[pad]}";

    /// <summary>Config key of a block's title, for example "Up" or "RB+Left".</summary>
    internal static string BlockKey(int sector, bool rb = false) =>
        $"{(rb ? RbPrefix : "")}{(sector >= 0 && sector < Sectors.Length ? Sectors[sector] : Centre)}";

    /// <summary>True when the key names a block of the wheel.</summary>
    internal static bool IsBlockKey(string key)
    {
        if (key.StartsWith(RbPrefix, StringComparison.Ordinal)) key = key[RbPrefix.Length..];
        return key == Centre || Array.IndexOf(Sectors, key) >= 0;
    }

    /// <summary>Entries per block in the overlay's label list: the eight cells, then the title.</summary>
    internal const int Slots = PadCount + 1;

    /// <summary>
    /// Index into <see cref="Pads"/> for a D-pad state: one direction, or two
    /// neighbours for a diagonal. Opposites and three at once give -1.
    /// </summary>
    internal static int Pad(ushort dpad) => Array.IndexOf(PadMasks, (ushort)(dpad & 0x000F));

    /// <summary>
    /// The D-pad state to keep for a press that went from <paramref name="peak"/>
    /// to <paramref name="dpad"/>: a diagonal, once seen, is what the press
    /// meant, however the two contacts closed and opened.
    /// </summary>
    internal static ushort Peak(ushort peak, ushort dpad)
    {
        int now = Pad(dpad);
        if (now < 0) return peak;
        return Pad(peak) >= StraightPadCount ? peak : (ushort)(dpad & 0x000F);
    }

    /// <summary>True when the key names a cell of the wheel.</summary>
    internal static bool IsKey(string key)
    {
        if (key.StartsWith(RbPrefix, StringComparison.Ordinal)) key = key[RbPrefix.Length..];
        int colon = key.IndexOf(':');
        if (colon <= 0) return false;
        string sector = key[..colon];
        return (sector == Centre || Array.IndexOf(Sectors, sector) >= 0) &&
               Array.IndexOf(Pads, key[(colon + 1)..]) >= 0;
    }

    /// <summary>A label short enough for a cell: the key names in brackets are dropped.</summary>
    internal static string ShortLabel(ButtonAction? action)
    {
        if (action == null || string.IsNullOrEmpty(action.Action) ||
            action.Action.Equals("None", StringComparison.OrdinalIgnoreCase)) return "";
        string label = string.IsNullOrWhiteSpace(action.Label) ? action.Action : action.Label.Trim();
        int bracket = label.LastIndexOf(" (", StringComparison.Ordinal);
        return bracket > 0 && label.EndsWith(')') ? label[..bracket] : label;
    }
}
