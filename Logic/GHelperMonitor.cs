using System.Text.Json;

namespace JoyGlide;

internal sealed record GHelperStatus(int ConfiguredMode = 3, int PhysicalMode = 3);

internal sealed class GHelperMonitor(string directory) : IDisposable
{
    private System.Threading.Timer? _timer;
    private volatile GHelperStatus _current = new();
    private int _reading;
    internal GHelperStatus Current => _current;

    internal void Start()
    {
        Refresh(); // Establish the restore mode before polling starts.
        _timer = new System.Threading.Timer(_ => Refresh(), null, 200, 200);
    }

    internal void Refresh()
    {
        if (Interlocked.Exchange(ref _reading, 1) != 0) return;
        try
        {
            var previous = Current;
            int configured = previous.ConfiguredMode, physical = previous.PhysicalMode;
            try
            {
                string path = Path.Combine(directory, "config.json");
                if (!File.Exists(path)) configured = 3;
                else
                {
                    using var reader = Open(path);
                    using var doc = JsonDocument.Parse(reader.ReadToEnd());
                    if (doc.RootElement.TryGetProperty("controller_mode", out var mode)) configured = mode.GetInt32();
                }
            }
            catch { /* Retain the last valid mode during a G-Helper write. */ }

            try
            {
                string path = Path.Combine(directory, "log.txt");
                if (File.Exists(path))
                {
                    using var reader = Open(path);
                    var stream = reader.BaseStream;
                    stream.Seek(Math.Max(0, stream.Length - 4096), SeekOrigin.Begin);
                    while (reader.ReadLine() is { } line)
                    {
                        if (!line.Contains("Controller 1B4C|64:")) continue;
                        if (line.Contains("5A-D1-01-01-03")) physical = 3;
                        else if (line.Contains("5A-D1-01-01-01")) physical = 1;
                    }
                }
            }
            catch { /* Logs can be rotated or temporarily unavailable. */ }
            _current = new(configured, physical);
        }
        finally { Volatile.Write(ref _reading, 0); }
    }

    private static StreamReader Open(string path) =>
        new(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));

    public void Dispose() => _timer?.Dispose();
}
