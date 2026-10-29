using System.Reflection;
using System.Runtime.ExceptionServices;
using JoyGlide;
using Xunit;

public class SettingsFormTests
{
    [Fact]
    public void EditingAndDiscardingFormNeverMutatesPublishedCollections()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            var original = Program._config;
            var baseMode = Program._baseMode;
            var context = Program._uiSyncContext;
            try
            {
                Program._uiSyncContext = null;
                Program._config = TestHelpers.LoadRepoConfig();
                var published = Program._config;
                using var form = new SettingsForm(); // Construct controls without showing a window.
                var flags = BindingFlags.NonPublic | BindingFlags.Instance;
                var draft = (AppConfig)typeof(SettingsForm).GetField("_draft", flags)!.GetValue(form)!;
                draft.LeftStickGestures.Clear();
                Assert.NotEmpty(published.LeftStickGestures);
                typeof(SettingsForm).GetMethod("RestoreSnapshot", flags)!.Invoke(form, null);
                Assert.Same(published, Program._config);
                Program.DrainInputCommands();
                Assert.NotEmpty(Program._config.LeftStickGestures);
                Assert.NotEmpty(Program._config.LeftStickGestures.Values.First(a => a.Action == "ComboPress").ParsedVirtualKeys);
            }
            catch (Exception ex) { failure = ex; }
            finally
            {
                Program._config = original;
                Program._baseMode = baseMode;
                Program._uiSyncContext = context;
                Program.ConfigureCalibrators();
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(10000), "Settings construction did not finish.");
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
