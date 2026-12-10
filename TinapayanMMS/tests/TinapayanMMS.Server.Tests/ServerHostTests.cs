using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;

namespace TinapayanMMS.Server.Tests;

/// <summary>
/// ServerHost's settings: what a run sets for itself wins over server.json, so a check can point at a scratch database; a
/// run given its data folder reads that folder's server.json, never the shop's, so setup's test copy of the server can't
/// reach the shop's database (docs/adr/0031); the backups go beside the data folder.
/// </summary>
public class ServerHostTests
{
    [Test]
    public async Task The_command_line_wins_over_server_json()
    {
        await using var app = ServerHost.Build(["--ConnectionStrings:Default=Host=localhost;Database=scratch;Username=tinapayanmms"]);

        app.Configuration.GetConnectionString("Default").Should().Contain("Database=scratch");
    }

    [Test]
    public async Task A_given_data_folder_brings_its_own_server_json_and_never_the_shops()
    {
        var dataFolder = Path.Combine(Path.GetTempPath(), "tinapayanmms-host-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dataFolder);
        await File.WriteAllTextAsync(Path.Combine(dataFolder, "server.json"), """{ "Server": { "Marker": "the given folder's" } }""");

        await using var app = ServerHost.Build([$"--Server:DataFolder={dataFolder}"]);

        app.Configuration["Server:Marker"].Should().Be("the given folder's");
        JsonFilesRead(app.Configuration).Should().Contain(Path.GetFullPath(Path.Combine(dataFolder, "server.json")))
            .And.NotContain(Path.GetFullPath(Path.Combine(ServerHost.ServiceDataFolder, "server.json")));
    }

    [Test]
    public void The_backups_go_beside_the_data_folder_unless_told_where()
    {
        var root = Path.Combine(Path.GetTempPath(), "tinapayanmms-host-tests");
        var beside = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Server:DataFolder"] = Path.Combine(root, "Server") })
            .Build();
        var told = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Server:DataFolder"] = Path.Combine(root, "Server"), ["Backups:Folder"] = Path.Combine(root, "Elsewhere") })
            .Build();

        ServerHost.BackupsFolder(beside).Should().Be(Path.GetFullPath(Path.Combine(root, "Backups")));
        ServerHost.BackupsFolder(told).Should().Be(Path.Combine(root, "Elsewhere"));
    }

    // Every JSON file the run's configuration reads, by its full path.
    private static IEnumerable<string> JsonFilesRead(IConfiguration configuration) =>
        ((IConfigurationRoot)configuration).Providers.OfType<FileConfigurationProvider>()
            .Select(file => file.Source.FileProvider is PhysicalFileProvider folder
                ? Path.GetFullPath(Path.Combine(folder.Root, file.Source.Path!))
                : file.Source.Path!);
}
