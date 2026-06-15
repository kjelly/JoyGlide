using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using JoyGlide;

internal static class TestHelpers
{
    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: true) },
    };

    public static ButtonAction Combo(string label, params string[] keys) => new()
    {
        Action = "ComboPress",
        VirtualKeys = new List<string>(keys),
        Label = label,
    };

    public static ButtonAction Key(string vk, string? label = null) => new()
    {
        Action = "KeyPress",
        VirtualKey = vk,
        Label = label ?? vk,
    };

    /// <summary>The shipped repo config.json, copied next to the test assembly.</summary>
    public static AppConfig LoadRepoConfig()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "config.json");
        return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path), JsonOpts)
               ?? throw new InvalidOperationException("config.json failed to deserialize");
    }

    public static T RoundTrip<T>(T value) =>
        JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(value, JsonOpts), JsonOpts)!;
}
