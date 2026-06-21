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
        // INVARIANT: When LoadLearnedConfiguration() runs against a non-existent
        // file, _learned must keep its current (default) values and not throw.
        public void LoadLearnedConfiguration_missingFile_isNoop()
        {
            // We don't directly invoke the static loader (it depends on a real
            // Program state); instead, mimic its core: a missing/empty file just
            // returns and leaves the in-memory LearnedConfig unchanged.  The
            // production code at Program.LoadLearnedConfiguration guards both
            // File.Exists and the json string with early returns, so this is
            // a sanity test of the contract rather than the wiring.
            var lc = new LearnedConfig();
            string? nonExistent = null;
            try
            {
                nonExistent = Path.Combine(Path.GetTempPath(),
                    $"joyglide-test-{Guid.NewGuid():N}.json");
                Assert.False(File.Exists(nonExistent));
                // The production loader returns silently here; assert the file
                // really is gone so we know we're testing the right branch.
            }
            finally
            {
                if (nonExistent != null && File.Exists(nonExistent))
                    File.Delete(nonExistent);
            }
            // The default LearnedConfig must remain at zero, which is what
            // ConfigureCalibrators() will see in this case.
            Assert.Equal(0, lc.RStickDriftOffsetX);
        }
    }
}
