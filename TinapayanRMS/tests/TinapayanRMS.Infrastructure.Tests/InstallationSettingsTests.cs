using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace TinapayanRMS.Infrastructure.Tests;

/// <summary>The installation.ini the MSI writes beside the app and the Recipe API, read from a folder of the test's own.</summary>
public class InstallationSettingsTests
{
    private const string AppConnection = "Host=localhost;Database=tinapayanrms;Username=tinapayanrms";

    [Test]
    public async Task The_database_its_Database_page_named_goes_over_appsettings_and_nothing_else_does()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan_shop\r\n");

        var connection = new NpgsqlConnectionStringBuilder(Read(folder.Path).GetConnectionString("Default"));

        connection.Database.Should().Be("tinapayan_shop");
        connection.Host.Should().Be("localhost");
        connection.Username.Should().Be("tinapayanrms");
    }

    [Test]
    public async Task The_database_to_move_the_data_from_is_for_the_installed_one_alone()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan\r\nMoveFrom=tinapayanrms\r\n");
        var choice = Path.Combine(folder.Path, "choice.ini");
        await File.WriteAllTextAsync(choice, "[Database]\nName=practice\n");

        InstallationSettings.MoveFromOf(Read(folder.Path)).Should().Be("tinapayanrms");
        InstallationSettings.MoveFromOf(ReadWithChoice(folder.Path, choice)).Should().BeNull("a Windows user opened another database");
        InstallationSettings.MoveFromOf(new ConfigurationBuilder()
                .AddInMemoryCollection([new("ConnectionStrings:Default", AppConnection)])
                .AddInstallationSettings(folder.Path)
                .AddInMemoryCollection([new("ConnectionStrings:Default", "Host=localhost;Database=a_copy;Username=tinapayanrms")])
                .Build())
            .Should().BeNull("a check on a copy of the data takes nothing in");
        InstallationSettings.MoveFromOf(new ConfigurationBuilder()
                .AddInMemoryCollection([new("ConnectionStrings:Default", AppConnection), new(InstallationSettings.MoveFromKey, "tinapayanrms_old")])
                .Build())
            .Should().Be("tinapayanrms_old", "setup gives it to --update-database itself");
    }

    [Test]
    public async Task The_database_on_another_PC_is_opened_there_encrypted_whichever_is_chosen()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan\r\nServer=office-pc\r\n");
        var choice = Path.Combine(folder.Path, "choice.ini");
        await File.WriteAllTextAsync(choice, "[Database]\nName=practice\n");

        foreach (var (settings, database) in new[] { (Read(folder.Path), "tinapayan"), (ReadWithChoice(folder.Path, choice), "practice") })
        {
            var connection = new NpgsqlConnectionStringBuilder(settings.GetConnectionString("Default"));
            (connection.Host, connection.Database, connection.Username).Should().Be(("office-pc", database, "tinapayanrms"));
            (connection.SslMode, connection.ChannelBinding).Should().Be((SslMode.Require, ChannelBinding.Require));
        }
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
            .AddInMemoryCollection([new("ConnectionStrings:Default", "Host=localhost;Database=a_copy;Username=tinapayanrms")])
            .Build();

        new NpgsqlConnectionStringBuilder(settings.GetConnectionString("Default")).Database
            .Should().Be("a_copy", "the app's ConnectionStrings__Default, as a check on a copy of the data sets it, comes after");
    }

    [Test]
    public void A_name_is_quoted_as_a_connection_string_needs_it()
    {
        new NpgsqlConnectionStringBuilder(InstallationSettings.WithDatabase(AppConnection, " shop;data ")).Database
            .Should().Be("shop;data");
    }

    [Test]
    public async Task The_users_choice_goes_over_the_installed_database_which_is_kept_for_the_app()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan_shop\r\n");
        var choice = Path.Combine(folder.Path, "choice.ini");
        await File.WriteAllTextAsync(choice, "[Database]\nName=practice\n");

        var settings = ReadWithChoice(folder.Path, choice);

        InstallationSettings.DatabaseOf(settings).Should().Be("practice");
        settings[InstallationSettings.InstalledDatabaseKey].Should().Be("tinapayan_shop");
        settings[InstallationSettings.ChoiceFileKey].Should().Be(choice);
        new NpgsqlConnectionStringBuilder(settings.GetConnectionString("Default")).Username.Should().Be("tinapayanrms");
    }

    [Test]
    public async Task With_no_choice_it_is_the_installed_database()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan_shop\r\n");

        var settings = ReadWithChoice(folder.Path, Path.Combine(folder.Path, "no such choice.ini"));

        InstallationSettings.DatabaseOf(settings).Should().Be("tinapayan_shop");
        settings[InstallationSettings.InstalledDatabaseKey].Should().Be("tinapayan_shop");
    }

    [Test]
    public void A_choice_is_written_and_read_back_and_the_installed_one_clears_it()
    {
        using var folder = new ScratchFolder();
        var path = Path.Combine(folder.Path, "Databases", "copy.ini");
        var choice = new DatabaseChoiceFile(path, installed: "tinapayanrms", open: "tinapayanrms");

        choice.Choose("practice");
        InstallationSettings.DatabaseOf(ReadWithChoice(folder.Path, path)).Should().Be("practice");
        Directory.GetFiles(Path.GetDirectoryName(path)!).Should().ContainSingle("the partial file it was written to has taken its name");

        choice.Choose("tinapayanrms");
        File.Exists(path).Should().BeFalse("the app follows the installed database again");
        InstallationSettings.DatabaseOf(ReadWithChoice(folder.Path, path)).Should().Be("tinapayanrms");
    }

    [Test]
    public void A_copy_that_keeps_no_choice_refuses_one()
    {
        var choose = () => new DatabaseChoiceFile(null, "tinapayanrms", "tinapayanrms").Choose("practice");

        choose.Should().Throw<InvalidOperationException>();
    }

    private static IConfiguration ReadWithChoice(string folder, string choiceFile) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Default", AppConnection)])
            .AddInstallationSettings(folder)
            .AddDatabaseChoice(choiceFile)
            .Build();

    private static IConfiguration Read(string folder) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Default", AppConnection)])
            .AddInstallationSettings(folder)
            .Build();

    private sealed class ScratchFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("tinapayanrms-installation-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
