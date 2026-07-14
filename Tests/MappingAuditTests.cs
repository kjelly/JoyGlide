using System.Collections.Generic;
using System.Linq;
using JoyGlide;
using Xunit;

public class MappingAuditTests
{
    [Fact] // The audit detects a genuine duplicate combo across button + gesture.
    public void FindDuplicates_detectsConflict()
    {
        var c = new AppConfig();
        c.Layer2Mappings["DPadUp"] = TestHelpers.Combo("下一分頁", "Ctrl", "Tab");
        c.LeftStickGestures[Direction.Right] = TestHelpers.Combo("下一分頁", "Ctrl", "Tab");

        var dups = MappingAudit.FindDuplicates(c, "anyapp");

        Assert.True(dups.ContainsKey("ctrl+tab"));
        Assert.Equal(2, dups["ctrl+tab"].Count);
    }

    [Fact] // Distinct bindings produce no duplicates.
    public void FindDuplicates_cleanConfig_isEmpty()
    {
        var c = new AppConfig();
        c.Layer2Mappings["DPadUp"] = TestHelpers.Combo("max", "Win", "Up");
        c.Layer2Mappings["DPadDown"] = TestHelpers.Combo("min", "Win", "Down");
        Assert.Empty(MappingAudit.FindDuplicates(c, "anyapp"));
    }

    [Fact] // Group resolution feeds the audit: a per-app override that collides with a group binding is caught.
    public void FindDuplicates_acrossGroupAndProcess()
    {
        var c = new AppConfig();
        c.ProcessGroups["terminal"] = new List<string> { "wave" };
        // group gesture + process button both Ctrl+R → conflict when wave is focused
        c.AppSpecificLeftStickGestures["terminal"] = new()
        {
            [Direction.Left] = TestHelpers.Combo("hist", "Ctrl", "R"),
        };
        c.AppSpecificLayer2Mappings["wave"] = new()
        {
            ["DPadLeft"] = TestHelpers.Combo("hist", "Ctrl", "R"),
        };
        Assert.True(MappingAudit.FindDuplicates(c, "wave").ContainsKey("ctrl+r"));
    }

    [Fact] // INVARIANT: the shipped config.json has no duplicate bindings in any configured process's context.
    public void ShippedConfig_hasNoDuplicates()
    {
        var c = TestHelpers.LoadRepoConfig();

        // Every process that has any group/app-specific config, plus a plain global one.
        var procs = new SortedSet<string>(System.StringComparer.OrdinalIgnoreCase) { "explorer" };
        foreach (var members in c.ProcessGroups.Values)
            foreach (var m in members) procs.Add(m);
        foreach (var k in c.AppSpecificMappings.Keys) procs.Add(k);
        foreach (var k in c.AppSpecificLayer2Mappings.Keys) procs.Add(k);
        foreach (var k in c.AppSpecificLeftStickGestures.Keys) procs.Add(k);
        foreach (var k in c.AppSpecificRightStickGestures.Keys) procs.Add(k);
        foreach (var k in c.AppSpecificLeftStickGestureSequences.Keys) procs.Add(k);
        foreach (var k in c.AppSpecificRightStickGestureSequences.Keys) procs.Add(k);

        var failures = new List<string>();
        foreach (var p in procs)
        {
            var dups = MappingAudit.FindDuplicates(c, p);
            if (dups.Count > 0)
                failures.Add($"{p}: " + string.Join(", ",
                    dups.Select(d => $"[{d.Key}] <- {string.Join('+', d.Value)}")));
        }
        Assert.True(failures.Count == 0, "Duplicate bindings found:\n" + string.Join("\n", failures));
    }
}
