using JoyGlide;
using Xunit;

public class AllyGamepadReportTests
{
    private static byte[] Centered() => [0, 0,128, 255,127, 0,128, 255,127, 0,128, 0,0, 0,0,0];

    [Fact]
    public void StickPolarityAndSeparateButtonBits()
    {
        var bytes = Centered();
        Assert.True(AllyGamepadReport.TryDecode(bytes, out var pad));
        Assert.True(AllyGamepadReport.IsNeutral(pad));
        bytes[5] = bytes[6] = 255;
        bytes[7] = bytes[8] = 0;
        bytes[11] = 0x20;
        bytes[10] = 0;
        Assert.True(AllyGamepadReport.TryDecode(bytes, out pad));
        Assert.Equal(short.MaxValue, pad.sThumbRX);
        Assert.Equal(short.MaxValue, pad.sThumbRY);
        Assert.Equal(Program.XInputButtons["RB"], pad.wButtons);
        Assert.Equal(255, pad.bRightTrigger);
        Assert.Equal(0, pad.bLeftTrigger);
        bytes[10] = 255;
        bytes[9] = 255;
        bytes[11] = 0x50;
        Assert.True(AllyGamepadReport.TryDecode(bytes, out pad));
        Assert.Equal(0, pad.bRightTrigger);
        Assert.Equal(255, pad.bLeftTrigger);
        Assert.Equal(0x0120, pad.wButtons);
    }

    [Fact]
    public void ButtonsAndHatMatchXInput()
    {
        var bytes = Centered();
        string[] keys = ["A","B","X","Y","LB","RB","Back","Start","LStickClick","RStickClick"];
        for (int i = 0; i < keys.Length; ++i)
        {
            bytes[11] = (byte)(1 << i);
            bytes[12] = (byte)((1 << i) >> 8);
            Assert.True(AllyGamepadReport.TryDecode(bytes, out var pad));
            Assert.Equal(Program.XInputButtons[keys[i]], pad.wButtons);
        }
        bytes = Centered();
        int[] hats = [0,1,9,8,10,2,6,4,5,0];
        for (byte hat = 0; hat < hats.Length; hat++)
        {
            bytes[13] = hat;
            Assert.True(AllyGamepadReport.TryDecode(bytes, out var pad));
            Assert.Equal(hats[hat], pad.wButtons);
        }
        Assert.False(AllyGamepadReport.TryDecode(bytes.AsSpan(1), out _));
        bytes[0] = 2;
        Assert.False(AllyGamepadReport.TryDecode(bytes, out _));
    }
}
