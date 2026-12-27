using System.Collections.Concurrent;
using System.Text.Json;
using JoyGlide;
using Xunit;

public sealed class ConfigurationServiceTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("JoyGlide-io-");
    private readonly InputCommandQueue _queue = new();
    private readonly List<PreparedConfiguration> _published = new();
    private readonly List<LearnedConfig> _learned = new();
    private readonly ConcurrentQueue<string> _errors = new();
    private ConfigurationService _service = null!;
    private string ConfigPath => Path.Combine(_directory.FullName, "config.json");
    private string LearnedPath => Path.Combine(_directory.FullName, "config.learned.json");

    private void Start(Action<string, string>? write = null, params string[] legacy)
    {
        _service = new(_directory.FullName, _queue, _published.Add, _learned.Add, _ => { }, _errors.Enqueue, write);
        _service.Initialize(legacy);
    }

    private static ConfigurationSnapshot AtSpeed(double speed)
    {
        var config = TestHelpers.LoadRepoConfig();
        config.MouseSpeed = speed;
        return new(config);
    }

    private void ExternalEdit(double speed) => ConfigurationService.WriteAtomically(ConfigPath,
        JsonSerializer.Serialize(AtSpeed(speed).ReadValues(), TestHelpers.JsonOpts));

    private double SavedSpeed() => ConfigurationBuilder.FromFile(File.ReadAllText(ConfigPath)).Values.MouseSpeed;

    private static void WaitFor(Func<bool> condition) =>
        Assert.True(SpinWait.SpinUntil(condition, 4000), "Background operation timed out.");

    private Task<bool> Flush() => _service.FlushAsync().WaitAsync(TimeSpan.FromSeconds(4));

    [Fact]
    public async Task ProfileRoundTripPreservesAllEffectiveSettings()
    {
        // Optional read-only source. Every write targets the isolated fixture.
        string source = Environment.GetEnvironmentVariable("JOYGLIDE_TEST_PROFILE")
            ?? Path.Combine(AppContext.BaseDirectory, "config.json");
        File.Copy(source, ConfigPath);
        Start();
        Assert.Empty(_errors);
        var initial = Assert.Single(_published);
        Assert.Null(initial.Save);
        var original = JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(source), TestHelpers.JsonOpts)!;
        var active = initial.Values;
        Assert.Equal(JsonSerializer.Serialize(original.ButtonMappings), JsonSerializer.Serialize(active.ButtonMappings));
        Assert.Equal(JsonSerializer.Serialize(original.Layer2Mappings), JsonSerializer.Serialize(active.Layer2Mappings));
        Assert.True(active.EnableRightStickMouse);
        Assert.Equal("MouseLeftClick", active.ButtonMappings["RB"].Action);
        Assert.Equal("MouseRightClick", active.ButtonMappings["RT"].Action);
        Assert.Equal(original.EnableOskRtSwitchInputMethod, active.EnableOskRtSwitchInputMethod);
        _service.QueueEdit(new ConfigurationSnapshot(active), true);
        _queue.Drain();
        Assert.True(await Flush());
        var reloaded = ConfigurationBuilder.FromFile(File.ReadAllText(ConfigPath));
        Assert.Null(reloaded.Save);
        Assert.Equal(JsonSerializer.Serialize(active), JsonSerializer.Serialize(reloaded.Values));
    }

    [Fact]
    public void NewestLegacyFileWinsAndMissingCalibrationIsIgnored()
    {
        string old = _directory.CreateSubdirectory("old").FullName;
        string recent = _directory.CreateSubdirectory("recent").FullName;
        string first = Path.Combine(old, "config.json");
        File.WriteAllText(first, "invalid");
        File.SetLastWriteTimeUtc(first, DateTime.UtcNow.AddDays(-1));
        File.WriteAllText(Path.Combine(recent, "config.json"), "{\"MouseSpeed\":12}");
        Start(null, old, recent);
        Assert.Empty(_errors);
        Assert.Equal(12, Assert.Single(_published).Values.MouseSpeed);
        Assert.Empty(_learned);
        Assert.False(File.Exists(LearnedPath));
    }

    [Fact]
    public async Task BrokenStartupConfigIsPreservedAndCanRecover()
    {
        File.WriteAllText(ConfigPath, "{");
        File.WriteAllText(LearnedPath, "{\"LStickDriftOffsetY\":24}");
        Start();
        Assert.Single(_errors);
        Assert.Equal(24, Assert.Single(_learned).LStickDriftOffsetY);
        Assert.Equal("MouseRightClick", Assert.Single(_published).Values.ButtonMappings["RT"].Action);
        Assert.True(await Flush());
        Assert.Equal("{", File.ReadAllText(ConfigPath));
        ExternalEdit(7);
        WaitFor(() => _queue.PendingCount > 0);
        Assert.Single(_published);
        _queue.Drain();
        Assert.Equal(7, _published.Last().Values.MouseSpeed);
    }

    [Fact]
    public void BadEditKeepsLiveBindingsAndManualReloadRetriesIdenticalStamp()
    {
        Start();
        var original = Assert.Single(_published);
        File.WriteAllText(ConfigPath, "null");
        WaitFor(() => !_errors.IsEmpty);
        _queue.Drain();
        Assert.Same(original, Assert.Single(_published));
        ExternalEdit(11);
        WaitFor(() => _queue.PendingCount > 0);
        _queue.Drain();
        Assert.Equal(11, _published.Last().Values.MouseSpeed);
        _service.RequestReload();
        WaitFor(() => _queue.PendingCount > 0);
        _queue.Drain();
        Assert.Equal(3, _published.Count);
        Assert.Single(_errors);
    }

    [Fact]
    public async Task DelayedAutomaticMigrationCannotReplaceANewerExternalEdit()
    {
        File.WriteAllText(ConfigPath, "{\"EnableRightStickMouse\":false}");
        // Keep the original locked against replacement while the new file is
        // being edited in place, even if a background tick intervenes.
        using (File.Open(ConfigPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Start();
            Assert.NotNull(Assert.Single(_published).Save);
            Assert.True(_published[0].Values.EnableRightStickMouse);
            File.WriteAllText(ConfigPath, "{\"MouseSpeed\":19}");
        }
        Assert.True(await Flush());
        Assert.Equal(19, SavedSpeed());
        WaitFor(() => _queue.PendingCount > 0);
        _queue.Drain();
        Assert.Equal(19, _published.Last().Values.MouseSpeed);
    }

    [Fact]
    public void ConsecutiveExternalEditsPublishOnlyNewestAtInputBoundary()
    {
        Start();
        ExternalEdit(7);
        WaitFor(() => _queue.PendingCount == 1);
        ExternalEdit(10);
        WaitFor(() => _queue.PendingCount == 2);
        Assert.Single(_published);
        _queue.Drain();
        Assert.Equal(2, _published.Count);
        Assert.Equal(10, _published.Last().Values.MouseSpeed);
    }

    [Fact]
    public async Task QueuedSaveSupersedesDelayedExternalReadAndDoesNotEcho()
    {
        Start();
        _service.QueueEdit(AtSpeed(14), true);
        ExternalEdit(12);
        WaitFor(() => _queue.PendingCount >= 2);
        _queue.Drain();
        Assert.Equal(14, _published.Last().Values.MouseSpeed);
        Assert.True(await Flush());
        Assert.True(await Flush()); // cross a complete metadata check
        Assert.Equal(14, SavedSpeed());
        Assert.Equal(0, _queue.PendingCount);
    }

    [Fact]
    public async Task BlockedWriteLeavesInputResponsiveAndCannotDropLaterSave()
    {
        using var started = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        int writer = 0;
        Start((path, json) =>
        {
            writer = Environment.CurrentManagedThreadId;
            started.Set();
            if (!resume.Wait(5000)) throw new TimeoutException();
            ConfigurationService.WriteAtomically(path, json);
        });
        try
        {
            _service.QueueEdit(AtSpeed(5), true);
            _queue.Drain();
            var first = Flush();
            Assert.True(started.Wait(3000));
            Assert.NotEqual(Environment.CurrentManagedThreadId, writer);
            _service.QueueEdit(AtSpeed(6), true);
            _service.QueueEdit(AtSpeed(7), false);
            _service.QueueEdit(AtSpeed(8), false);
            Assert.Equal(2, _queue.PendingCount);
            _queue.Drain();
            Assert.Equal(8, _published.Last().Values.MouseSpeed);
            Assert.False(first.IsCompleted);
            resume.Set();
            Assert.True(await first);
            Assert.True(await Flush());
            Assert.Equal(6, SavedSpeed());
        }
        finally { resume.Set(); }
    }

    [Fact]
    public async Task FailedSaveRetriesOriginalSnapshotAndDoesNotBlockCalibration()
    {
        Start();
        string original = File.ReadAllText(ConfigPath);
        var learned = new LearnedConfig { RStickDriftOffsetX = 78, LStickRangeDInput = new() { ["pad"] = 28400 } };
        using (File.Open(ConfigPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            _service.QueueEdit(AtSpeed(8), true);
            _queue.Drain();
            _service.SaveLearned(learned);
            learned.LStickRangeDInput.Clear();
            learned.RStickDriftOffsetX = 0;
            Assert.False(await Flush());
            Assert.Equal(original, File.ReadAllText(ConfigPath));
            var saved = JsonSerializer.Deserialize<LearnedConfig>(File.ReadAllText(LearnedPath))!;
            Assert.Equal(78, saved.RStickDriftOffsetX);
            Assert.Equal(28400, saved.LStickRangeDInput["pad"]);
            _service.QueueEdit(AtSpeed(9), false);
            _queue.Drain();
        }
        Assert.True(await Flush());
        Assert.Equal(8, SavedSpeed());
        Assert.Equal(9, _published.Last().Values.MouseSpeed);
        Assert.False(File.Exists(ConfigPath + ".tmp"));
    }

    [Fact]
    public void CalibrationReloadDoesNotRepublishButtonMappings()
    {
        Start();
        File.WriteAllText(LearnedPath, "{\"RStickRangeSwitch\":30000}");
        WaitFor(() => _queue.PendingCount > 0);
        Assert.Empty(_learned);
        _queue.Drain();
        Assert.Equal(30000, Assert.Single(_learned).RStickRangeSwitch);
        Assert.Single(_published);
    }

    [Fact]
    public void ShutdownBeforeInitializationIsSafeAndIdempotent()
    {
        _service = new(_directory.FullName, _queue, _published.Add, _learned.Add, _ => { }, _errors.Enqueue);
        Assert.True(_service.Stop(100));
        Assert.True(_service.Stop(100));
        Assert.False(File.Exists(ConfigPath));
    }

    [Fact]
    public void StopDrainsBothFilesEvenBeforeTheNextTimerTick()
    {
        Start();
        _service.QueueEdit(AtSpeed(16), true);
        _queue.Drain();
        _service.SaveLearned(new() { LStickDriftOffsetX = -23 });
        Assert.True(_service.Stop(3000));
        Assert.Equal(16, SavedSpeed());
        Assert.Equal(-23, JsonSerializer.Deserialize<LearnedConfig>(File.ReadAllText(LearnedPath))!.LStickDriftOffsetX);
    }

    [Fact]
    public void StopIsBoundedWhenDiskIsBlocked()
    {
        using var started = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();
        Start((path, json) =>
        {
            started.Set();
            if (!resume.Wait(5000)) throw new TimeoutException();
            ConfigurationService.WriteAtomically(path, json);
        });
        try
        {
            _service.QueueEdit(AtSpeed(15), true);
            _queue.Drain();
            Assert.True(started.Wait(3000));
            Assert.False(_service.Stop(30));
        }
        finally { resume.Set(); }
        Assert.True(_service.Stop(3000));
        Assert.Equal(15, SavedSpeed());
    }

    public void Dispose()
    {
        _service?.Stop(4000);
        _directory.Delete(true);
    }
}
