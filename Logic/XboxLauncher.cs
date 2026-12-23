using System.Diagnostics;

namespace JoyGlide;

internal static class XboxLauncher
{
    // Windows Start app IDs stay valid across package updates. In particular,
    // the ChatGPT desktop app on this Ally is registered by OpenAI.Codex.
    internal static List<ButtonAction> CreateActions() =>
    [
        App("Chrome", "Chrome"),
        App("Tabby", "org.tabby"),
        App("ChatGPT", "OpenAI.Codex_2p2nqsd0c76g0!App")
    ];

    private static ButtonAction App(string label, string id) =>
        new() { Label = label, Action = "RunProcess", Path = @"shell:AppsFolder\" + id };

    internal static void Launch(ButtonAction app)
    {
        if (ForegroundPolicy.IsXboxApp(Program.GetActiveProcessName())) return;
        using var process = Process.Start(new ProcessStartInfo(app.Path) { UseShellExecute = true });
        Program.Log($"[XboxLauncher] Requested {app.Label}");
    }
}
