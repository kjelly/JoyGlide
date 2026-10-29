using JoyGlide;
using Xunit;

public class PollingPerformanceTests
{
    [Fact]
    public void BoundedWindowRetainsRecentOutliersAndExpiresOldOnes()
    {
        var performance = new PollingPerformance(100);
        Assert.Equal((0d, 0d, 0d), performance.Snapshot());
        performance.Record(100);
        performance.Record(50);
        for (int i = 0; i < 98; i++) performance.Record(1);
        Assert.Equal((2.48, 50d, 100d), performance.Snapshot());
        for (int i = 0; i < 100; i++) performance.Record(2);
        Assert.Equal((2d, 2d, 2d), performance.Snapshot());
    }
}
