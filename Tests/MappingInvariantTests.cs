using System.Collections.Generic;
using JoyGlide;
using Xunit;

public class MappingInvariantTests
{
    [Fact]
    public void Invariants_restoreProtectedMouseButtons_and_globalSystemShortcuts()
    {
        var c = new AppConfig { EnableRightStickMouse = false };
        c.ButtonMappings["RB"] = TestHelpers.Key("A");
        c.ButtonMappings["RT"] = TestHelpers.Key("B");
        c.Layer2Mappings["DPadUp"] = TestHelpers.Combo("max", "Win", "Up");
        c.AppSpecificMappings["editor"] = new()
        {
            ["RB"] = TestHelpers.Key("C"), ["RT"] = TestHelpers.Key("D"),
        };
        c.AppSpecificLayer2Mappings["editor"] = new()
        {
            ["RT"] = TestHelpers.Key("E"), ["DPadUp"] = TestHelpers.Combo("find", "Ctrl", "F"),
        };
        c.GameModeMappings = new List<GameModeComboMapping>
        {
            new() { TriggerButtons = new() { "Back", "RB" }, Action = TestHelpers.Combo("overlay", "Alt", "Z") },
        };

        Program._config = c;
        Program.MigrateAndEnforceMappingInvariants(2);

        Assert.True(c.EnableRightStickMouse);
        Assert.Equal("MouseLeftClick", c.ButtonMappings["RB"].Action);
        Assert.Equal("MouseRightClick", c.ButtonMappings["RT"].Action);
        Assert.DoesNotContain("RB", c.AppSpecificMappings["editor"].Keys);
        Assert.DoesNotContain("RT", c.AppSpecificMappings["editor"].Keys);
        Assert.DoesNotContain("RT", c.AppSpecificLayer2Mappings["editor"].Keys);
        Assert.DoesNotContain("DPadUp", c.AppSpecificLayer2Mappings["editor"].Keys);
        Assert.Empty(c.GameModeMappings);
    }

    [Fact]
    public void LegacyDefaultGameModeMappings_move_off_bumpers()
    {
        var c = new AppConfig
        {
            GameModeMappings = new List<GameModeComboMapping>
            {
                new() { TriggerButtons = new() { "Back", "LB" }, Action = TestHelpers.Combo("record", "Alt", "R") },
                new() { TriggerButtons = new() { "Back", "RB" }, Action = TestHelpers.Combo("overlay", "Alt", "Z") },
            },
        };
        Program._config = c;

        Program.MigrateAndEnforceMappingInvariants(0);

        Assert.Contains(c.GameModeMappings, m => m.TriggerButtons.Contains("X"));
        Assert.Contains(c.GameModeMappings, m => m.TriggerButtons.Contains("B"));
    }
}
