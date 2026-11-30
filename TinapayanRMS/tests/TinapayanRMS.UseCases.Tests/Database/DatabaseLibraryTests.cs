using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.UseCases.Database;

namespace TinapayanRMS.UseCases.Tests.Database;

/// <summary>
/// The databases as Settings → Databases sees them: a new one only under a name DatabaseNameRules takes and no app
/// database has, and the choice of which one opens next.
/// </summary>
public class DatabaseLibraryTests
{
    [Test]
    public async Task A_new_empty_database_is_made_under_the_name_as_the_rules_take_it()
    {
        var backups = new RecordingBackups();

        var name = await new DatabaseLibrary(backups, new Choice()).CreateEmptyAsync("  Practice ", CancellationToken.None);

        name.Should().Be("practice");
        backups.Created.Should().Equal(("practice", (DatabaseBackup?)null));
    }

    [Test]
    public async Task A_new_database_from_a_backup_is_made_from_that_backup()
    {
        var backups = new RecordingBackups();
        var backup = new DatabaseBackup(@"C:\Backups\a.backup", "tinapayanrms", BackupKind.Manual, new DateTime(2026, 11, 30, 9, 0, 0), 1);

        var name = await new DatabaseLibrary(backups, new Choice()).CreateFromBackupAsync(backup, "trial", CancellationToken.None);

        name.Should().Be("trial");
        backups.Created.Should().Equal(("trial", (DatabaseBackup?)backup));
    }

    [Test]
    [Arguments("TinapayanRMS", "There's a database named tinapayanrms already*")]
    [Arguments("2nd", DatabaseNameRules.RuleText)]
    [Arguments("", "Type a name*")]
    public async Task A_name_the_rules_refuse_makes_nothing(string typed, string refusal)
    {
        var backups = new RecordingBackups();

        var create = () => new DatabaseLibrary(backups, new Choice()).CreateEmptyAsync(typed, CancellationToken.None);

        await create.Should().ThrowAsync<BusinessRuleException>().WithMessage(refusal);
        backups.Created.Should().BeEmpty();
    }

    [Test]
    public void The_installed_and_open_databases_and_the_choice_are_the_choices()
    {
        var choice = new Choice();
        var library = new DatabaseLibrary(new RecordingBackups(), choice);

        library.Choose("practice");

        library.InstalledName.Should().Be("tinapayanrms");
        library.OpenName.Should().Be("tinapayanrms");
        choice.Chosen.Should().Equal("practice");
    }

    private sealed class Choice : IDatabaseChoice
    {
        public List<string> Chosen { get; } = [];

        public string Installed => "tinapayanrms";

        public string Open => "tinapayanrms";

        public void Choose(string name) => Chosen.Add(name);
    }
}
