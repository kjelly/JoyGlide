using System.Collections.Generic;
using JoyGlide;
using Xunit;

public class DpadDebouncerTests
{
    const ushort Up = 0x01, Down = 0x02, Left = 0x04, Right = 0x08;
    const int Deb = 30;   // ms
    const int Tick = 10;  // ms per poll

    // Feed phases of (rawMask, durationMs) at 10ms ticks; return the committed
    // mask at the END of each phase.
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

    // Every committed value seen across the whole run.
    static List<ushort> AllCommitted(int debounceMs, params (ushort raw, int durMs)[] phases)
    {
        var d = new DpadDebouncer();
        long t = 0;
        var seen = new List<ushort>();
        foreach (var (raw, durMs) in phases)
            for (int i = 0; i < durMs / Tick; i++) { seen.Add(d.Update(raw, t, debounceMs)); t += Tick; }
        return seen;
    }

    [Fact] // The reported regression: hold ↙ then press up must commit Up, not stick on the diagonal.
    public void HoldBackLeft_thenUp_commitsUp()
    {
        var ends = PhaseEnds(Deb, ((ushort)(Down | Left), 100), (Up, 40));
        Assert.Equal((ushort)(Down | Left), ends[0]);   // diagonal held → confirmed
        Assert.Equal(Up, ends[1]);                       // then up → Up (scroll), NOT stuck on back-left
    }

    [Fact] // Original scroll bug: a 10ms up-left flicker on an up-press must not fire the diagonal.
    public void UpPress_withTransientUpLeftFlicker_neverCommitsDiagonal()
    {
        var seen = AllCommitted(Deb, ((ushort)(Up | Left), 10), (Up, 200));
        Assert.DoesNotContain((ushort)(Up | Left), seen);   // flicker never confirmed
        Assert.Equal(Up, seen[^1]);                          // settles on Up
    }

    [Fact] // Rolling from one diagonal to another (no neutral) must not stick.
    public void RollBetweenDiagonals_updatesCommitted()
    {
        var ends = PhaseEnds(Deb, ((ushort)(Down | Left), 80), ((ushort)(Down | Right), 80));
        Assert.Equal((ushort)(Down | Left), ends[0]);
        Assert.Equal((ushort)(Down | Right), ends[1]);
    }

    [Fact] // Intentional, held diagonal still fires.
    public void IntentionalHeldDiagonal_commits()
    {
        var ends = PhaseEnds(Deb, ((ushort)0, 20), ((ushort)(Down | Left), 200));
        Assert.Equal((ushort)(Down | Left), ends[1]);
    }

    [Fact] // Quick cardinal taps (< debounce) are NOT eaten.
    public void QuickCardinalTaps_commitImmediately()
    {
        var ends = PhaseEnds(Deb, (Up, 20), ((ushort)0, 20), (Down, 20));
        Assert.Equal(Up, ends[0]);
        Assert.Equal((ushort)0, ends[1]);
        Assert.Equal(Down, ends[2]);
    }

    [Fact] // A sub-debounce diagonal tap is filtered out entirely.
    public void ShortDiagonalTap_belowThreshold_isIgnored()
    {
        var seen = AllCommitted(Deb, ((ushort)0, 20), ((ushort)(Down | Left), 20), ((ushort)0, 20));
        Assert.DoesNotContain((ushort)(Down | Left), seen);
    }
}
