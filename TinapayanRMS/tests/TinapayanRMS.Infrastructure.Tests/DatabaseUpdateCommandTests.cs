using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Tinapayan.Shared.Postgres;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests;

/// <summary>
/// The app's --update-database, as setup runs it (docs/adr/0023): what it says on standard output, the exit code setup
/// reads, and the database and backups it leaves. Each test has a database of its own (ThrowawayDatabase) and a backups
/// folder of its own, as DatabaseUpdaterTests have.
/// </summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public sealed class DatabaseUpdateCommandTests(DatabaseFixture fixture) : IAsyncDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private readonly string _folder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "TinapayanRMS", "Test Backups", Guid.NewGuid().ToString("N"));

    private readonly StringWriter _output = new();
    private readonly StringWriter _error = new();

    // The databases a test made, or had the command make: dropped after it.
    private readonly List<ThrowawayDatabase> _databases = [];

    public async ValueTask DisposeAsync()
    {
        foreach (var database in _databases)
        {
            await database.DisposeAsync();
        }

        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }

        await _output.DisposeAsync();
        await _error.DisposeAsync();
    }

    private Task<int> RunAsync(string connectionString, string? moveFrom = null) =>
        DatabaseHost.UpdateDatabaseAsync(
            new ConfigurationBuilder()
                .AddInMemoryCollection([new("ConnectionStrings:Default", connectionString), new(InstallationSettings.MoveFromKey, moveFrom)])
                .Build(),
            _folder, _output, _error, Cancellation);

    private string[] Said => _output.ToString().Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

    private async Task<ThrowawayDatabase> CreateDatabaseAsync()
    {
        var database = await ThrowawayDatabase.CreateAsync(fixture.ConnectionString, Cancellation);
        _databases.Add(database);
        return database;
    }

    private static async Task<string[]> MigrationsAsync(ThrowawayDatabase database)
    {
        await using var dbContext = database.CreateDbContext();
        return [.. dbContext.Database.GetMigrations()];
    }

    private static async Task<List<string>> AppliedAsync(ThrowawayDatabase database)
    {
        await using var dbContext = database.CreateDbContext();
        return [.. await dbContext.Database.GetAppliedMigrationsAsync(Cancellation)];
    }

    [Test]
    public async Task A_database_up_to_date_is_said_to_be_with_nothing_applied_and_no_backup()
    {
        var database = await CreateDatabaseAsync();

        var code = await RunAsync(database.ConnectionString);

        code.Should().Be(DatabaseUpdateCommand.Done);
        Said.Should().Equal($"{database.Name} is up to date: nothing to apply");
        _error.ToString().Should().BeEmpty();
        Directory.Exists(_folder).Should().BeFalse("nothing was applied, so nothing was backed up");
    }

    [Test]
    public async Task A_database_behind_is_backed_up_then_updated_each_said_in_turn()
    {
        var database = await CreateDatabaseAsync();
        var migrations = await MigrationsAsync(database);
        Skip.When(migrations.Length < 2, "There is only one migration so far, so no earlier version of the database.");
        await using (var dbContext = database.CreateDbContext())
        {
            await dbContext.GetService<IMigrator>().MigrateAsync(migrations[^2], cancellationToken: Cancellation);
        }

        var code = await RunAsync(database.ConnectionString);

        code.Should().Be(DatabaseUpdateCommand.Done);
        var backup = Directory.GetFiles(_folder, "*.backup").Should().ContainSingle().Subject;
        Said.Should().Equal(
            $"1 update to apply to {database.Name}",
            $"Backed {database.Name} up first, to {backup}",
            $"{database.Name} is up to date: 1 update applied");
        (await AppliedAsync(database)).Should().Equal(migrations);
    }

    [Test]
    public async Task The_data_the_app_had_in_a_database_of_its_own_is_moved_in_each_step_said()
    {
        var earlier = await CreateDatabaseAsync();
        var name = $"tinapayanrms_test_backup_{Guid.NewGuid():N}"[..33];
        var database = ThrowawayDatabase.Of(fixture.ConnectionString, name);
        _databases.Add(database);

        var code = await RunAsync(database.ConnectionString, moveFrom: earlier.Name);

        code.Should().Be(DatabaseUpdateCommand.Done);
        var backup = Directory.GetFiles(_folder, "*.backup").Should().ContainSingle().Subject;
        Said.Should().HaveCount(4);
        Said[0].Should().Be($"1 update to apply to {name}");
        Said[1].Should().Be($"Backed {earlier.Name} up first, to {backup}");
        Said[2].Should().MatchRegex($"^Moved its data into {name}: [0-9,.]+ rows, each table's counted before and after$");
        Said[3].Should().Be($"{earlier.Name} is kept as it was, read-only");
        (await AppliedAsync(database)).Should().Equal(await MigrationsAsync(database));
    }

    [Test]
    public async Task A_database_not_there_is_made_with_every_update()
    {
        var name = $"tinapayanrms_test_backup_{Guid.NewGuid():N}"[..33];
        var database = ThrowawayDatabase.Of(fixture.ConnectionString, name);
        _databases.Add(database);
        var migrations = await MigrationsAsync(database);

        var code = await RunAsync(database.ConnectionString);

        code.Should().Be(DatabaseUpdateCommand.Done);
        Said.Should().Equal($"{migrations.Length} updates to apply to {name}", $"Made {name}, with all {migrations.Length} updates");
        (await AppliedAsync(database)).Should().Equal(migrations);
    }

    [Test]
    public async Task A_database_a_newer_version_updated_is_refused_with_exit_code_1_and_left_as_it_was()
    {
        var database = await CreateDatabaseAsync();
        await using (var dbContext = database.CreateDbContext())
        {
            await dbContext.Database.ExecuteSqlRawAsync(
                """INSERT INTO "__EFMigrationsHistory" (migration_id, product_version) VALUES ('99991231000000_FromTheFuture', '99.0.0')""", Cancellation);
        }

        var applied = await AppliedAsync(database);

        var code = await RunAsync(database.ConnectionString);

        code.Should().Be(DatabaseUpdateCommand.Refused);
        _error.ToString().Trim().Should().Be(BackupTexts.Words.DatabaseFromLaterVersionText);
        Said.Should().BeEmpty();
        (await AppliedAsync(database)).Should().Equal(applied);
        Directory.Exists(_folder).Should().BeFalse();
    }

    [Test]
    public async Task A_server_that_doesnt_answer_fails_with_exit_code_2_saying_why()
    {
        // A port nothing listens on: refused at once.
        var nowhere = new NpgsqlConnectionStringBuilder(fixture.ConnectionString) { Port = 1, Timeout = 5 };

        var code = await RunAsync(nowhere.ConnectionString);

        code.Should().Be(DatabaseUpdateCommand.Failed);
        _error.ToString().Should().StartWith($"{nowhere.Database} could not be brought up to this version: ");
        Said.Should().BeEmpty();
    }
}
