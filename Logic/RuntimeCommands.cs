using System.Text.Json;

namespace JoyGlide;

partial class Program
{
    private static readonly InputCommandQueue InputCommands = new();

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

    internal static ConfigurationService CreateConfigurationService(string directory) =>
        new(directory, InputCommands, PublishConfiguration, PublishLearned, Log,
            detail => _uiSyncContext?.Post(_ => _trayContext?.ShowConfigErrorNotification(detail), null));

    internal static void QueueConfiguration(ConfigurationSnapshot snapshot, bool save = false) =>
        Configuration.QueueEdit(snapshot, save);

    private static void PublishConfiguration(PreparedConfiguration prepared)
    {
        var candidate = prepared.Values;
        // Finish all mutations before publishing the reference to HID/UI readers.
        TransitionTo(Direction.None);
        ReleaseAllButtons();
        ParseDInputConfig(candidate.DInput);
        _config = candidate;
        _baseMode = prepared.Mode;
        _libraryVK = candidate.LibraryButtonVK;
        _ccVK = candidate.CommandCenterButtonVK;
        ConfigureCalibrators();
        _uiSyncContext?.Post(_ => _trayContext?.UpdateTrayUI(), null);
    }
}
