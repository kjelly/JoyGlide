using System.Text.Json;

namespace JoyGlide;

partial class Program
{
    private static readonly InputCommandQueue InputCommands = new();
    private static readonly object ConfigurationPreviewKey = new();

    internal static void PostInputCommand(Action command) => InputCommands.Post(command);
    internal static void DrainInputCommands() => InputCommands.Drain();

    internal static void QueueQuickAction(ButtonAction action)
    {
        string snapshot = JsonSerializer.Serialize(action);
        PostInputCommand(() =>
        {
            // A queued menu action may outlive its original foreground window.
            if (ForegroundPolicy.IsXboxApp(GetActiveProcessName())) return;
            var command = JsonSerializer.Deserialize<ButtonAction>(snapshot)!;
            ParseButtonAction(command);
            ExecuteButtonAction(command, true);
            ExecuteButtonAction(command, false);
            Log($"[QuickAction] Executed: {command.Action} ({command.Label})");
        });
    }

    internal static void QueueConfiguration(ConfigurationSnapshot snapshot, bool save = false)
    {
        Action apply = () => ApplyConfiguration(snapshot.Restore(), save);
        if (save) PostInputCommand(apply);
        else InputCommands.PostLatest(ConfigurationPreviewKey, apply);
    }

    private static void ApplyConfiguration(AppConfig candidate, bool save)
    {
        MigrateAndEnforceMappingInvariants(candidate.ConfigurationVersion, candidate);
        ParseConfigurationKeys(candidate);
        ApplyModeMappings(candidate);
        // Finish all mutations before publishing the reference to HID/UI readers.
        TransitionTo(Direction.None);
        ReleaseAllButtons();
        _config = candidate;
        _baseMode = Enum.TryParse<HelperMode>(candidate.BaseMode, true, out var mode) ? mode : HelperMode.Auto;
        _libraryVK = candidate.LibraryButtonVK;
        _ccVK = candidate.CommandCenterButtonVK;
        ParseDInputConfig(candidate.DInput);
        ConfigureCalibrators();
        if (save) SaveConfiguration();
        _uiSyncContext?.Post(_ => _trayContext?.UpdateTrayUI(), null);
    }
}
