using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Tinapayan.Shared.Postgres;

namespace TinapayanRMS.Infrastructure.Tests;

/// <summary>
/// The database a Windows user opened in Settings → Databases, over the installed one (the shared InstallationSettings), read
/// from a folder of the test's own.
/// </summary>
public class DatabaseChoiceTests
{
    private const string AppConnection = "Host=localhost;Database=tinapayanrms;Username=tinapayanrms";

    [Test]
    public async Task The_users_choice_goes_over_the_installed_database_which_is_kept_for_the_app()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan_business\r\n");
        var choice = Path.Combine(folder.Path, "choice.ini");
        await File.WriteAllTextAsync(choice, "[Database]\nName=practice\n");

        var settings = ReadWithChoice(folder.Path, choice);

        InstallationSettings.DatabaseOf(settings).Should().Be("practice");
        settings[DatabaseChoiceSettings.InstalledDatabaseKey].Should().Be("tinapayan_business");
        settings[DatabaseChoiceSettings.ChoiceFileKey].Should().Be(choice);
        new NpgsqlConnectionStringBuilder(settings.GetConnectionString("Default")).Username.Should().Be("tinapayanrms");
    }

    [Test]
    public async Task With_no_choice_it_is_the_installed_database()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan_business\r\n");

        var settings = ReadWithChoice(folder.Path, Path.Combine(folder.Path, "no such choice.ini"));

        InstallationSettings.DatabaseOf(settings).Should().Be("tinapayan_business");
        settings[DatabaseChoiceSettings.InstalledDatabaseKey].Should().Be("tinapayan_business");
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
        File.Exists(path).Should().BeFalse("the application follows the installed database again");
        InstallationSettings.DatabaseOf(ReadWithChoice(folder.Path, path)).Should().Be("tinapayanrms");
    }

    [Test]
    public void A_copy_that_keeps_no_choice_refuses_one()
    {
        var choose = () => new DatabaseChoiceFile(null, "tinapayanrms", "tinapayanrms").Choose("practice");

        choose.Should().Throw<InvalidOperationException>();
    }

    [Test]
    public async Task The_chosen_one_takes_no_data_moved_for_the_installed_one_and_is_on_the_same_PC()
    {
        using var folder = new ScratchFolder();
        await File.WriteAllTextAsync(Path.Combine(folder.Path, InstallationSettings.FileName), "[Database]\r\nName=tinapayan\r\nMoveFrom=tinapayanrms\r\nServer=office-pc\r\n");
        var choice = Path.Combine(folder.Path, "choice.ini");
        await File.WriteAllTextAsync(choice, "[Database]\nName=practice\n");

        var settings = ReadWithChoice(folder.Path, choice);

        InstallationSettings.MoveFromOf(settings).Should().BeNull("a Windows user opened another database");
        var connection = new NpgsqlConnectionStringBuilder(settings.GetConnectionString("Default"));
        (connection.Host, connection.Database, connection.SslMode).Should().Be(("office-pc", "practice", SslMode.Require));
    }

    private static IConfiguration ReadWithChoice(string folder, string choiceFile) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection([new("ConnectionStrings:Default", AppConnection)])
            .AddInstallationSettings(folder)
            .AddDatabaseChoice(choiceFile)
            .Build();

    private sealed class ScratchFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("tinapayanrms-installation-").FullName;

        public void Dispose() => Directory.Delete(Path, recursive: true);
    }
}
