using JoyGlide;
using Xunit;

public class TriggerStateTests
{
    private const double Light = 30, Hard = 180, Ramp = 600, Dwell = 350;

    // --- Analog classification & factor ---

    [Fact]
    public void IntermediateReading_classifiesAnalog()
    {
        var t = new TriggerState();
        Assert.False(t.SeenAnalog);
        t.Update(120, Light, 0); // an in-between value
        Assert.True(t.SeenAnalog);
    }

    [Fact]
    public void DigitalReadings_stayDigital()
    {
        var t = new TriggerState();
        t.Update(0, Light, 0);
        t.Update(255, Light, 10);
        t.Update(0, Light, 20);
        Assert.False(t.SeenAnalog);
    }

    [Fact]
    public void Analog_factorIsPressure()
    {
        var t = new TriggerState();
        t.Update(255, Light, 0); // proves analog (255 alone wouldn't, so push an intermediate first)
        t.Update(143, Light, 10);
        double f = t.Factor(143, Light, Ramp, 10);
        Assert.Equal(0.5, f, 2); // (143-30)/(255-30) ≈ 0.5
    }

    [Fact]
    public void Digital_factorRampsWithHoldTime()
    {
        var t = new TriggerState();
        t.Update(255, Light, 1000);                 // press at t=1000 (digital)
        Assert.Equal(0.0, t.Factor(255, Light, Ramp, 1000), 9);   // just pressed
        Assert.Equal(0.5, t.Factor(255, Light, Ramp, 1300), 9);   // +300ms of 600 ramp
        Assert.Equal(1.0, t.Factor(255, Light, Ramp, 1600), 9);   // +600ms saturated
    }

    [Fact]
    public void Release_resetsHold()
    {
        var t = new TriggerState();
        t.Update(255, Light, 1000);
        t.Update(0, Light, 1200);                   // released
        t.Update(255, Light, 5000);                 // re-pressed later
        Assert.Equal(0.0, t.Factor(255, Light, Ramp, 5000), 9); // ramp restarts from 0
    }

    // --- Hard zone ---

    [Fact]
    public void Analog_hard_isPressureThreshold()
    {
        var t = new TriggerState();
        t.Update(100, Light, 0); // analog
        Assert.False(t.IsHard(100, Light, Hard, Dwell, 0));   // below hard
        Assert.True(t.IsHard(200, Light, Hard, Dwell, 0));    // above hard
    }

    [Fact]
    public void Digital_hard_isDwell()
    {
        var t = new TriggerState();
        t.Update(255, Light, 1000);                              // digital press
        Assert.False(t.IsHard(255, Light, Hard, Dwell, 1000));  // just pressed -> not hard
        Assert.False(t.IsHard(255, Light, Hard, Dwell, 1300));  // 300ms < 350 dwell
        Assert.True(t.IsHard(255, Light, Hard, Dwell, 1400));   // 400ms >= 350 -> hard
    }

    [Fact]
    public void NotPressed_isNeverHard()
    {
        var t = new TriggerState();
        t.Update(0, Light, 0);
        Assert.False(t.IsHard(0, Light, Hard, Dwell, 99999));
    }
}
