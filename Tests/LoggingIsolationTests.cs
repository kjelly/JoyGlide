using JoyGlide;
using Xunit;

public class LoggingIsolationTests
{
    [Fact]
    public void BrokenConsoleSinkCannotInterruptInputRecoveryDiagnostics()
    {
        var original = Console.Out;
        try
        {
            Console.SetOut(new BrokenWriter());
            Program.Log("[PollLoop] recovery diagnostic with a closed output pipe");
            Program.LogVerbose("optional diagnostic");
        }
        finally { Console.SetOut(original); }
    }

    private sealed class BrokenWriter : StringWriter
    {
        public override void WriteLine(string? value) => throw new IOException("Output pipe is closed.");
    }
}
