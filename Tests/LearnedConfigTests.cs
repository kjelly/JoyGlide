using System;
using System.IO;
using System.Reflection;
using System.Text.Json;
using JoyGlide;
using Xunit;

namespace JoyGlide.Tests
{
    /// <summary>
    /// Tests for the split between <c>config.json</c> (hand-edited) and
    /// <c>config.learned.json</c> (machine-written).  These guard the invariant that
    /// stick drift offsets and per-source reach plateaus live in the learned file
    /// and never get serialised into the user-edited config.
    /// </summary>
    public class LearnedConfigTests
    {
        [Fact]
        // INVARIANT: AppConfig must not carry any machine-learned field, so that a
        // user opening config.json sees only the settings they (or a future preset
        // author) intentionally set.
        public void AppConfig_hasNoLearnedFields()
        {
            var t = typeof(AppConfig);
            foreach (var name in new[]
            {
                "RStickDriftOffsetX", "RStickDriftOffsetY",
                "LStickDriftOffsetX", "LStickDriftOffsetY",
                "RStickRangeXInput", "RStickRangeSwitch",
                "LStickRangeXInput", "LStickRangeSwitch",
                "RStickRangeDInput", "LStickRangeDInput",
            })
            {
                Assert.Null(t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance));
            }
        }

        [Fact]
        // INVARIANT: LearnedConfig must own the 12 machine-written fields and they
        // must all default to a neutral (zero / empty) value so a brand-new user
        // gets no spurious offsets.
        public void LearnedConfig_defaultsToNeutral()
        {
            var lc = new LearnedConfig();
            Assert.Equal(0, lc.RStickDriftOffsetX);
            Assert.Equal(0, lc.RStickDriftOffsetY);
            Assert.Equal(0, lc.LStickDriftOffsetX);
            Assert.Equal(0, lc.LStickDriftOffsetY);
            Assert.Equal(0.0, lc.RStickRangeXInput);
            Assert.Equal(0.0, lc.RStickRangeSwitch);
            Assert.Equal(0.0, lc.LStickRangeXInput);
            Assert.Equal(0.0, lc.LStickRangeSwitch);
            Assert.Empty(lc.RStickRangeDInput);
            Assert.Empty(lc.LStickRangeDInput);
        }

        [Fact]
        // INVARIANT: A roundtrip through JSON preserves every learned field exactly.
        public void LearnedConfig_roundTripsThroughJson()
        {
            var lc = new LearnedConfig
            {
                RStickDriftOffsetX = 12,
                RStickDriftOffsetY = -7,
                LStickDriftOffsetX = 3,
                LStickDriftOffsetY = 0,
                RStickRangeXInput = 32760.5,
                RStickRangeSwitch = 27000.0,
                LStickRangeXInput = 32100.0,
                LStickRangeSwitch = 0.0,
                RStickRangeDInput = { ["guid-a"] = 28000.0 },
                LStickRangeDInput = { ["guid-b"] = 29500.0, ["guid-c"] = 30500.0 },
            };

            string json = JsonSerializer.Serialize(lc);
            var copy = JsonSerializer.Deserialize<LearnedConfig>(json);
            Assert.NotNull(copy);

            Assert.Equal(lc.RStickDriftOffsetX, copy!.RStickDriftOffsetX);
            Assert.Equal(lc.RStickDriftOffsetY, copy.RStickDriftOffsetY);
            Assert.Equal(lc.LStickDriftOffsetX, copy.LStickDriftOffsetX);
            Assert.Equal(lc.LStickDriftOffsetY, copy.LStickDriftOffsetY);
            Assert.Equal(lc.RStickRangeXInput, copy.RStickRangeXInput);
            Assert.Equal(lc.RStickRangeSwitch, copy.RStickRangeSwitch);
            Assert.Equal(lc.LStickRangeXInput, copy.LStickRangeXInput);
            Assert.Equal(lc.LStickRangeSwitch, copy.LStickRangeSwitch);
            Assert.Equal(28000.0, copy.RStickRangeDInput["guid-a"]);
            Assert.Equal(29500.0, copy.LStickRangeDInput["guid-b"]);
            Assert.Equal(30500.0, copy.LStickRangeDInput["guid-c"]);
        }

        [Fact]
        public void CalibrationSamplesOnlyConnectedFramesBeforeTheDeadlineAndCompletesOnce()
        {
            var session = new StickDriftCalibration();
            var learned = new LearnedConfig();
            Assert.True(session.Start(100));
            Assert.False(session.Update(100, true, -20, 4, 6, 12, learned));
            Assert.False(session.Start(120));
            Assert.False(session.Update(400, false, 0, 0, 0, 0, learned));
            Assert.False(session.Update(2099, true, 4, 6, 8, -16, learned));
            Assert.Equal(0, learned.LStickDriftOffsetX);
            Assert.True(session.Update(2100, true, 1000, 1000, 1000, 1000, learned));
            Assert.Equal((-8, 5, 7, -2), (learned.LStickDriftOffsetX, learned.LStickDriftOffsetY,
                learned.RStickDriftOffsetX, learned.RStickDriftOffsetY));
            Assert.False(session.Update(2101, true, 1, 1, 1, 1, learned));
            Assert.True(session.Start(3000));
            Assert.False(session.Update(5000, false, 0, 0, 0, 0, learned));
            Assert.Equal(-8, learned.LStickDriftOffsetX);
            Assert.True(session.Start(5001));
        }

        [Fact]
        public void ExternalCalibrationPreservesAbsentDevicesAndAcceptsNullMaps()
        {
            var previous = new LearnedConfig
            {
                LStickRangeDInput = new() { ["A"] = 27000, ["B"] = 29000 },
                RStickRangeDInput = new() { ["C"] = 31000 }
            };
            var lc = new LearnedConfig
            {
                LStickRangeDInput = new() { ["A"] = 30000 },
                RStickRangeDInput = null!
            };
            lc.KeepMissingDevices(previous);
            Assert.Equal(30000, lc.LStickRangeDInput["A"]);
            Assert.Equal(29000, lc.LStickRangeDInput["B"]);
            Assert.Equal(31000, lc.RStickRangeDInput["C"]);
            Assert.Equal(0, lc.RStickDriftOffsetX);
        }
    }
}
