using JoyGlide;
using Xunit;

public class GestureReleaseGateTests
{
    [Fact]
    public void BriefDipDuringTurnDoesNotCommitButSustainedReleaseDoes()
    {
        var gate = new GestureReleaseGate();
        Assert.False(gate.ShouldCommit(9000, 8000, 12000, 0));
        Assert.False(gate.ShouldCommit(9000, 8000, 12000, 20));
        Assert.False(gate.ShouldCommit(25000, 8000, 12000, 25));
        Assert.False(gate.ShouldCommit(9000, 8000, 12000, 50));
        Assert.False(gate.ShouldCommit(9000, 8000, 12000, 79));
        Assert.True(gate.ShouldCommit(9000, 8000, 12000, 80));
        gate.Reset();
        Assert.True(gate.ShouldCommit(0, 8000, 12000, 81));
    }
}
