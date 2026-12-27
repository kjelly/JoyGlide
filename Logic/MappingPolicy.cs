namespace JoyGlide;

// Validate persisted names before ParseConfigurationKeys, including numeric
// virtual keys and modifier aliases accepted by the key parser.
internal static class MappingPolicy
{
    internal static bool IsSystemShortcut(ButtonAction? action)
    {
        if (action == null) return false;
        if (IsSystemShortcut(action.DoubleTapAction)) return true;
        if (action.Action.Equals("ShowOSK", StringComparison.OrdinalIgnoreCase)) return true;
        if (action.Action.Equals("KeyPress", StringComparison.OrdinalIgnoreCase))
            return IsSystemKey((Keys)Program.ParseKeyName(action.VirtualKey));
        if (!action.Action.Equals("ComboPress", StringComparison.OrdinalIgnoreCase)) return false;

        bool alt = false, ctrl = false, tab = false, escape = false;
        foreach (string name in action.VirtualKeys ?? [])
        {
            var key = (Keys)Program.ParseKeyName(name);
            if (IsSystemKey(key)) return true;
            alt |= key is Keys.Menu or Keys.LMenu or Keys.RMenu;
            ctrl |= key is Keys.ControlKey or Keys.LControlKey or Keys.RControlKey;
            tab |= key == Keys.Tab;
            escape |= key == Keys.Escape;
        }
        return (alt && tab) || ((alt || ctrl) && escape);
    }

    private static bool IsSystemKey(Keys key) =>
        key is Keys.LWin or Keys.RWin or Keys.PrintScreen or >= Keys.VolumeMute and <= Keys.MediaPlayPause;

    internal static void Enforce(AppConfig config)
    {
        config.EnableRightStickMouse = true;
        config.ButtonMappings["RB"] = new() { Action = "MouseLeftClick", Label = "Mouse L-Click" };
        config.ButtonMappings["RT"] = new() { Action = "MouseRightClick", Label = "Mouse R-Click" };
        config.ButtonMappings.Remove("RT_Hard");
        config.Layer2Mappings.Remove("RT");
        config.Layer2Mappings.Remove("RT_Hard");
        foreach (var app in config.AppSpecificMappings.Values)
        {
            app.Remove("RB");
            app.Remove("RT");
            app.Remove("RT_Hard");
        }
        foreach (var app in config.AppSpecificLayer2Mappings.Values)
        {
            app.Remove("RT");
            app.Remove("RT_Hard");
        }
        config.GameModeMappings?.RemoveAll(m => m.TriggerButtons?.Any(b =>
            string.Equals(b, "RB", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(b, "RT", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(b, "RT_Hard", StringComparison.OrdinalIgnoreCase)) == true);

        Protect(config.ButtonMappings, config.AppSpecificMappings);
        Protect(config.Layer2Mappings, config.AppSpecificLayer2Mappings);
        Protect(config.LeftStickGestures, config.AppSpecificLeftStickGestures);
        Protect(config.RightStickGestures, config.AppSpecificRightStickGestures);
        Protect(config.ShortcutWheel, config.AppSpecificShortcutWheel);
        ProtectSequences(config.LeftStickGestureSequences, config.AppSpecificLeftStickGestureSequences);
        ProtectSequences(config.RightStickGestureSequences, config.AppSpecificRightStickGestureSequences);
    }

    // Removing redundant copies also prevents a local turbo/double-tap action
    // from changing a global shortcut while keeping the same key names.
    private static void Protect<TKey>(Dictionary<TKey, ButtonAction> global,
        Dictionary<string, Dictionary<TKey, ButtonAction>> profiles) where TKey : notnull
    {
        foreach (var profile in profiles.Values)
            foreach (var (key, action) in profile)
                if (IsSystemShortcut(action) || IsSystemShortcut(global.GetValueOrDefault(key)))
                    profile.Remove(key);
    }

    private static void ProtectSequences(List<StickGestureSequence> global,
        Dictionary<string, List<StickGestureSequence>> profiles)
    {
        foreach (var list in profiles.Values)
            list.RemoveAll(local => IsSystemShortcut(local.Action) || global.Any(binding =>
                binding.Sequence.SequenceEqual(local.Sequence) && IsSystemShortcut(binding.Action)));
    }
}
