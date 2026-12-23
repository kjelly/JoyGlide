namespace JoyGlide;

internal enum MappingScope { Suspended, Pointer, Full, Launcher, NativeXbox }

internal static class ForegroundPolicy
{
    // GetForegroundApp returns a lower-case executable name without .exe.
    // Game Bar is a separate foreground app and remains a launcher entry point.
    internal static bool IsXboxApp(string process) =>
        process is "xboxpcapp" or "xboxpcappce" or "xboxpcappft";

    internal static bool MapsInput(this MappingScope scope) =>
        scope is MappingScope.Full or MappingScope.Pointer or MappingScope.Launcher;

    // The Xbox session also contains ordinary desktop apps. Only the foreground
    // window matters here, never the presence of a launcher in the background.
    internal static MappingScope Resolve(HelperMode mode, bool paused, bool xbox,
        string process, string? imagePath, AppConfig config, IntPtr hwnd, Func<IntPtr, bool> fullscreen)
    {
        // Unlike a suspended game, Xbox itself owns every input, even global
        // chords. This applies on the desktop too, regardless of mode overrides.
        if (IsXboxApp(process)) return MappingScope.NativeXbox;
        if (paused || mode == HelperMode.Gamepad) return MappingScope.Suspended;
        if (mode == HelperMode.Mouse) return MappingScope.Full;

        if (xbox)
        {
            // During startup and focus changes, don't type into an unknown window.
            if (process.Length == 0) return MappingScope.Suspended;
            if (process is "gamebar" or "xboxgamebarwidgets")
                return MappingScope.Pointer;
            if (process is "systemsettings" or "msedge" or "joyglide" ||
                InGroup(config, "browser", process) || InGroup(config, "terminal", process) ||
                InGroup(config, "texteditor", process))
                return MappingScope.Full;
        }

        if (process is "explorer" or "shellexperiencehost" or "searchhost")
            return MappingScope.Full;
        if (config.FullscreenWhitelist != null)
            foreach (string app in config.FullscreenWhitelist)
                if (process.Equals(app.Trim(), StringComparison.OrdinalIgnoreCase))
                    return MappingScope.Full;
        if (config.AppSpecificMappings.ContainsKey(process) || (!xbox && config.AppSpecificModes.ContainsKey(process)))
            return MappingScope.Full;

        // Windowed games can retain a caption even in the Xbox session.
        if (xbox && imagePath != null &&
            (imagePath.Contains(@"\steamapps\common\", StringComparison.OrdinalIgnoreCase) ||
             imagePath.Contains(@"\XboxGames\", StringComparison.OrdinalIgnoreCase)))
            return MappingScope.Suspended;
        return fullscreen(hwnd) ? MappingScope.Suspended : MappingScope.Full;
    }

    private static bool InGroup(AppConfig config, string group, string process) =>
        config.ProcessGroups.TryGetValue(group, out var members) &&
        members.Contains(process, StringComparer.OrdinalIgnoreCase);
}
