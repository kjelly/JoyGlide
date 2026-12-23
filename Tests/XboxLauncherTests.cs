using System.Runtime.ExceptionServices;
using JoyGlide;
using Xunit;

public class XboxLauncherTests
{
    [Fact]
    public void MenuSelectsEachRegisteredAppWithoutLaunchingIt()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var selected = new List<string>();
                var apps = XboxLauncher.CreateActions();
                Assert.Equal(new[] { "Chrome", "Tabby", "ChatGPT" }, apps.Select(a => a.Label));
                void Select(Action<QuickActionOverlay> navigate)
                {
                    using var form = new QuickActionOverlay(apps, a => selected.Add(a.Path), xboxLauncher: true);
                    navigate(form);
                    form.Confirm();
                }
                Select(f => { f.MoveRight(); f.MoveLeft(); });
                Select(f => f.MoveDown());
                Select(f => f.MoveUp());
                Assert.Equal(new[]
                {
                    @"shell:AppsFolder\Chrome",
                    @"shell:AppsFolder\org.tabby",
                    @"shell:AppsFolder\OpenAI.Codex_2p2nqsd0c76g0!App"
                }, selected);
                using var cancelled = new QuickActionOverlay(apps, a => selected.Add(a.Path), xboxLauncher: true);
                cancelled.Close();
                Assert.Equal(3, selected.Count);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(10000));
        if (failure != null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
