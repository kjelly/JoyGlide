namespace JoyGlide;

// A single config and process scope per lookup or UI rendering. An explicit
// "None" masks the inherited action. Only absent bindings fall through.
internal sealed class MappingResolver(AppConfig config, string? process)
{
    internal static readonly string[] DPad =
    [
        "DPadUp", "DPadDown", "DPadLeft", "DPadRight",
        "DPadLeftUp", "DPadRightUp", "DPadLeftDown", "DPadRightDown"
    ];
    internal static readonly string[] Layer2Face = ["A", "B", "X", "Y", "RB", "Start"];
    internal static readonly string[] Layer2Buttons = [..Layer2Face, ..DPad];

    private readonly List<string> _scope = ScopeKeys(config, process);

    internal static List<string> ScopeKeys(AppConfig config, string? process)
    {
        var keys = new List<string>();
        if (string.IsNullOrEmpty(process)) return keys;
        keys.Add(process);
        if (config.ProcessGroups != null)
            foreach (var group in config.ProcessGroups)
                if (group.Value?.Contains(process, StringComparer.OrdinalIgnoreCase) == true)
                    keys.Add(group.Key);
        return keys;
    }

    private (ButtonAction? action, bool appSpecific) Lookup<TKey>(TKey name,
        Dictionary<string, Dictionary<TKey, ButtonAction>>? profiles, Dictionary<TKey, ButtonAction>? global)
        where TKey : notnull
    {
        if (profiles != null)
            foreach (string key in _scope)
                if (profiles.TryGetValue(key, out var map) && map.TryGetValue(name, out var action))
                    return (action, true);
        return (global?.GetValueOrDefault(name), false);
    }

    internal (ButtonAction? action, bool appSpecific) Button(string name, bool layer2 = false, bool fallback = true)
    {
        if (layer2)
        {
            if (Layer2Buttons.Contains(name))
            {
                var found = Lookup(name, config.AppSpecificLayer2Mappings, config.Layer2Mappings);
                if (found.action != null) return found;
            }
            if (!fallback) return default;
        }
        return Lookup(name, config.AppSpecificMappings, config.ButtonMappings);
    }

    internal (ButtonAction? action, bool appSpecific) Gesture(Direction direction, bool left) =>
        left ? Lookup(direction, config.AppSpecificLeftStickGestures, config.LeftStickGestures)
             : Lookup(direction, config.AppSpecificRightStickGestures, config.RightStickGestures);

    /// <summary>A shortcut wheel cell; <paramref name="sector"/> is -1 with the stick centred.</summary>
    internal (ButtonAction? action, bool appSpecific) Wheel(int sector, int pad, bool rb = false) =>
        Lookup(ShortcutWheel.Key(sector, pad, rb), config.AppSpecificShortcutWheel, config.ShortcutWheel);

    /// <summary>The name shown on a block of the shortcut wheel; empty when it has none.</summary>
    internal string WheelTitle(int sector, bool rb = false)
    {
        string key = ShortcutWheel.BlockKey(sector, rb);
        if (config.AppSpecificShortcutWheelTitles != null)
            foreach (string scope in _scope)
                if (config.AppSpecificShortcutWheelTitles.TryGetValue(scope, out var titles) &&
                    titles.TryGetValue(key, out string? local))
                    return local ?? "";
        return config.ShortcutWheelTitles?.GetValueOrDefault(key) ?? "";
    }

    // Scope precedence is per stroke, never per list.
    private IEnumerable<(StickGestureSequence sequence, bool appSpecific)> Candidates(bool left)
    {
        var profiles = left ? config.AppSpecificLeftStickGestureSequences : config.AppSpecificRightStickGestureSequences;
        if (profiles != null)
            foreach (string key in _scope)
                if (profiles.TryGetValue(key, out var list) && list != null)
                    foreach (var entry in list)
                        if (entry is { Action: not null, Sequence.Count: > 0 }) yield return (entry, true);

        var global = left ? config.LeftStickGestureSequences : config.RightStickGestureSequences;
        if (global != null)
            foreach (var entry in global)
                if (entry is { Action: not null, Sequence.Count: > 0 }) yield return (entry, false);
    }

    internal ButtonAction? Sequence(List<Direction> stroke, bool left)
    {
        foreach (var (entry, _) in Candidates(left))
            if (entry.Sequence.SequenceEqual(stroke)) return entry.Action;
        return null;
    }

    internal IEnumerable<(StickGestureSequence sequence, bool appSpecific)> Sequences(bool left) =>
        Candidates(left).DistinctBy(item => string.Join(",", item.sequence.Sequence));
}
