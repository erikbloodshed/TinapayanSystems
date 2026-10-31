using AwesomeAssertions;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.Infrastructure.Services;

namespace TinapayanPreweigh.Infrastructure.Tests.Services;

/// <summary>The settings file, in a folder of each test's own. No database.</summary>
public sealed class JsonSettingsStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "preweigh-settings-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public void With_nothing_saved_the_Recipe_API_is_looked_for_on_this_PC()
    {
        new JsonSettingsStore(_folder).LoadRms().Should().Be(RmsSettings.Default);
    }

    [Fact]
    public void What_was_saved_is_read_back()
    {
        new JsonSettingsStore(_folder).SaveRms(new RmsSettings("http://office-pc:5290", "s3cret"));

        new JsonSettingsStore(_folder).LoadRms().Should().Be(new RmsSettings("http://office-pc:5290", "s3cret"));
    }

    [Fact]
    public void A_file_that_cant_be_read_gives_the_defaults()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "settings.json"), "{ not json");

        new JsonSettingsStore(_folder).LoadRms().Should().Be(RmsSettings.Default);
    }
}
