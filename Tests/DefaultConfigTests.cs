using System.IO;
using System.Linq;
using JoyGlide;
using Xunit;

public class DefaultConfigTests
{
    [Fact]
    public void EmbeddedDefaultIsTheRepoConfig()
    {
        string? embedded = ConfigurationDefaults.ReadEmbeddedDefaultConfig();
        Assert.NotNull(embedded);
        string repo = File.ReadAllText(Path.Combine(System.AppContext.BaseDirectory, "config.json"));
        Assert.Equal(repo.TrimStart('\uFEFF'), embedded!.TrimStart('\uFEFF'));
    }

    [Fact]
    public void FirstRunGetsTheFullSetupNotTheBareFallback()
    {
        string path = Path.Combine(Path.GetTempPath(), "joyglide-seed-" + Path.GetRandomFileName(), "config.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        try
        {
            Assert.True(ConfigurationDefaults.SeedDefaultConfig(path));
            var config = System.Text.Json.JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(path),
                new System.Text.Json.JsonSerializerOptions { Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() } })!;
            Assert.NotEmpty(config.Layer2Mappings);
            Assert.NotEmpty(config.ProcessGroups);
            Assert.NotEmpty(config.RightStickGestureSequences);
            Assert.True(config.QuickActions.Count > 7);
            Assert.Equal("MouseLeftClick", config.ButtonMappings["RB"].Action);
            Assert.Equal("MouseRightClick", config.ButtonMappings["RT"].Action);
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }

    [Fact]
    public void SeedingNeverOverwritesAnExistingConfig()
    {
        string dir = Path.Combine(Path.GetTempPath(), "joyglide-seed-" + Path.GetRandomFileName());
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "config.json");
        try
        {
            File.WriteAllText(path, "{ \"MouseSpeed\": 3 }");
            Assert.False(ConfigurationDefaults.SeedDefaultConfig(path));
            Assert.Equal("{ \"MouseSpeed\": 3 }", File.ReadAllText(path));
        }
        finally { Directory.Delete(dir, true); }
    }
}
