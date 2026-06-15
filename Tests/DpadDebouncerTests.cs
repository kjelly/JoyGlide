using System.Collections.Generic;
using JoyGlide;
using Xunit;

public class DpadDebouncerTests
{
    const ushort Up = 0x01, Down = 0x02, Left = 0x04, Right = 0x08;
    const int Deb = 30;   // ms
    const int Tick = 10;  // ms per poll

    // Committed mask at the END of each phase of (rawMask, durationMs).
    static ushort[] PhaseEnds(int debounceMs, params (ushort raw, int durMs)[] phases)
    {
        var d = new DpadDebouncer();
        long t = 0;
        var ends = new List<ushort>();
        ushort c = 0;
        foreach (var (raw, durMs) in phases)
        {
            for (int i = 0; i < durMs / Tick; i++) { c = d.Update(raw, t, debounceMs); t += Tick; }
            ends.Add(c);
        }
        return ends.ToArray();
    }

    // Distinct committed-state transitions across the whole run (deduped).
    static List<ushort> Transitions(int debounceMs, params (ushort raw, int durMs)[] phases)
    {
        var d = new DpadDebouncer();
        long t = 0;
        var tr = new List<ushort>();
        ushort last = 0; bool first = true;
        foreach (var (raw, durMs) in phases)
            for (int i = 0; i < durMs / Tick; i++)
            {
                ushort c = d.Update(raw, t, debounceMs);
                if (first || c != last) { tr.Add(c); last = c; first = false; }
                t += Tick;
            }
        return tr;
    }

    [Fact] // A cardinal press must persist for debounceMs before committing.
    public void CardinalPress_needsDebounce()
    {
        var ends = PhaseEnds(Deb, (Right, 10));          // only 10 ms < 30 ms
        Assert.Equal((ushort)0, ends[0]);                // not committed yet

        ends = PhaseEnds(Deb, (Right, 40));              // 40 ms >= 30 ms
        Assert.Equal(Right, ends[0]);                    // now committed
    }

    [Fact] // THE regression for this report: a brief mid-press dropout must NOT cause
           // release + re-press (which would fire Alt+Tab twice).
    public void ContactBounce_doesNotDoubleFire()
    {
        var tr = Transitions(Deb, (Right, 60), ((ushort)0, 10), (Right, 60), ((ushort)0, 60));
        Assert.Equal(new List<ushort> { (ushort)0, Right, (ushort)0 }, tr);   // initial commit now waits for debounce
    }

    [Fact] // Hold ↙ then up → commits Up (not stuck on the diagonal).
    public void HoldBackLeft_thenUp_commitsUp()
    {
        var ends = PhaseEnds(Deb, ((ushort)(Down | Left), 100), (Up, 40));
        Assert.Equal((ushort)(Down | Left), ends[0]);
        Assert.Equal(Up, ends[1]);
    }

    [Fact] // A transient up-left flicker on an up-press never fires the diagonal.
    public void UpPress_withTransientUpLeftFlicker_neverCommitsDiagonal()
    {
        var ends = PhaseEnds(Deb, ((ushort)(Up | Left), 10), (Up, 200));
        Assert.Equal(Up, ends[1]);
        // the flicker phase never committed the diagonal
        Assert.NotEqual((ushort)(Up | Left), ends[0]);
    }

    [Fact] // Intentional, held diagonal still fires.
    public void IntentionalHeldDiagonal_commits()
    {
        var ends = PhaseEnds(Deb, ((ushort)0, 20), ((ushort)(Down | Left), 200));
        Assert.Equal((ushort)(Down | Left), ends[1]);
    }

    [Fact] // Rolling between diagonals updates the committed state (no stick).
    public void RollBetweenDiagonals_updatesCommitted()
    {
        var ends = PhaseEnds(Deb, ((ushort)(Down | Left), 80), ((ushort)(Down | Right), 80));
        Assert.Equal((ushort)(Down | Left), ends[0]);
        Assert.Equal((ushort)(Down | Right), ends[1]);
    }

    [Fact] // Deliberate taps with a real gap each register (presses take debounceMs to commit).
    public void TapsWithRealGap_eachRegister()
    {
        var tr = Transitions(Deb, (Up, 60), ((ushort)0, 60), (Down, 60), ((ushort)0, 60));
        Assert.Equal(new List<ushort> { (ushort)0, Up, (ushort)0, Down, (ushort)0 }, tr);
    }
}
