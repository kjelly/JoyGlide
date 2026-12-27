using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text.Json;
using JoyGlide;
using Xunit;

public class SettingsFormTests
{
    [Fact]
    public void SavingMouseSpeedAndReloadingPreservesEveryShippedBinding()
    {
        static string Bindings(AppConfig c) => JsonSerializer.Serialize(new
        {
            c.EnableRightStickMouse, c.EnableButtonMappings, c.EnableLeftStickMapping, c.KeyMode,
            c.EnableStickGestures, c.EnableOskRtSwitchInputMethod, c.EnableStartBackToggle,
            c.ButtonMappings, c.AppSpecificMappings, c.Layer2Mappings, c.AppSpecificLayer2Mappings,
            c.ProcessGroups, c.AppSpecificModes, c.GameModeMappings,
            c.LeftStickGestures, c.RightStickGestures, c.AppSpecificLeftStickGestures, c.AppSpecificRightStickGestures,
            c.LeftStickGestureSequences, c.RightStickGestureSequences,
            c.AppSpecificLeftStickGestureSequences, c.AppSpecificRightStickGestureSequences,
            c.QuickActions, c.AppSpecificQuickActions, c.LongPressLibraryAction, c.LongPressControlCenterAction
        });

        WithForm((form, draft, flags) =>
        {
            string path = Program.ConfigFilePath;
            var original = TestHelpers.LoadRepoConfig();
            draft.MouseSpeed = original.MouseSpeed + 1;
            typeof(SettingsForm).GetMethod("SaveDraft", flags)!.Invoke(form, null);
            Program.DrainInputCommands();
            Assert.True(Program.Configuration.FlushAsync().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult());
            var loaded = ConfigurationBuilder.FromFile(File.ReadAllText(path)).Values;
            Assert.Equal(draft.MouseSpeed, loaded.MouseSpeed);
            Assert.Equal(Bindings(original), Bindings(loaded));
            Assert.False(File.Exists(path + ".tmp"));
        });
    }

    [Fact]
    public void SavePreviewAndDiscardKeepTheLastExplicitSave()
    {
        WithForm((form, draft, flags) =>
        {
            string path = Program.ConfigFilePath;
            draft.MouseSpeed = 8;
            typeof(SettingsForm).GetMethod("SaveDraft", flags)!.Invoke(form, null);
            draft.MouseSpeed = 9;
            Program.QueueConfiguration(new ConfigurationSnapshot(draft));
            Program.DrainInputCommands();
            Assert.Equal(9, Program._config.MouseSpeed);
            Assert.True(Program.Configuration.FlushAsync().WaitAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult());
            Assert.Equal(8, JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), TestHelpers.JsonOpts)!.MouseSpeed);
            typeof(SettingsForm).GetMethod("RestoreSnapshot", flags)!.Invoke(form, null);
            Program.DrainInputCommands();
            Assert.Equal(8, Program._config.MouseSpeed);
            Assert.Equal(8, ConfigurationBuilder.FromFile(File.ReadAllText(path)).Values.MouseSpeed);
        });
    }

    [Fact]
    public void EditingAndDiscardingFormNeverMutatesPublishedCollections()
    {
        WithForm((form, draft, flags) =>
        {
            var published = Program._config;
            draft.LeftStickGestures.Clear();
            Assert.NotEmpty(published.LeftStickGestures);
            typeof(SettingsForm).GetMethod("RestoreSnapshot", flags)!.Invoke(form, null);
            Assert.Same(published, Program._config);
            Program.DrainInputCommands();
            Assert.NotEmpty(Program._config.LeftStickGestures);
            Assert.NotEmpty(Program._config.LeftStickGestures.Values.First(a => a.Action == "ComboPress").ParsedVirtualKeys);
            Assert.True(Program.Configuration.Stop(3000));
            Assert.Equal(ConfigurationDefaults.ReadEmbeddedDefaultConfig(), File.ReadAllText(Program.ConfigFilePath));
        });
    }

    private static void WithForm(Action<SettingsForm, AppConfig, BindingFlags> check)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var previous = Program.Configuration;
            var dir = Directory.CreateTempSubdirectory("JoyGlide-settings-");
            var service = Program.CreateConfigurationService(dir.FullName);
            var original = Program._config;
            var baseMode = Program._baseMode;
            var context = Program._uiSyncContext;
            try
            {
                Program._uiSyncContext = null;
                Program.Configuration = service;
                service.Initialize();
                using var form = new SettingsForm(); // Construct controls without showing a window.
                var flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var draft = (AppConfig)typeof(SettingsForm).GetField("_draft", flags)!.GetValue(form)!;
                check(form, draft, flags);
            }
            catch (Exception ex) { failure = ex; }
            finally
            {
                bool stopped = service.Stop(3000);
                Program.Configuration = previous;
                Program._config = original;
                Program._baseMode = baseMode;
                Program._uiSyncContext = context;
                Program.ConfigureCalibrators();
                if (stopped) dir.Delete(true);
                else failure ??= new TimeoutException("Settings worker failed to stop or flush.");
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        // The fixture replaces process-wide state. Always restore it before
        // allowing another STA test to start, including after OS suspension.
        bool completedOnTime = thread.Join(10000);
        if (!completedOnTime) thread.Join();
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
        Assert.True(completedOnTime, "Settings construction did not finish within 10 seconds.");
    }
}
