using System;
using System.Drawing;
using System.IO;
using JoyGlide;
using Xunit;

public class AppIconTests
{
    [Fact]
    public void SavedIcoLoadsAtEveryDeclaredSize()
    {
        using var ms = new MemoryStream();
        AppIcon.SaveIco(ms);

        // Directory header: reserved, type 1 (icon), one entry per size.
        byte[] bytes = ms.ToArray();
        Assert.Equal(1, BitConverter.ToUInt16(bytes, 2));
        Assert.Equal(AppIcon.IcoSizes.Length, BitConverter.ToUInt16(bytes, 4));

        foreach (int size in AppIcon.IcoSizes)
        {
            // System.Drawing cannot select the 256 px entry (stored as width 0).
            if (size >= 256) continue;
            ms.Position = 0;
            using var icon = new Icon(ms, size, size);
            Assert.Equal(size, icon.Width);
            Assert.Equal(size, icon.Height);
        }
    }

    [Fact]
    public void TrayIconColourFollowsMappingState()
    {
        using var active = AppIcon.RenderTray(32, AppIcon.ActiveColor, "A");
        using var paused = AppIcon.RenderTray(32, AppIcon.InactiveColor, "A");

        // A point inside the left grip, clear of the letter and the outline.
        Assert.Equal(AppIcon.ActiveColor.ToArgb(), active.GetPixel(6, 20).ToArgb());
        Assert.Equal(AppIcon.InactiveColor.ToArgb(), paused.GetPixel(6, 20).ToArgb());
        Assert.Equal(0, active.GetPixel(0, 0).A);   // corners stay transparent
    }
}
