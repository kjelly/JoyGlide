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

    [Fact]
    public void ReversalDwellKeepsStrokeAliveWhileCrossingCentre()
    {
        var gate = new GestureReleaseGate();
        long dwell = 300;
        Assert.False(gate.ShouldCommit(9000, 8000, 12000, 0, dwell));
        Assert.False(gate.ShouldCommit(0, 8000, 12000, 10, dwell));
        Assert.False(gate.ShouldCommit(9000, 8000, 12000, 20, dwell));
        // Reached the other side: the stroke goes on.
        Assert.False(gate.ShouldCommit(25000, 8000, 12000, 30, dwell));
        // Resting in the centre for the whole dwell is a release.
        Assert.False(gate.ShouldCommit(0, 8000, 12000, 100, dwell));
        Assert.False(gate.ShouldCommit(0, 8000, 12000, 100 + dwell - 1, dwell));
        Assert.True(gate.ShouldCommit(0, 8000, 12000, 100 + dwell, dwell));
    }
}
