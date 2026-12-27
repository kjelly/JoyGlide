using System.Text.Json;

namespace JoyGlide;

// The input owner publishes complete candidates. Only the worker touches files
// once startup has finished. The gate protects handoff, never file I/O or callbacks.
internal sealed class ConfigurationService
{
    private readonly object _gate = new();
    private readonly object _previewKey = new();
    private readonly InputCommandQueue _commands;
    private readonly Action<PreparedConfiguration> _publish;
    private readonly Action<LearnedConfig> _publishLearned;
    private readonly Action<string> _log;
    private readonly Action<string> _notify;
    private readonly Action<string, string> _write;
    private readonly Thread _worker;
    private readonly PendingFile<ConfigurationSnapshot> _config;
    private readonly PendingFile<LearnedConfig> _learned;
    private TaskCompletionSource<bool>? _flush;
    private bool _reload, _stopping;
    private string? _lastError;

    private readonly record struct Stamp(DateTime Modified, long Length);

    private sealed class PendingFile<T>(string path, Func<T, string> serialize) where T : class
    {
        internal readonly string Path = path;
        internal readonly Func<T, string> Serialize = serialize;
        internal Stamp? Observed;
        internal Stamp? MigrationSource;
        internal T? Pending;
        internal long Revision;
        internal long LatestRead;
    }

    internal ConfigurationService(string directory, InputCommandQueue commands,
        Action<PreparedConfiguration> publish, Action<LearnedConfig> publishLearned,
        Action<string> log, Action<string> notify, Action<string, string>? write = null)
    {
        _commands = commands;
        _publish = publish;
        _publishLearned = publishLearned;
        _log = log;
        _notify = notify;
        _write = write ?? WriteAtomically;
        _config = new(Path.Combine(directory, "config.json"),
            snapshot => JsonSerializer.Serialize(snapshot.ReadValues(), ConfigurationBuilder.FileOptions));
        _learned = new(Path.Combine(directory, "config.learned.json"),
            values => JsonSerializer.Serialize(values, ConfigurationBuilder.FileOptions));
        _worker = new Thread(Run) { Name = "Configuration", IsBackground = true };
    }

    internal string ConfigPath => _config.Path;

    // Synchronous startup before polling begins. Never repair an unreadable file
    // by writing fallback values over the user's original.
    internal void Initialize(params string[] legacyDirectories)
    {
        try { ConfigurationDefaults.EnsureLocation(ConfigPath, legacyDirectories); }
        catch (Exception ex) { ReportError(ex); }
        ReadLearned(initial: true);
        if (!ReadConfiguration(initial: true))
            _publish(ConfigurationBuilder.Prepare(ConfigurationBuilder.CreateDefaultConfiguration(), false));
        _worker.Start();
    }

    internal void QueueEdit(ConfigurationSnapshot snapshot, bool save)
    {
        var prepared = ConfigurationBuilder.FromEdit(snapshot, save);
        if (save) _commands.Post(() => Apply(prepared));
        else _commands.PostLatest(_previewKey, () => Apply(prepared));
    }

    private void Apply(PreparedConfiguration prepared, Stamp? source = null)
    {
        _publish(prepared);
        lock (_gate)
        {
            _config.Revision++;
            if (prepared.Save != null)
            {
                _config.Pending = prepared.Save;
                _config.MigrationSource = source;
            }
        }
    }

    internal void SaveLearned(LearnedConfig values)
    {
        var copy = values.Copy();
        lock (_gate)
        {
            _learned.Revision++;
            _learned.Pending = copy;
        }
    }

    internal void RequestReload()
    {
        lock (_gate)
        {
            _reload = true;
            Monitor.Pulse(_gate);
        }
    }

    internal Task<bool> FlushAsync()
    {
        lock (_gate)
        {
            if (_stopping) return Task.FromResult(false);
            _flush ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            Monitor.Pulse(_gate);
            return _flush.Task;
        }
    }

    internal bool Stop(int timeoutMs)
    {
        lock (_gate)
        {
            _stopping = true;
            Monitor.Pulse(_gate);
        }
        // Startup may have failed before the worker was started. Joining an
        // unstarted thread throws and can interrupt the rest of shutdown.
        if (_worker.IsAlive && !_worker.Join(timeoutMs)) return false;
        lock (_gate) return _config.Pending == null && _learned.Pending == null;
    }

    private void Run()
    {
        while (true)
        {
            TaskCompletionSource<bool>? flush;
            bool stop, reload;
            lock (_gate)
            {
                if (!_stopping && !_reload && _flush == null) Monitor.Wait(_gate, 250);
                stop = _stopping;
                reload = _reload;
                _reload = false;
                flush = _flush;
                _flush = null;
            }

            bool success = WritePending(_config) & WritePending(_learned);
            flush?.TrySetResult(success);
            if (stop) return;
            ReadConfiguration(force: reload);
            ReadLearned(force: reload);
        }
    }

    private bool WritePending<T>(PendingFile<T> file) where T : class
    {
        T? value;
        Stamp? source;
        lock (_gate)
        {
            value = file.Pending;
            source = file.MigrationSource;
        }
        if (value == null) return true;
        try
        {
            string json = file.Serialize(value);
            // An automatic migration is valid only for the file it read. If
            // someone edited it meanwhile, leave the new version for Read().
            if (source == null || GetStamp(file.Path) == source)
            {
                _write(file.Path, json);
                file.Observed = GetStamp(file.Path);
            }
            lock (_gate)
            {
                // A newer save may have arrived while this write was blocked.
                if (ReferenceEquals(file.Pending, value)) file.Pending = null;
            }
            return true;
        }
        catch (Exception ex)
        {
            _log($"[Config] Write failed for {file.Path}, will retry: {ex.Message}");
            return false;
        }
    }

    private bool ReadConfiguration(bool initial = false, bool force = false) =>
        Read(_config, ConfigurationBuilder.FromFile, (prepared, stamp) => Apply(prepared, stamp), initial, force);

    private void ReadLearned(bool initial = false, bool force = false) =>
        Read(_learned, ParseLearned, (values, _) => _publishLearned(values), initial, force);

    private bool Read<T, TResult>(PendingFile<T> file, Func<string, TResult> parse,
        Action<TResult, Stamp> publish, bool initial, bool force) where T : class
    {
        long revision;
        lock (_gate)
        {
            if (file.Pending != null) return false;
            revision = file.Revision;
        }
        try
        {
            var stamp = GetStamp(file.Path);
            if (stamp == null) { file.Observed = null; return false; }
            if (!force && stamp == file.Observed) return false;
            string json = File.ReadAllText(file.Path);
            if (GetStamp(file.Path) != stamp) return false;
            file.Observed = stamp;
            var result = parse(json);
            if (file.Path == ConfigPath) _lastError = null;
            // During a slow input frame multiple valid reloads can accumulate.
            // Publish only the newest, even if an older one needs migration.
            long read = Interlocked.Increment(ref file.LatestRead);
            if (initial) publish(result, stamp.Value);
            else _commands.Post(() =>
            {
                lock (_gate)
                {
                    if (_stopping || file.Revision != revision || Volatile.Read(ref file.LatestRead) != read) return;
                }
                publish(result, stamp.Value);
            });
            return true;
        }
        catch (Exception ex)
        {
            if (file.Path == ConfigPath) ReportError(ex);
            else _log($"[Config] Cannot load {file.Path}: {ex.Message}");
            return false;
        }
    }

    private void ReportError(Exception ex)
    {
        if (_lastError == ex.Message) return;
        _lastError = ex.Message;
        _log($"[Config] Cannot load {ConfigPath}: {ex.Message}");
        _notify(ex.Message);
    }

    private static LearnedConfig ParseLearned(string json) =>
        JsonSerializer.Deserialize<LearnedConfig>(json) ?? throw new JsonException("Empty calibration.");

    private static Stamp? GetStamp(string path)
    {
        var info = new FileInfo(path);
        return info.Exists ? new(info.LastWriteTimeUtc, info.Length) : null;
    }

    internal static void WriteAtomically(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllText(temp, json);
        if (File.Exists(path)) File.Replace(temp, path, null);
        else File.Move(temp, path);
    }
}
