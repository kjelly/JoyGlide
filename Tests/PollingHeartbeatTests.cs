using JoyGlide;
using Xunit;

public class PollingHeartbeatTests
{
    [Fact]
    public void ReportsLiveButStalledOperationOnceAndRearmsAfterProgress()
    {
        var heartbeat = new PollingHeartbeat();
        heartbeat.Progress(1000, "controller drivers");
        Assert.Null(heartbeat.TryReportStall(5999, 5000));
        Assert.Contains("controller drivers", heartbeat.TryReportStall(6000, 5000));
        Assert.Null(heartbeat.TryReportStall(7000, 5000));
        heartbeat.Progress(8000, "configuration");
        Assert.Null(heartbeat.TryReportStall(8100, 5000));
        Assert.Contains("configuration", heartbeat.TryReportStall(13000, 5000));
    }
}
