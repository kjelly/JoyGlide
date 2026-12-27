using System.Text.Json;
using System.Text.Json.Serialization;

namespace JoyGlide;

// Store values, not live collection references. A restored configuration is
// independently editable and includes every persisted field as the schema grows.
internal sealed class ConfigurationSnapshot
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly string _json;

    internal ConfigurationSnapshot(AppConfig config) => _json = JsonSerializer.Serialize(config, Options);

    internal AppConfig ReadValues() => JsonSerializer.Deserialize<AppConfig>(_json, Options)
        ?? throw new InvalidOperationException("Configuration snapshot is empty.");

    internal AppConfig Restore()
    {
        var config = ReadValues();
        ConfigurationBuilder.ApplyModeMappings(config);
        Program.ParseConfigurationKeys(config);
        return config;
    }
}
