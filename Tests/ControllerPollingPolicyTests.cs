using JoyGlide;
using Xunit;

public class ControllerPollingPolicyTests
{
    [Fact]
    public void ConnectedSlotsStayResponsiveWhileEmptySlotsBackOff()
    {
        var policy = new ControllerPollingPolicy();
        Assert.True(policy.ShouldPoll(0, 0));
        policy.Record(0, true, 0);
        policy.Record(1, false, 0);
        for (int tick = 10; tick < 500; tick += 10)
        {
            Assert.True(policy.ShouldPoll(0, tick));
            Assert.False(policy.ShouldPoll(1, tick));
        }
        Assert.True(policy.ShouldPoll(1, 500));
        policy.Record(1, true, 500);
        Assert.True(policy.ShouldPoll(1, 510));
    }

    [Theory]
    [InlineData(0u, true, 10u)]
    [InlineData(10u, false, 100u)]
    [InlineData(200u, true, 200u)]
    public void GyroIdleRateHonorsHardwareMinimum(uint minimum, bool active, uint expected) =>
        Assert.Equal(expected, ControllerPollingPolicy.GyroReportInterval(minimum, active));
}
