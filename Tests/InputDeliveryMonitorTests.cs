using JoyGlide;
using Xunit;

public class InputDeliveryMonitorTests
{
    [Fact]
    public void CountsPartialAndFailedCallsWithoutFloodingLogs()
    {
        var monitor = new InputDeliveryMonitor();
        Assert.Null(monitor.Record(2, 2, 0, 0));
        Assert.Equal(0, monitor.FailedCalls);
        Assert.Contains("1/2", monitor.Record(2, 1, 5, 0));
        for (int i = 1; i < 5000; i++) Assert.Null(monitor.Record(1, 0, 0, i));
        Assert.Contains("Win32Error=5", monitor.Record(1, 0, 5, 5000));
        Assert.Equal(5001, monitor.FailedCalls);
        Assert.Null(monitor.Record(1, 1, 0, 6000));
    }
}
