using System.Buffers.Binary;
using static JoyGlide.XInputNative;

namespace JoyGlide;

// ASUS 0B05:1B4C IG_00, Windows XUSB gamepad HID collection.
internal static class AllyGamepadReport
{
    internal const int Size = 16;

    private static short Axis(ReadOnlySpan<byte> data) =>
        (short)(BinaryPrimitives.ReadUInt16LittleEndian(data) - 32768);

    internal static bool TryDecode(ReadOnlySpan<byte> report, out XINPUT_GAMEPAD pad)
    {
        pad = default;
        if (report.Length != Size || report[0] != 0) return false;

        // HID Y increases downward. Complement the unsigned range to avoid
        // overflowing short.MinValue when the stick is at its upper limit.
        pad.sThumbLX = Axis(report[1..]);
        pad.sThumbLY = (short)~Axis(report[3..]);
        pad.sThumbRX = Axis(report[5..]);
        pad.sThumbRY = (short)~Axis(report[7..]);
        int z = Axis(report[9..]);
        pad.bLeftTrigger = (byte)Math.Clamp(z / 128, 0, 255);
        pad.bRightTrigger = (byte)Math.Clamp(-z / 128, 0, 255);

        int buttons = BinaryPrimitives.ReadUInt16LittleEndian(report[11..]);
        int dpad = (report[13] & 15) switch
        {
            1 => 1, 2 => 9, 3 => 8, 4 => 10,
            5 => 2, 6 => 6, 7 => 4, 8 => 5, _ => 0
        };
        pad.wButtons = (ushort)(dpad | ((buttons & 0x0F) << 12) // ABXY
            | ((buttons & 0x30) << 4)                          // LB, RB
            | ((buttons & 0x40) >> 1) | ((buttons & 0x80) >> 3) // View, Menu
            | ((buttons & 0x300) >> 2));                       // stick clicks
        return true;
    }

    internal static bool IsNeutral(in XINPUT_GAMEPAD pad) =>
        pad.wButtons == 0 && pad.bLeftTrigger == 0 && pad.bRightTrigger == 0 &&
        pad.sThumbLX == 0 && pad.sThumbLY == 0 && pad.sThumbRX == 0 && pad.sThumbRY == 0;
}
