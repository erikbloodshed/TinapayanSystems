using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace TinapayanBMS.Infrastructure.Tests;

/// <summary>The installation.ini the MSI writes beside the app, read from a folder of the test's own.</summary>
public class InstallationSettingsTests
{
    private const string AppConnection = "Host=localhost;Database=tinapayanbms;Username=tinapayanbms";

    [Test]
    public async Task The_database_its_Database_page_named_goes_over_appsettings_and_nothing_else_does()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan_shop\r\n");

        var connection = new NpgsqlConnectionStringBuilder(Read(folder.Path).GetConnectionString("Default"));

        connection.Database.Should().Be("tinapayan_shop");
        connection.Host.Should().Be("localhost");
        connection.Username.Should().Be("tinapayanbms");
    }

    [Test]
    public void With_no_file_it_is_appsettings_database_as_a_copy_built_from_source_has_it()
    {
        using var folder = new ScratchFolder();

        Read(folder.Path).GetConnectionString("Default").Should().Be(AppConnection);
    }

    [Test]
    public async Task A_blank_name_leaves_appsettings_database()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=\r\n");

        Read(folder.Path).GetConnectionString("Default").Should().Be(AppConnection);
    }

    [Test]
    public async Task What_comes_after_it_still_outranks_it()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan_shop\r\n");

        var settings = new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Default", AppConnection)])
            .AddInstallationSettings(folder.Path)
            .AddInMemoryCollection([new("ConnectionStrings:Default", "Host=localhost;Database=a_copy;Username=tinapayanbms")])
            .Build();

        new NpgsqlConnectionStringBuilder(settings.GetConnectionString("Default")).Database
            .Should().Be("a_copy", "the app's ConnectionStrings__Default, as a check on a copy of the data sets it, comes after");
    }

    [Test]
    public void A_name_is_quoted_as_a_connection_string_needs_it()
    {
        new NpgsqlConnectionStringBuilder(InstallationSettings.With(AppConnection, " shop;data ", null)).Database
            .Should().Be("shop;data");
    }

    [Test]
    public async Task The_server_a_client_PC_runs_against_goes_over_appsettings_host()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nServer=office-pc\r\n");

        var connection = new NpgsqlConnectionStringBuilder(Read(folder.Path).GetConnectionString("Default"));

        connection.Host.Should().Be("office-pc");
        connection.Database.Should().Be("tinapayanbms", "no name, so appsettings.json's");
    }

    private static IConfiguration Read(string folder) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Default", AppConnection)])
            .AddInstallationSettings(folder)
            .Build();

    private sealed class ScratchFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("tinapayanbms-installation-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
