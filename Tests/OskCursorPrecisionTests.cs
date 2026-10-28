using System.Collections.Generic;
using JoyGlide;
using Xunit;

public class OskCursorPrecisionTests
{
    [Fact]
    public void MovingSameOskWindowUpdatesPrecisionRegionWithoutRepeatedChanges()
    {
        var previous = Program._config;
        try
        {
            Program._config = new AppConfig { EnableOskCursorPrecision = true, OskCursorSpeedMultiplier = 0.4, OskCursorEdgePaddingPx = 0 };
            var original = new Program.RECT { Left = 100, Top = 100, Right = 300, Bottom = 300 };
            Program.SetOskStateForTest(true, original, 150, 150);
            Assert.Equal(0.4, Program.GetOskSpeedMultiplier());
            var moved = new Program.RECT { Left = -500, Top = 100, Right = -100, Bottom = 500 };
            Assert.True(Program.UpdateOskGeometry(new IntPtr(1), moved));
            Assert.Equal(1.0, Program.GetOskSpeedMultiplier());
            for (int i = 0; i < 100; i++) Assert.False(Program.UpdateOskGeometry(new IntPtr(1), moved));
            Program.SetOskStateForTest(true, moved, -200, 200);
            Assert.Equal(0.4, Program.GetOskSpeedMultiplier());
            Program.UpdateOskGeometry(new IntPtr(1), default);
            Assert.Equal(1.0, Program.GetOskSpeedMultiplier());
        }
        finally { Program._config = previous; Program.SetOskStateForTest(false, default, 0, 0); }
    }

    [Fact] // Pure point-in-padded-rect math, no OSK / cursor required.
    public void IsPointInsidePaddedRect_basic()
    {
        var r = new Program.RECT { Left = 100, Top = 200, Right = 500, Bottom = 400 };

        // Strictly inside, no padding
        Assert.True(Program.IsPointInsidePaddedRect(300, 300, r, 0));
        Assert.True(Program.IsPointInsidePaddedRect(100, 200, r, 0)); // top-left corner counts as inside
        Assert.True(Program.IsPointInsidePaddedRect(500, 400, r, 0)); // bottom-right corner counts as inside

        // Outside
        Assert.False(Program.IsPointInsidePaddedRect(50, 300, r, 0));
        Assert.False(Program.IsPointInsidePaddedRect(600, 300, r, 0));
        Assert.False(Program.IsPointInsidePaddedRect(300, 100, r, 0));
        Assert.False(Program.IsPointInsidePaddedRect(300, 500, r, 0));
    }

    [Fact] // Inward padding shrinks the hit zone symmetrically on all four sides.
    public void IsPointInsidePaddedRect_paddingShrinks()
    {
        var r = new Program.RECT { Left = 0, Top = 0, Right = 100, Bottom = 100 };

        // With 10px padding, the rect becomes [10, 10] .. [90, 90].
        Assert.True(Program.IsPointInsidePaddedRect(50, 50, r, 10));
        Assert.True(Program.IsPointInsidePaddedRect(10, 10, r, 10));
        Assert.True(Program.IsPointInsidePaddedRect(90, 90, r, 10));

        // Just outside the padded edge.
        Assert.False(Program.IsPointInsidePaddedRect(9, 50, r, 10));
        Assert.False(Program.IsPointInsidePaddedRect(91, 50, r, 10));
        Assert.False(Program.IsPointInsidePaddedRect(50, 9, r, 10));
        Assert.False(Program.IsPointInsidePaddedRect(50, 91, r, 10));
    }

    [Fact] // Negative padding is clamped to 0 (no outward expansion of the hit
           // zone — that would let the precision mode "creep" off the OSK).
    public void IsPointInsidePaddedRect_negativePaddingTreatedAsZero()
    {
        var r = new Program.RECT { Left = 100, Top = 100, Right = 200, Bottom = 200 };
        // padding=-50 should behave the same as padding=0, so corner (100,100) still counts as inside.
        Assert.True(Program.IsPointInsidePaddedRect(100, 100, r, -50));
        // and (50, 100) is still outside (no negative-padding "creep").
        Assert.False(Program.IsPointInsidePaddedRect(50, 100, r, -50));
    }

    [Fact] // The shipped config carries the OSK-cursor-precision knobs with
           // sensible defaults (AGENTS.md §6.2). The test guards against
           // accidental value drift that would either disable the feature or
           // make the precision effect imperceptible.
    public void ShippedConfig_oskCursorPrecisionDefaults()
    {
        var c = TestHelpers.LoadRepoConfig();

        Assert.True(c.EnableOskCursorPrecision,
            "OSK cursor precision should be enabled by default — disabling it breaks the entire feature.");
        Assert.InRange(c.OskCursorSpeedMultiplier, 0.05, 1.0);
        Assert.InRange(c.OskCursorEdgePaddingPx, 0, 64);
    }

    [Fact] // The multiplier is 1.0 (no slowdown) when the feature is off,
           // even if the OSK is "up" and the cursor is inside it.
    public void GetOskSpeedMultiplier_disabledReturnsOne()
    {
        var prev = Program._config;
        try
        {
            Program._config = new AppConfig
            {
                EnableOskCursorPrecision = false,
                OskCursorSpeedMultiplier = 0.10,
            };
            Program.SetOskStateForTest(
                visible: true,
                rect: new Program.RECT { Left = 0, Top = 0, Right = 100, Bottom = 100 },
                cursorX: 50, cursorY: 50);
            Assert.Equal(1.0, Program.GetOskSpeedMultiplier());
        }
        finally { Program._config = prev; }
    }

    [Fact] // The multiplier is 1.0 when the OSK is not visible — the slowdown
           // only activates in the OSK area, never the whole screen.
    public void GetOskSpeedMultiplier_oskHiddenReturnsOne()
    {
        var prev = Program._config;
        try
        {
            Program._config = new AppConfig
            {
                EnableOskCursorPrecision = true,
                OskCursorSpeedMultiplier = 0.30,
            };
            Program.SetOskStateForTest(
                visible: false,
                rect: new Program.RECT { Left = 0, Top = 0, Right = 0, Bottom = 0 },
                cursorX: 0, cursorY: 0);
            Assert.Equal(1.0, Program.GetOskSpeedMultiplier());
        }
        finally { Program._config = prev; }
    }

    [Fact] // Inside the OSK rect the configured multiplier is returned.
    public void GetOskSpeedMultiplier_insideOskApplies()
    {
        var prev = Program._config;
        try
        {
            Program._config = new AppConfig
            {
                EnableOskCursorPrecision = true,
                OskCursorSpeedMultiplier = 0.40,
                OskCursorEdgePaddingPx = 8,
            };
            // OSK at (100,200)..(500,400); cursor well inside.
            Program.SetOskStateForTest(
                visible: true,
                rect: new Program.RECT { Left = 100, Top = 200, Right = 500, Bottom = 400 },
                cursorX: 300, cursorY: 300);
            Assert.Equal(0.40, Program.GetOskSpeedMultiplier(), precision: 5);
        }
        finally { Program._config = prev; }
    }

    [Fact] // Outside the OSK rect the multiplier is 1.0 — the user's desktop
           // cursor speed is not impacted when the mouse is sitting next to
           // the OSK.
    public void GetOskSpeedMultiplier_outsideOskReturnsOne()
    {
        var prev = Program._config;
        try
        {
            Program._config = new AppConfig
            {
                EnableOskCursorPrecision = true,
                OskCursorSpeedMultiplier = 0.40,
            };
            // OSK at (100,200)..(500,400); cursor at (50, 300) — clearly outside.
            Program.SetOskStateForTest(
                visible: true,
                rect: new Program.RECT { Left = 100, Top = 200, Right = 500, Bottom = 400 },
                cursorX: 50, cursorY: 300);
            Assert.Equal(1.0, Program.GetOskSpeedMultiplier());
        }
        finally { Program._config = prev; }
    }

    [Fact] // Inward padding shrinks the "in OSK" zone — cursor in the padding
           // band counts as "outside" and gets full speed.
    public void GetOskSpeedMultiplier_insidePaddingBandReturnsOne()
    {
        var prev = Program._config;
        try
        {
            Program._config = new AppConfig
            {
                EnableOskCursorPrecision = true,
                OskCursorSpeedMultiplier = 0.40,
                OskCursorEdgePaddingPx = 20,
            };
            // OSK [100,100..200,200]; cursor at (105, 100) — inside the rect
            // but inside the 20px padding band on the top edge.
            Program.SetOskStateForTest(
                visible: true,
                rect: new Program.RECT { Left = 100, Top = 100, Right = 200, Bottom = 200 },
                cursorX: 105, cursorY: 100);
            Assert.Equal(1.0, Program.GetOskSpeedMultiplier());
        }
        finally { Program._config = prev; }
    }

    [Fact] // A degenerate (0x0) OSK rect never slows the cursor down. This
           // guards the case where GetWindowRect failed during RefreshOskState
           // and the cache was set to "visible but no rect".
    public void GetOskSpeedMultiplier_degenerateRectReturnsOne()
    {
        var prev = Program._config;
        try
        {
            Program._config = new AppConfig
            {
                EnableOskCursorPrecision = true,
                OskCursorSpeedMultiplier = 0.40,
            };
            Program.SetOskStateForTest(
                visible: true,
                rect: new Program.RECT { Left = 0, Top = 0, Right = 0, Bottom = 0 },
                cursorX: 100, cursorY: 100);
            Assert.Equal(1.0, Program.GetOskSpeedMultiplier());
        }
        finally { Program._config = prev; }
    }
}
