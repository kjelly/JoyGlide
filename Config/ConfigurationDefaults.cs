using System.Text;

namespace JoyGlide;

internal static class ConfigurationDefaults
{
    internal static void EnsureLocation(string path, params string[] legacyDirectories)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path)) return;
        var legacy = legacyDirectories.Select(dir => Path.Combine(dir, Path.GetFileName(path)))
            .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        if (legacy != null) File.Copy(legacy, path, overwrite: false);
        else SeedDefaultConfig(path);
    }

    internal const string DefaultConfigResourceName = "JoyGlide.DefaultConfig.json";

    /// <summary>
    /// The repo's config.json as embedded at build time: the full default
    /// setup (Layer 2, stick gestures, process groups, quick actions), as
    /// opposed to the bare fallback in CreateDefaultConfiguration.
    /// </summary>
    internal static string? ReadEmbeddedDefaultConfig()
    {
        using var stream = typeof(ConfigurationDefaults).Assembly.GetManifestResourceStream(DefaultConfigResourceName);
        if (stream == null) return null;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Write the embedded default config to <paramref name="path"/> if nothing
    /// is there yet. Never overwrites an existing file.
    /// </summary>
    internal static bool SeedDefaultConfig(string path)
    {
        if (File.Exists(path)) return false;
        string? json = ReadEmbeddedDefaultConfig();
        if (string.IsNullOrWhiteSpace(json)) return false;
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
            writer.Write(json);
        return true;
    }
}
