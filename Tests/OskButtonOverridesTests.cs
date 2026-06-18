using System.Collections.Generic;
using System.Linq;
using JoyGlide;
using Xunit;

public class OskButtonOverridesTests
{
    [Fact] // The shipped OskButtonOverrides block exists and covers
           // the buttons documented in AGENTS.md §6.1
           // (Y→Space, X→Backspace, B→ShowOSK, A→MouseLeftClick,
           //  RB→Right, LB→Left).
    public void ShippedConfig_hasExpectedOskOverrides()
    {
        var c = TestHelpers.LoadRepoConfig();

        Assert.NotNull(c.OskButtonOverrides);
        foreach (var k in new[] { "Y", "X", "B", "A", "RB", "LB" })
            Assert.True(c.OskButtonOverrides.ContainsKey(k),
                $"OskButtonOverrides must define a mapping for {k} (AGENTS.md §6.1).");

        // RT MUST NOT be listed — the OSK override mechanism is not the way
        // RT is remapped; that is EnableOskRtSwitchInputMethod's job.
        Assert.False(c.OskButtonOverrides.ContainsKey("RT"),
            "RT must not appear in OskButtonOverrides (see AGENTS.md §6.1 RT clause).");
    }

    [Fact] // The shipped OSK override mappings carry the exact Action + VK that
           // AGENTS.md §6.1 promises. Any drift should fail the test loudly.
    public void ShippedConfig_oskOverrideActions()
    {
        var c = TestHelpers.LoadRepoConfig();

        // Y → Space (send Space)
        var y = c.OskButtonOverrides["Y"];
        Assert.Equal("KeyPress", y.Action);
        Assert.Equal("Space", y.VirtualKey);

        // X → Backspace
        var x = c.OskButtonOverrides["X"];
        Assert.Equal("KeyPress", x.Action);
        Assert.Equal("Backspace", x.VirtualKey);

        // B → ShowOSK (toggle / close the on-screen keyboard from inside the OSK)
        var b = c.OskButtonOverrides["B"];
        Assert.Equal("ShowOSK", b.Action);

        // A → Enter (sends Enter to commit text in the focused OSK field)
        var a = c.OskButtonOverrides["A"];
        Assert.Equal("KeyPress", a.Action);
        Assert.Equal("Enter", a.VirtualKey);

        // RB → MouseLeftClick (the user clicks OSK keys with RB)
        var rb = c.OskButtonOverrides["RB"];
        Assert.Equal("MouseLeftClick", rb.Action);

        // LB → Arrow Left (focus left in OSK)
        var lb = c.OskButtonOverrides["LB"];
        Assert.Equal("KeyPress", lb.Action);
        Assert.Equal("Left", lb.VirtualKey);
    }

    [Fact] // The shipped OskButtonOverrides do NOT introduce Layer-2 duplicates,
           // so the existing ShippedConfig_hasNoDuplicates invariant still holds
           // even though RB / LB / A now have an extra binding tier. AGENTS.md
           // §6.1 makes this expectation explicit: the OSK tier is exempt from
           // the global cross-application consistency rule.
    public void ShippedConfig_oskOverridesAreNotLayer2Duplicates()
    {
        var c = TestHelpers.LoadRepoConfig();

        // Build the set of Layer-2 signatures across all configured processes.
        // If OSK overrides leaked into Layer 2, this would surface here.
        var procs = new SortedSet<string>(System.StringComparer.OrdinalIgnoreCase) { "explorer" };
        foreach (var members in c.ProcessGroups.Values)
            foreach (var m in members) procs.Add(m);
        foreach (var k in c.AppSpecificMappings.Keys) procs.Add(k);
        foreach (var k in c.AppSpecificLayer2Mappings.Keys) procs.Add(k);

        var failures = new List<string>();
        // Keys that OskButtonOverrides is allowed to re-target. These are
        // explicitly exempt from the Layer-2 cross-process consistency rule
        // (AGENTS.md §6.1).
        var oskExemptButtons = new[] { "btn:Y", "btn:X", "btn:B", "btn:A", "btn:RB", "btn:LB" };
        foreach (var p in procs)
        {
            var dups = MappingAudit.FindDuplicates(c, p);
            foreach (var kv in dups)
            {
                // The OSK override keys are exempt — they are intentionally
                // re-targeted in OSK mode. Anything else that duplicates is a
                // real bug.
                if (kv.Value.All(label => label.StartsWith("btn:") &&
                                          oskExemptButtons.Contains(label)))
                    continue;
                failures.Add($"{p}: [{kv.Key}] <- {string.Join('+', kv.Value)}");
            }
        }
        Assert.True(failures.Count == 0,
            "Non-OSK-override Layer-2 duplicates found:\n" + string.Join("\n", failures));
    }

    [Fact] // The override dictionary round-trips through JSON unchanged. This guards
           // against future refactors that rename the property or break its
           // converter chain.
    public void OskOverrides_roundTrip()
    {
        var c = new AppConfig();
        c.OskButtonOverrides["Y"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Space", Label = "y" };
        c.OskButtonOverrides["X"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Backspace", Label = "x" };
        c.OskButtonOverrides["B"] = new ButtonAction { Action = "ShowOSK", Label = "b" };
        c.OskButtonOverrides["A"] = new ButtonAction { Action = "MouseLeftClick", Label = "a" };
        c.OskButtonOverrides["RB"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Right", Label = "rb" };
        c.OskButtonOverrides["LB"] = new ButtonAction { Action = "KeyPress", VirtualKey = "Left", Label = "lb" };

        var round = TestHelpers.RoundTrip(c);

        Assert.Equal(6, round.OskButtonOverrides.Count);
        Assert.Equal("MouseLeftClick", round.OskButtonOverrides["A"].Action);
        Assert.Equal("Right", round.OskButtonOverrides["RB"].VirtualKey);
        Assert.Equal("Left", round.OskButtonOverrides["LB"].VirtualKey);
    }
}
