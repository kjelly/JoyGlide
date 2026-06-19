using JoyGlide;
using Xunit;

public class LtTuningTests
{
    // --- Analog factor ---

    [Fact]
    public void Analog_belowThreshold_isZero()
        => Assert.Equal(0.0, LtTuning.AnalogFactor(20, 30));

    [Fact]
    public void Analog_full_isOne()
        => Assert.Equal(1.0, LtTuning.AnalogFactor(255, 30), 9);

    [Fact]
    public void Analog_midway_isProportional()
    {
        // threshold 30, val 142.5 -> (142.5-30)/(255-30) = 0.5
        Assert.Equal(0.5, LtTuning.AnalogFactor(143, 30), 2);
    }

    // --- Digital ramp ---

    [Fact]
    public void Digital_notHeld_isZero()
        => Assert.Equal(0.0, LtTuning.DigitalRampFactor(0, 600));

    [Fact]
    public void Digital_rampsLinearlyThenSaturates()
    {
        Assert.Equal(0.5, LtTuning.DigitalRampFactor(300, 600), 9);
        Assert.Equal(1.0, LtTuning.DigitalRampFactor(600, 600), 9);
        Assert.Equal(1.0, LtTuning.DigitalRampFactor(5000, 600), 9); // clamped
    }

    [Fact]
    public void Digital_zeroRamp_isImmediatelyFull()
        => Assert.Equal(1.0, LtTuning.DigitalRampFactor(1, 0));

    // --- Repeat-interval scale (the anti-flood core) ---

    [Fact] // No LT pressure => no speed-up (scale 1).
    public void Scale_noLt_isUnchanged()
        => Assert.Equal(1.0, LtTuning.RepeatIntervalScale(60, 0.0, 30, 8), 9);

    [Fact] // Full LT reaches exactly the configured max rate (30 Hz => 33.3 ms).
    public void Scale_fullLt_hitsMaxRate()
    {
        double scale = LtTuning.RepeatIntervalScale(60, 1.0, 30, 8);
        double interval = 60 * scale;
        Assert.Equal(1000.0 / 30.0, interval, 6); // ~33.33 ms
    }

    [Fact] // The old "1 - lt*limit" form could hit 0; the rate model with floor
           // can NEVER produce a near-zero interval, even with an absurd max rate.
    public void Scale_neverFloods_evenWithHugeMaxRate()
    {
        double scale = LtTuning.RepeatIntervalScale(60, 1.0, 100000, 8);
        double interval = 60 * scale;
        Assert.True(interval >= 8.0, $"interval {interval} fell below the 8ms floor");
    }

    [Fact] // If the base is already faster than the cap, LT must not slow it down.
    public void Scale_baseFasterThanCap_doesNotSlow()
    {
        // base 10ms = 100 Hz, cap 30 Hz: scale stays 1 (no slow-down).
        Assert.Equal(1.0, LtTuning.RepeatIntervalScale(10, 1.0, 30, 8), 9);
    }

    [Fact] // Rate (not interval) is interpolated linearly: half LT sits halfway in
           // RATE between base and max, i.e. interval = 1000/((baseRate+maxRate)/2).
    public void Scale_halfLt_interpolatesRate()
    {
        double baseInterval = 100; // 10 Hz
        double scale = LtTuning.RepeatIntervalScale(baseInterval, 0.5, 30, 8);
        double interval = baseInterval * scale;
        double expected = 1000.0 / (10.0 + 0.5 * (30.0 - 10.0)); // 1000/20 = 50ms
        Assert.Equal(expected, interval, 6);
    }
}
