using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Database;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>
/// Settings → Databases against the real server, with a database of each test's own (ThrowawayDatabase) as the open one,
/// so the new ones it makes are dropped after. Opening one is a delegate here: the window's restart is the app's. Named as
/// a database the screen lists (ThrowawayDatabase.ListedName), since it leaves the tests' usual ones out.
/// </summary>
[NotInParallel(DatabaseCollection.B)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.B)]
public sealed class DatabasesStateTests(DatabaseFixture fixture) : IAsyncDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanRMS", "Test Backups", Guid.NewGuid().ToString("N"));

    private readonly List<string> _opened = [];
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
    public Task The_open_database_is_listed_as_open_and_installed_and_cant_be_opened_again() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();

        await state.LoadCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.OpenName.Should().Be(_database.Name);
        var row = state.Databases.Should().ContainSingle(row => row.Name == _database.Name).Subject;
        row.Note.Should().Be("Installed · Open now");
        row.SizeMegabytes.Should().BeGreaterThan(0);
        state.SelectedDatabase = row;
        state.OpenCommand.CanExecute().Should().BeFalse("it is open already");
    });

    [Test]
    public Task The_sign_in_panels_names_are_the_others_and_leave_the_screens_rows_alone() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await using var other = await ThrowawayDatabase.CreateAsync(fixture.ConnectionString, Cancellation, ThrowawayDatabase.ListedName());
        await state.LoadCommand.ExecuteAsync();
        var rows = state.Databases.ToList();

        await state.LoadOtherNamesCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.OtherNames.Should().Contain(other.Name).And.NotContain(_database.Name, "it is the one open");
        state.Databases.Should().Equal(rows, "a lock over the screen lists its names apart");
    });

    [Test]
    public Task New_Empty_Database_makes_one_under_the_name_typed_and_opens_it_when_asked() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await using var made = ThrowawayDatabase.Of(fixture.ConnectionString, _database.Name + "_new");
        TextPromptRequest? prompt = null;
        state.PromptForText.RegisterHandler(interaction =>
        {
            prompt = interaction.Input;
            interaction.SetOutput(made.Name.ToUpperInvariant());
        });
        string? asked = null;
        state.ConfirmDelete.RegisterHandler(interaction =>
        {
            asked = interaction.Input;
            interaction.SetOutput(true);
        });

        await state.NewEmptyCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        prompt!.Title.Should().Be(DatabasesState.NewEmptyTitle);
        asked.Should().Be(DatabasesState.ConfirmOpenNewText(made.Name));
        _opened.Should().Equal(made.Name);
        state.SelectedDatabase!.Name.Should().Be(made.Name, "the name typed is lower-cased");
        state.SelectedDatabase.Note.Should().BeEmpty();
        state.BusyText.Should().BeNull();
        await using var dbContext = made.CreateDbContext();
        (await dbContext.Database.GetPendingMigrationsAsync(Cancellation)).Should().BeEmpty();
    });

    [Test]
    public Task A_new_database_not_opened_now_stays_listed_and_nothing_restarts() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        await using var made = ThrowawayDatabase.Of(fixture.ConnectionString, _database.Name + "_later");
        state.PromptForText.RegisterHandler(interaction => interaction.SetOutput(made.Name));
        state.ConfirmDelete.RegisterHandler(interaction => interaction.SetOutput(false));

        await state.NewEmptyCommand.ExecuteAsync();

        state.Databases.Select(row => row.Name).Should().Contain(made.Name);
        _opened.Should().BeEmpty();
    });

    [Test]
    public Task A_name_the_rules_refuse_says_why_and_makes_nothing() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        state.PromptForText.RegisterHandler(interaction => interaction.SetOutput(_database.Name));

        await state.NewEmptyCommand.ExecuteAsync();

        state.ErrorMessage.Should().StartWith($"There is a database named {_database.Name} already");
        _opened.Should().BeEmpty();
    });

    [Test]
    public Task Cancelling_the_name_makes_nothing() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        state.PromptForText.RegisterHandler(interaction => interaction.SetOutput(null));
        await state.LoadCommand.ExecuteAsync();
        var before = state.Databases.Count;

        await state.NewEmptyCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.Databases.Should().HaveCount(before);
    });

    [Test]
    public Task Open_asks_then_opens_the_database_picked() => UiThread.RunAsync(async () =>
    {
        await using var other = await ThrowawayDatabase.CreateAsync(fixture.ConnectionString, Cancellation, ThrowawayDatabase.ListedName());
        var state = CreateState();
        await state.LoadCommand.ExecuteAsync();
        state.SelectedDatabase = state.Databases.Single(row => row.Name == other.Name);
        var answer = false;
        var asked = new List<string>();
        state.ConfirmDelete.RegisterHandler(interaction =>
        {
            asked.Add(interaction.Input);
            interaction.SetOutput(answer);
        });

        await state.OpenCommand.ExecuteAsync();
        answer = true;
        await state.OpenCommand.ExecuteAsync();

        asked.Should().Equal(DatabasesState.ConfirmOpenText(other.Name), DatabasesState.ConfirmOpenText(other.Name));
        _opened.Should().Equal(other.Name);
    });

    [Test]
    public Task The_sign_in_panels_open_asks_nothing() => UiThread.RunAsync(async () =>
    {
        var state = CreateState();
        state.ConfirmDelete.RegisterHandler(_ => throw new InvalidOperationException("The sign-in panel's Open asks nothing."));

        await state.OpenAsync("practice");

        state.ErrorMessage.Should().BeNull();
        _opened.Should().Equal("practice");
    });

    private DatabasesState CreateState() =>
        new(
            new DatabaseLibrary(_backups, new StayingChoice(_database.Name)),
            name =>
            {
                _opened.Add(name);
                return Task.CompletedTask;
            },
            new LoggerConfiguration().CreateLogger());
}
