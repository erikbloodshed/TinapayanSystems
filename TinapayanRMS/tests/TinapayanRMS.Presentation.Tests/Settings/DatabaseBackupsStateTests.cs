using System.Reactive;
using System.Reactive.Linq;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.App;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.UseCases.Database;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>
/// Settings' Backups page against real backups and restores, of a database of each test's own (ThrowawayDatabase), so
/// a restore never touches the database the other UI tests share. Named as a database Settings lists
/// (ThrowawayDatabase.ListedName), since Restore as New Database names the new one after it, and the tests' usual names
/// are refused.
/// </summary>
[NotInParallel(DatabaseCollection.B)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.B)]
public sealed class DatabaseBackupsStateTests(DatabaseFixture fixture) : IAsyncDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanRMS", "Test Backups", Guid.NewGuid().ToString("N"));

    private readonly List<string> _restarts = [];
    private ThrowawayDatabase _database = null!;
    private DatabaseBackups _backups = null!;

    [Before(Test)]
    public async Task CreateDatabaseAsync()
    {
        _database = await ThrowawayDatabase.CreateAsync(fixture.ConnectionString, Cancellation, ThrowawayDatabase.ListedName());
        _backups = new DatabaseBackups(_database.CreateDbContextFactory(), _folder);
    }

    public async ValueTask DisposeAsync()
    {
        _backups.Dispose();
        await _database.DisposeAsync();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Test]
    public Task Back_Up_Now_lists_the_new_backup_picked_and_says_so() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        state.Backups.Should().BeEmpty();

        await state.BackUpNowCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        var row = state.Backups.Should().ContainSingle().Subject;
        row.Kind.Should().Be("Manual");
        row.SizeMegabytes.Should().BeGreaterThan(0);
        state.SelectedBackup.Should().BeSameAs(row);
        state.SuccessMessage.Should().Be($"Backed up to {Path.GetFileName(row.Backup.Path)}.");
        state.BusyText.Should().BeNull();
    });

    // What AutomaticBackups keeps of its last backup and proof (the repository's Shared/, with its tests).
    [Test]
    public void What_the_automatic_backups_last_did_shows_on_the_tab()
    {
        var logger = new LoggerConfiguration().CreateLogger();
        var viewState = new InMemoryViewStateStore();
        var backups = new BackupLibrary(_backups, new AccessSettingsRepository(_database.CreateDbContextFactory()));
        var state = new DatabaseBackupsState(backups, _restarts.Add, logger, new AutomaticBackups(backups, viewState, new BackupsLog(logger), DatabaseBackupsState.Words));
        state.BackupProblemText.Should().BeNull();
        state.ProofText.Should().StartWith("Not yet");

        viewState.WriteList(AutomaticBackups.BackupProblemKey, ["No password supplied."]);
        viewState.WriteList(AutomaticBackups.ProofKey, ["Restored in full."]);

        state.BackupProblemText.Should().Be("No password supplied.");
        state.ProofText.Should().Be("Restored in full.");
    }

    [Test]
    public Task Open_Folder_shows_the_backups_folder_made_before_any_backup_has() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        string? shown = null;
        var existed = false;
        state.ShowFolder.RegisterHandler(interaction =>
        {
            shown = interaction.Input;
            existed = Directory.Exists(interaction.Input);
            interaction.SetOutput(Unit.Default);
        });

        await state.OpenFolderCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        shown.Should().Be(_folder);
        existed.Should().BeTrue("File Explorer opens somewhere else on a folder that isn't there");
    });

    [Test]
    public Task Copy_to_puts_the_picked_backup_where_the_user_chose() =>UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await state.BackUpNowCommand.ExecuteAsync();
        var destination = Path.Combine(Path.GetTempPath(), $"stick {Guid.NewGuid():N}.backup");
        string? suggested = null;
        state.ChooseCopyDestination.RegisterHandler(interaction =>
        {
            suggested = interaction.Input;
            interaction.SetOutput(destination);
        });
        try
        {
            await state.CopyToCommand.ExecuteAsync();

            suggested.Should().Be(Path.GetFileName(state.SelectedBackup!.Backup.Path));
            new FileInfo(destination).Length.Should().Be(state.SelectedBackup.Backup.SizeBytes);
            state.SuccessMessage.Should().Be($"Copied the backup to {destination}.");
        }
        finally
        {
            File.Delete(destination);
        }
    });

    [Test]
    public Task A_restore_the_user_declines_changes_nothing() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await AddCategoryAsync("Breads");
        await state.BackUpNowCommand.ExecuteAsync();
        await AddCategoryAsync("Cakes");
        string? asked = null;
        state.ConfirmDelete.RegisterHandler(interaction =>
        {
            asked = interaction.Input;
            interaction.SetOutput(false);
        });

        await state.RestoreCommand.ExecuteAsync();

        asked.Should().StartWith("Restore the backup taken ").And.Contain("A safety backup of the data as it is now is taken first.");
        (await CategoryNamesAsync()).Should().Equal("Breads", "Cakes");
        _restarts.Should().BeEmpty();
        _backups.List().Should().ContainSingle("no safety backup is taken for a restore that doesn't happen");
    });

    [Test]
    public Task A_restore_puts_the_backup_back_and_restarts_the_app() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await AddCategoryAsync("Breads");
        await state.BackUpNowCommand.ExecuteAsync();
        await AddCategoryAsync("Cakes");
        state.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(true));

        await state.RestoreCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await CategoryNamesAsync()).Should().Equal("Breads");
        _restarts.Should().ContainSingle().Which.Should().StartWith("Restored the backup taken ").And.EndWith("TinapayanRMS restarts now.");
    });

    [Test]
    public Task A_file_that_isnt_a_backup_is_refused_and_its_copy_removed() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        var notABackup = Path.Combine(Path.GetTempPath(), $"prices {Guid.NewGuid():N}.backup");
        await File.WriteAllTextAsync(notABackup, "Pandesal, 4.50", Cancellation);
        state.ChooseBackupFile.RegisterHandler(interaction => interaction.SetOutput(notABackup));
        state.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(true));
        try
        {
            await state.RestoreFromFileCommand.ExecuteAsync();

            state.ErrorMessage.Should().Be(BackupRules.NotADatabaseBackupText);
            _backups.List().Should().BeEmpty("the copy brought in to restore goes again");
            _restarts.Should().BeEmpty();
        }
        finally
        {
            File.Delete(notABackup);
        }
    });

    [Test]
    public Task Choosing_no_file_does_nothing() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        state.ChooseBackupFile.RegisterHandler(interaction => interaction.SetOutput(null));

        await state.RestoreFromFileCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        _backups.List().Should().BeEmpty();
    });

    // Settings → Start Over, here for the real backups and database it takes.
    private StartOverState CreateStartOver() => new(new BackupLibrary(_backups, new AccessSettingsRepository(_database.CreateDbContextFactory())), _restarts.Add, new LoggerConfiguration().CreateLogger());

    [Test]
    public Task Start_Over_asks_takes_the_name_and_the_password_then_empties_the_database_and_restarts() => UiThread.RunAsync(async () =>
    {
        await new AccessSettingsRepository(_database.CreateDbContextFactory()).CreatePasswordAsync("open sesame 1", Cancellation);
        var state = CreateStartOver();
        await AddCategoryAsync("Breads");
        string? asked = null;
        state.ConfirmDelete.RegisterHandler(interaction =>
        {
            asked = interaction.Input;
            interaction.SetOutput(true);
        });
        var prompts = new List<TextPromptRequest>();
        state.PromptForText.RegisterHandler(interaction =>
        {
            prompts.Add(interaction.Input);
            interaction.SetOutput(interaction.Input.Password ? "open sesame 1" : _database.Name);
        });

        await state.StartOverCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        asked.Should().Be(StartOverState.ConfirmText(_database.Name));
        prompts.Select(p => (p.Label, p.Password)).Should().Equal(("Database name", false), ("Password", true));
        (await CategoryNamesAsync()).Should().BeEmpty();
        (await new AccessSettingsRepository(_database.CreateDbContextFactory()).GetAsync(Cancellation)).HasPassword
            .Should().BeFalse("the password goes with everything else, and the app asks for a new one");
        var safety = _backups.List().Should().ContainSingle().Which;
        safety.Kind.Should().Be(BackupKind.BeforeStartOver);
        _restarts.Should().Equal(StartOverState.DoneText(_database.Name, safety));
    });

    [Test]
    public Task Start_Over_with_the_wrong_password_says_so_and_changes_nothing() => UiThread.RunAsync(async () =>
    {
        await new AccessSettingsRepository(_database.CreateDbContextFactory()).CreatePasswordAsync("open sesame 1", Cancellation);
        var state = CreateStartOver();
        await AddCategoryAsync("Breads");
        state.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(true));
        state.PromptForText.RegisterHandler(interaction => interaction.SetOutput(interaction.Input.Password ? "open says me" : _database.Name));

        await state.StartOverCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be("That isn't the app's password, so nothing was changed.");
        (await CategoryNamesAsync()).Should().Equal("Breads");
        _restarts.Should().BeEmpty();
        _backups.List().Should().BeEmpty("no safety backup is taken for a start over that doesn't happen");
    });

    [Test]
    public Task Start_Over_the_user_declines_or_cancels_changes_nothing() => UiThread.RunAsync(async () =>
    {
        var state = CreateStartOver();
        await AddCategoryAsync("Breads");
        var answer = false;
        state.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(answer));
        state.PromptForText.RegisterHandler(interaction => interaction.SetOutput(null));

        await state.StartOverCommand.ExecuteAsync();
        answer = true;
        await state.StartOverCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        (await CategoryNamesAsync()).Should().Equal("Breads");
        _restarts.Should().BeEmpty();
        _backups.List().Should().BeEmpty();
    });

    [Test]
    public Task Restore_as_New_Database_makes_one_from_the_backup_leaves_the_open_one_and_opens_it_when_asked() => UiThread.RunAsync(async () =>
    {
        var opened = new List<string>();
        var state = CreateState(opened);
        await AddCategoryAsync("Breads");
        await state.BackUpNowCommand.ExecuteAsync();
        await AddCategoryAsync("Cakes");
        TextPromptRequest? prompt = null;
        state.PromptForText.RegisterHandler(interaction =>
        {
            prompt = interaction.Input;
            interaction.SetOutput(interaction.Input.InitialValue);
        });
        string? asked = null;
        state.ConfirmDelete.RegisterHandler(interaction =>
        {
            asked = interaction.Input;
            interaction.SetOutput(true);
        });
        await using var made = ThrowawayDatabase.Of(fixture.ConnectionString, _database.Name + "_copy");

        await state.RestoreAsNewCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        prompt!.Title.Should().Be(DatabaseBackupsState.RestoreAsNewTitle);
        prompt.InitialValue.Should().Be(made.Name, "the name suggested is the backup's database's, with _copy");
        asked.Should().Be(DatabasesState.ConfirmOpenNewFromBackupText(made.Name));
        opened.Should().Equal(made.Name);
        await using (var dbContext = made.CreateDbContext())
        {
            (await dbContext.RawMaterialCategories.Select(c => c.Name).ToListAsync(Cancellation)).Should().Equal("Breads");
        }

        (await CategoryNamesAsync()).Should().Equal("Breads", "Cakes");
        _restarts.Should().BeEmpty("the open database wasn't restored over");
    });

    [Test]
    public Task Restore_as_New_Database_under_a_name_the_rules_refuse_makes_nothing() => UiThread.RunAsync(async () =>
    {
        var opened = new List<string>();
        var state = CreateState(opened);
        await state.BackUpNowCommand.ExecuteAsync();
        state.PromptForText.RegisterHandler(interaction => interaction.SetOutput("2nd copy"));

        await state.RestoreAsNewCommand.ExecuteAsync();

        state.ErrorMessage.Should().Be(DatabaseNameRules.RuleText);
        opened.Should().BeEmpty();
    });

    [Test]
    public Task Restoring_another_databases_backup_says_whose_it_is_before_anything_changes() => UiThread.RunAsync(async () =>
    {
        await using var other = await ThrowawayDatabase.CreateAsync(fixture.ConnectionString, Cancellation);
        using (var otherBackups = new DatabaseBackups(other.CreateDbContextFactory(), _folder))
        {
            await otherBackups.BackUpAsync(BackupKind.Manual, Cancellation);
        }

        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        state.SelectedBackup = state.Backups.Single();
        state.SelectedBackup.Database.Should().Be(other.Name);
        string? asked = null;
        state.ConfirmDelete.RegisterHandler(interaction =>
        {
            asked = interaction.Input;
            interaction.SetOutput(false);
        });

        await state.RestoreCommand.ExecuteAsync();

        asked.Should().Contain($"It's a backup of {other.Name}, not of {_database.Name}, the database open now");
        _restarts.Should().BeEmpty();
    });

    private DatabaseBackupsState CreateState(List<string>? opened = null)
    {
        var databases = new DatabaseLibrary(_backups, new StayingChoice(_database.Name));
        return new DatabaseBackupsState(
            new BackupLibrary(_backups, new AccessSettingsRepository(_database.CreateDbContextFactory())), _restarts.Add, new LoggerConfiguration().CreateLogger(),
            databases: databases,
            openDatabase: name =>
            {
                opened?.Add(name);
                return Task.CompletedTask;
            });
    }

    private async Task AddCategoryAsync(string name)
    {
        await using var dbContext = _database.CreateDbContext();
        dbContext.RawMaterialCategories.Add(new RawMaterialCategory { Name = name, Type = RawMaterialCategoryType.Ingredient });
        await dbContext.SaveChangesAsync(Cancellation);
    }

    private async Task<List<string>> CategoryNamesAsync()
    {
        await using var dbContext = _database.CreateDbContext();
        return await dbContext.RawMaterialCategories.OrderBy(c => c.Name).Select(c => c.Name).ToListAsync(Cancellation);
    }
}
