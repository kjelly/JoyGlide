using JoyGlide;
using Xunit;

public class StickRangeCalibratorTests
{
    // Feed the same sustained magnitude along +X for enough frames to lock a
    // plateau, then read back what full-deflection now maps to.
    private static short DriveToPlateau(StickRangeCalibrator cal, short reach)
    {
        short outX = reach;
        for (int i = 0; i < 30; i++)
        {
            var (nx, _) = cal.Normalize(reach, 0);
            outX = nx;
        }
        return outX;
    }

    [Fact] // An XInput pad that already reaches full-scale must pass through ~unchanged.
    public void FullScaleDevice_isPassThrough()
    {
        var cal = new StickRangeCalibrator();
        short outX = DriveToPlateau(cal, 32767);
        Assert.InRange(outX, 32600, 32767); // learnedMax≈32767 -> factor≈1
    }

    [Fact] // A Switch-like pad reaching only ~27000 must be boosted so full
           // deflection drives the canonical full-scale (the core fix).
    public void ShortReachDevice_isBoostedToFullScale()
    {
        var cal = new StickRangeCalibrator();
        short outX = DriveToPlateau(cal, 27000);
        Assert.True(cal.LearnedMax >= 26900 && cal.LearnedMax <= 27100,
            $"Expected learnedMax≈27000, got {cal.LearnedMax}");
        Assert.InRange(outX, 32000, 32767); // 27000 * (32767/27000) ≈ 32767
    }

    [Fact] // Before any plateau is observed, behaviour is identical to the old
           // fixed 32767 reference — no early over-boost.
    public void Unlearned_doesNotBoost()
    {
        var cal = new StickRangeCalibrator();
        var (nx, ny) = cal.Normalize(15000, 0); // single sample, no plateau yet
        Assert.Equal(0.0, cal.LearnedMax);
        Assert.Equal(15000, nx);
        Assert.Equal(0, ny);
    }

    [Fact] // A lone spike among steady samples must not form a tight plateau and
           // therefore must not inflate the learned reach.
    public void TransientSpike_isRejected()
    {
        var cal = new StickRangeCalibrator();
        for (int i = 0; i < 14; i++) cal.Normalize(27000, 0);
        cal.Normalize(32767, 0); // one spike breaks window tightness
        // Keep feeding the steady reach; the spike should never become learnedMax.
        for (int i = 0; i < 30; i++) cal.Normalize(27000, 0);
        Assert.True(cal.LearnedMax <= 27100,
            $"Spike must not inflate learnedMax; got {cal.LearnedMax}");
    }

    [Fact] // An unusually small reach is boosted but capped (MaxBoost=1.8), so the
           // cursor can't run away.
    public void TinyReach_isBoostCapped()
    {
        var cal = new StickRangeCalibrator();
        short outX = DriveToPlateau(cal, 12000); // 12000 -> divisor floored at 32767/1.8
        Assert.InRange(outX, 21000, 21800);      // 12000 * 1.8 ≈ 21600
    }

    [Fact] // Reset returns the calibrator to its unlearned state.
    public void Reset_clearsLearning()
    {
        var cal = new StickRangeCalibrator();
        DriveToPlateau(cal, 27000);
        Assert.True(cal.LearnedMax > 0);
        cal.Reset();
        Assert.Equal(0.0, cal.LearnedMax);
    }

    [Fact] // Reaching a new higher plateau must fire LearnedMaxChanged.
    public void LearnedMaxChanged_firesOnNewReach()
    {
        var cal = new StickRangeCalibrator();
        double observed = -1;
        cal.LearnedMaxChanged += v => observed = v;
        DriveToPlateau(cal, 27000);
        Assert.InRange(observed, 26900, 27100);
    }
}
