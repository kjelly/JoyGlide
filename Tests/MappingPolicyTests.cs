using JoyGlide;
using Xunit;

public class MappingPolicyTests
{
    [Fact]
    public void ShippedMappingsSurviveValidationUnchanged()
    {
        var c = TestHelpers.LoadRepoConfig();
        Assert.False(ConfigurationBuilder.MigrateAndEnforceMappingInvariants(c.ConfigurationVersion, c));
        Assert.Equal("shift+tab", MappingAudit.EffectiveLayer2Signatures(c, "explorer")["btn:Start"]);
        Assert.Equal("MouseDragLock", c.Layer2Mappings["RB"].Action);
        Assert.Equal("win+space", MappingAudit.Signature(c.ButtonMappings["Back"]));
        Assert.Equal("win+tab", MappingAudit.Signature(c.ButtonMappings["RStickClick"]));
    }

    [Fact]
    public void DirectionalPairsStaySymmetricAcrossTheShippedProfiles()
    {
        var c = TestHelpers.LoadRepoConfig();
        var processes = c.ProcessGroups.Values.SelectMany(group => group)
            .Concat(c.AppSpecificMappings.Keys).Concat(c.AppSpecificLayer2Mappings.Keys)
            .Append("explorer").Distinct();
        foreach (var process in processes)
        {
            var resolver = new MappingResolver(c, process);
            string? Signature(string key, bool layer2) => MappingAudit.Signature(resolver.Button(key, layer2).action);
            Assert.Equal("mousescrollleft", Signature("DPadLeft", false));
            Assert.Equal("mousescrollright", Signature("DPadRight", false));
            Assert.Equal("mousescrollup", Signature("DPadUp", false));
            Assert.Equal("mousescrolldown", Signature("DPadDown", false));
            Assert.Equal("alt+shift+tab", Signature("DPadLeft", true));
            Assert.Equal("alt+tab", Signature("DPadRight", true));
            Assert.Equal("win+up", Signature("DPadUp", true));
            Assert.Equal("win+down", Signature("DPadDown", true));
        }
    }

    [Fact]
    public void Layer2FallbackDistinguishesMissingFromExplicitNone()
    {
        var c = new AppConfig();
        c.ProcessGroups["browser"] = ["chrome"];
        c.AppSpecificMappings["chrome"] = new() { ["Start"] = TestHelpers.Key("Tab") };
        var resolver = new MappingResolver(c, "chrome");
        Assert.Equal("Tab", resolver.Button("Start", true).action!.VirtualKey);
        Assert.Null(resolver.Button("Start", true, fallback: false).action);
        c.Layer2Mappings["Start"] = TestHelpers.Key("F1");
        Assert.False(resolver.Button("Start", true).appSpecific);
        c.AppSpecificLayer2Mappings["browser"] = new() { ["Start"] = TestHelpers.Key("F2") };
        Assert.Equal("F2", resolver.Button("Start", true).action!.VirtualKey);
        c.AppSpecificLayer2Mappings["chrome"] = new() { ["Start"] = new() };
        Assert.Equal("None", resolver.Button("Start", true).action!.Action);
    }

    [Fact]
    public void ProfilesCannotIntroduceSystemActionsViaAliasesOrDoubleTaps()
    {
        var c = new AppConfig();
        var action = TestHelpers.Key("Enter");
        action.DoubleTapAction = TestHelpers.Key("175");
        c.AppSpecificMappings["app"] = new() { ["A"] = action, ["X"] = TestHelpers.Key("F2") };
        c.AppSpecificLayer2Mappings["app"] = new() { ["A"] = TestHelpers.Combo("view", "RWin", "Tab") };
        ConfigurationBuilder.MigrateAndEnforceMappingInvariants(2, c);
        Assert.Equal("X", Assert.Single(c.AppSpecificMappings["app"]).Key);
        Assert.Empty(c.AppSpecificLayer2Mappings["app"]);
    }

    [Fact]
    public void DeepRightTriggerCannotIntroduceASecondAction()
    {
        var c = TestHelpers.LoadRepoConfig();
        c.ButtonMappings["RT_Hard"] = new();
        c.AppSpecificMappings["editor"] = new() { ["RT_Hard"] = new() };
        c.Layer2Mappings["RT_Hard"] = new();
        c.AppSpecificLayer2Mappings["editor"] = new() { ["RT_Hard"] = new() };
        ConfigurationBuilder.MigrateAndEnforceMappingInvariants(2, c);
        Assert.DoesNotContain("RT_Hard", c.ButtonMappings.Keys);
        Assert.DoesNotContain("RT_Hard", c.Layer2Mappings.Keys);
        Assert.DoesNotContain("RT_Hard", c.AppSpecificMappings["editor"].Keys);
        Assert.DoesNotContain("RT_Hard", c.AppSpecificLayer2Mappings["editor"].Keys);
        Assert.Equal("MouseRightClick", c.ButtonMappings["RT"].Action);
        Assert.True(c.EnableOskRtSwitchInputMethod);
    }

    [Fact]
    public void GlobalShortcutsCoverBothLayersGesturesAndSequences()
    {
        var c = TestHelpers.LoadRepoConfig();
        c.AppSpecificMappings["editor"] = new() { ["Back"] = new(), ["RStickClick"] = new() };
        c.Layer2Mappings["DPadRight"] = TestHelpers.Combo("next", "LAlt", "Tab");
        c.AppSpecificLayer2Mappings["editor"] = new() { ["DPadRight"] = new() };
        c.LeftStickGestures[Direction.Up] = TestHelpers.Key("VolumeUp");
        c.LeftStickGestures[Direction.Down] = TestHelpers.Key("VolumeDown");
        c.RightStickGestures[Direction.Left] = TestHelpers.Key("MediaPreviousTrack");
        c.RightStickGestures[Direction.Right] = TestHelpers.Key("MediaNextTrack");
        c.AppSpecificLeftStickGestures["editor"] = new() { [Direction.Up] = new() };
        c.AppSpecificRightStickGestures["editor"] = new() { [Direction.Right] = new() };
        c.RightStickGestureSequences[0].Action = TestHelpers.Combo("desktop", "Win", "Control", "Left");
        c.AppSpecificRightStickGestureSequences["editor"] = [new() { Sequence = [..c.RightStickGestureSequences[0].Sequence], Action = new() }];
        ConfigurationBuilder.MigrateAndEnforceMappingInvariants(2, c);
        Assert.Empty(c.AppSpecificMappings["editor"]);
        Assert.Empty(c.AppSpecificLayer2Mappings["editor"]);
        Assert.Empty(c.AppSpecificLeftStickGestures["editor"]);
        Assert.Empty(c.AppSpecificRightStickGestures["editor"]);
        Assert.Empty(c.AppSpecificRightStickGestureSequences["editor"]);
        Assert.False(ConfigurationBuilder.MigrateAndEnforceMappingInvariants(2, c));
    }

    [Fact]
    public void AuditIncludesStartAndGlobalSequencesNotReboundByTheApp()
    {
        var c = new AppConfig { EnableStickGestures = true };
        c.Layer2Mappings["Start"] = TestHelpers.Combo("previous", "Shift", "Tab");
        c.RightStickGestureSequences.Add(new() { Sequence = [Direction.Up, Direction.Left], Action = c.Layer2Mappings["Start"] });
        c.AppSpecificRightStickGestureSequences["editor"] = [new() { Sequence = [Direction.Down, Direction.Left], Action = TestHelpers.Key("F5") }];
        Assert.Contains("btn:Start", MappingAudit.FindDuplicates(c, "editor")["shift+tab"]);
    }
}
