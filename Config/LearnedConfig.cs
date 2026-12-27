using System.Collections.Generic;

namespace JoyGlide
{
    /// <summary>
    /// Values that JoyGlide itself learns at runtime and persists, kept separate
    /// from the hand-edited <see cref="AppConfig"/> so that user-written settings in
    /// <c>config.json</c> stay clean and reviewable in version control.
    ///
    /// Everything in this class is machine-written:
    ///  - Stick drift offsets (per-axis rest bias learned by <c>StartStickCalibration</c>)
    ///  - Stick range reaches (per-source sustained full-deflection magnitude learned by
    ///    <see cref="StickRangeCalibrator"/> as the user actually plays)
    ///
    /// Serialised to <c>config.learned.json</c> in the same per-user directory as
    /// <c>config.json</c>.  This file is intentionally gitignored / not part of the
    /// shipped repo config — every user's calibration starts from zero and is rebuilt
    /// from real controller behaviour.
    /// </summary>
    public sealed class LearnedConfig
    {
        internal LearnedConfig Copy()
        {
            var copy = (LearnedConfig)MemberwiseClone();
            copy.LStickRangeDInput = new(LStickRangeDInput);
            copy.RStickRangeDInput = new(RStickRangeDInput);
            return copy;
        }

        internal void KeepMissingDevices(LearnedConfig previous)
        {
            LStickRangeDInput ??= new();
            RStickRangeDInput ??= new();
            foreach (var pair in previous.LStickRangeDInput) LStickRangeDInput.TryAdd(pair.Key, pair.Value);
            foreach (var pair in previous.RStickRangeDInput) RStickRangeDInput.TryAdd(pair.Key, pair.Value);
        }

        // ---- Stick drift offsets (set by StartStickCalibration) ----
        public int RStickDriftOffsetX { get; set; } = 0;
        public int RStickDriftOffsetY { get; set; } = 0;
        public int LStickDriftOffsetX { get; set; } = 0;
        public int LStickDriftOffsetY { get; set; } = 0;

        // ---- Stick range reaches (set by StickRangeCalibrator.LearnedMaxChanged) ----
        public double RStickRangeXInput { get; set; } = 0.0;
        public double RStickRangeSwitch { get; set; } = 0.0;
        public Dictionary<string, double> RStickRangeDInput { get; set; } = new();

        public double LStickRangeXInput { get; set; } = 0.0;
        public double LStickRangeSwitch { get; set; } = 0.0;
        public Dictionary<string, double> LStickRangeDInput { get; set; } = new();
    }
}
