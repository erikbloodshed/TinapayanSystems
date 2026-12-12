using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Services;

/// <summary>
/// What a screen's error notice says for each kind of failure, from real database errors: each kind says what happened,
/// rather than one message for every DbUpdateException and another for every driver exception, a database that can't be
/// reached among them. TinapayanRMS's tests, on TinapayanBMS's tables.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class FailureTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public void An_error_it_has_no_words_for_is_shown_in_the_servers_own_without_its_code()
    {
        // XX000, an internal error: Npgsql puts the code before the message, and copies the server's own text into Data.
        Failure.Of(new PostgresException("boom", "ERROR", "ERROR", "XX000"))
            .Should().Be(new Failure("The database reported a problem: boom", IsRejection: false));
    }

    [Test]
    public void Another_drivers_error_with_no_fields_is_read_by_its_code_alone()
    {
        Failure.Of(new OtherDriverException("23505", "duplicate key"))
            .Should().Be(new Failure("That's already there, and it can only be there once.", IsRejection: true), "no index name to say which");
        Failure.Of(new OtherDriverException("XX000", "XX000: boom"))
            .Should().Be(new Failure("The database reported a problem: XX000: boom", IsRejection: false), "no server text, so its message as it is");
        Failure.Of(new OtherDriverException(sqlState: null, "connection lost"))
            .Should().Be(new Failure(Failure.UnreachableText, IsRejection: false));
    }

    /// <summary>A driver's exception other than Npgsql's: a SQLSTATE, and nothing in Data.</summary>
    private sealed class OtherDriverException(string? sqlState, string message) : System.Data.Common.DbException(message)
    {
        public override string? SqlState => sqlState;
    }

    [Test]
    public void A_rule_is_shown_in_its_own_words()
    {
        Failure.Of(new BusinessRuleException("Give the group a name."))
            .Should().Be(new Failure("Give the group a name.", IsRejection: true));
    }

    [Test]
    public void TinapayanRMS_out_of_reach_is_shown_in_its_own_words_and_logged_as_a_failure()
    {
        Failure.Of(new RmsUnavailableException("TinapayanRMS isn't answering at http://office-pc:5290. Check that its Recipe API is running."))
            .Should().Be(new Failure("TinapayanRMS isn't answering at http://office-pc:5290. Check that its Recipe API is running.", IsRejection: false));
    }

    [Test]
    public async Task A_duplicate_name_says_the_name_is_in_use()
    {
        await AddGroupAsync("Dry", 1);

        var failure = await FailureOfAsync(() => AddGroupAsync("Dry", 2));

        failure.Should().Be(new Failure(Failure.DuplicateNameText, IsRejection: true));
    }

    [Test]
    public async Task Deleting_what_something_still_uses_says_it_is_in_use()
    {
        var dry = await AddGroupAsync("Dry", 1);
        await AddPartAsync(dry.Id, grams: 300m);

        var failure = await FailureOfAsync(async () =>
        {
            await using var dbContext = CreateDbContext();
            await dbContext.ComponentGroups.Where(g => g.Id == dry.Id).ExecuteDeleteAsync(Cancellation);
        });

        failure.Should().Be(new Failure(Failure.InUseText, IsRejection: true));
    }

    [Test]
    public async Task Saving_what_refers_to_something_gone_says_so()
    {
        var failure = await FailureOfAsync(() => AddPartAsync(groupId: 999_999, grams: 300m));

        failure.Text.Should().Be("Something this refers to no longer exists. It may have been deleted on another screen.");
        failure.IsRejection.Should().BeTrue();
    }

    [Test]
    public async Task A_value_a_check_constraint_refuses_says_so()
    {
        var dry = await AddGroupAsync("Dry", 1);

        var failure = await FailureOfAsync(() => AddPartAsync(dry.Id, grams: -1m));

        failure.Text.Should().Be("One of the values isn't allowed, so the change wasn't saved.");
    }

    [Test]
    public async Task A_number_too_large_for_its_column_says_so_rather_than_that_the_name_is_taken()
    {
        var dry = await AddGroupAsync("Dry", 1);

        // 16 digits of grams: more than numeric(18,4) holds.
        var failure = await FailureOfAsync(() => AddPartAsync(dry.Id, grams: 1_000_000_000_000_000m));

        failure.Text.Should().Be(Failure.TooLargeText);
    }

    [Test]
    public async Task A_database_that_cant_be_reached_says_so()
    {
        var failure = await FailureOfAsync(async () =>
        {
            // Nothing listens on port 1, so the connection is refused. Windows tries a refused connection again for about two
            // seconds before it gives up, so the timeout leaves it longer than that.
            await using var connection = new NpgsqlConnection("Host=localhost;Port=1;Database=tinapayanbms;Username=tinapayanbms;Timeout=10");
            await connection.OpenAsync(Cancellation);
        });

        failure.Should().Be(new Failure(Failure.UnreachableText, IsRejection: false));
    }

    [Test]
    public async Task A_database_that_cant_be_reached_by_a_query_says_so()
    {
        var failure = await FailureOfAsync(async () =>
        {
            await using var dbContext = new TinapayanBMSDbContext(TinapayanBMSDbContext.CreateOptions(
                "Host=localhost;Port=1;Database=tinapayanbms;Username=tinapayanbms;Timeout=10"));
            await dbContext.ComponentGroups.CountAsync(Cancellation);
        });

        failure.Should().Be(new Failure(Failure.UnreachableText, IsRejection: false));
    }

    [Test]
    public async Task A_save_that_clashes_with_another_says_the_database_was_busy()
    {
        await AddGroupAsync("Dry", 1);

        // A serializable transaction reads the group, another change renames it and commits, and then the first renames
        // it too: PostgreSQL refuses that update (40001), which Npgsql 11 throws as a DbUpdateConcurrencyException.
        var failure = await FailureOfAsync(async () =>
        {
            await using var dbContext = CreateDbContext();
            await using var transaction = await dbContext.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, Cancellation);
            var group = await dbContext.ComponentGroups.SingleAsync(g => g.Name == "Dry", Cancellation);

            await using (var other = CreateDbContext())
            {
                await other.ComponentGroups.ExecuteUpdateAsync(s => s.SetProperty(g => g.Name, "Wet"), Cancellation);
            }

            group.Name = "Main";
            await dbContext.SaveChangesAsync(Cancellation);
        });

        failure.Should().Be(new Failure("The database was busy with another change. Try again.", IsRejection: false));
    }

    [Test]
    public void A_deadlock_in_a_save_says_the_database_was_busy()
    {
        var deadlock = new PostgresException("deadlock detected", "ERROR", "ERROR", PostgresErrorCodes.DeadlockDetected);

        Failure.Of(new DbUpdateConcurrencyException("An error occurred while saving the entity changes.", deadlock))
            .Should().Be(new Failure("The database was busy with another change. Try again.", IsRejection: false));
    }

    [Test]
    public async Task Saving_what_another_PC_deleted_says_to_open_it_again()
    {
        await AddGroupAsync("Dry", 1);

        var failure = await FailureOfAsync(async () =>
        {
            await using var dbContext = CreateDbContext();
            var group = await dbContext.ComponentGroups.SingleAsync(g => g.Name == "Dry", Cancellation);

            await using (var other = CreateDbContext())
            {
                await other.ComponentGroups.ExecuteDeleteAsync(Cancellation);
            }

            group.Name = "Wet";
            await dbContext.SaveChangesAsync(Cancellation);
        });

        failure.Should().Be(new Failure(Failure.ChangedElsewhereText, IsRejection: true));
    }

    [Test]
    public void A_timeout_says_the_database_didnt_answer()
    {
        Failure.Of(new TimeoutException("Execution Timeout Expired.")).Should().Be(new Failure(Failure.TimedOutText, IsRejection: false));
        Failure.Of(new NpgsqlException("Exception while reading from stream", new TimeoutException("Timeout during reading attempt")))
            .Should().Be(new Failure(Failure.TimedOutText, IsRejection: false), "Npgsql wraps a command's timeout in its own exception");
    }

    [Test]
    public async Task A_file_open_in_another_program_says_to_close_it_there()
    {
        var path = Path.Combine(Path.GetTempPath(), $"TinapayanBMS failure {Guid.NewGuid():N}.xlsx");
        await File.WriteAllTextAsync(path, "open in Excel", Cancellation);
        try
        {
            Failure failure;
            await using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                failure = await FailureOfAsync(() => File.WriteAllBytesAsync(path, [1, 2, 3], Cancellation));
            }

            failure.Should().Be(new Failure(Failure.FileInUseText, IsRejection: true));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public async Task A_file_or_folder_that_isnt_there_says_so_and_not_to_close_it_elsewhere()
    {
        var missingFile = Path.Combine(Path.GetTempPath(), $"TinapayanBMS missing {Guid.NewGuid():N}.backup");
        var inMissingFolder = Path.Combine(Path.GetTempPath(), $"TinapayanBMS missing {Guid.NewGuid():N}", "plan.xlsx");

        var file = await FailureOfAsync(() => File.ReadAllBytesAsync(missingFile, Cancellation));
        var folder = await FailureOfAsync(() => File.WriteAllBytesAsync(inMissingFolder, [1, 2, 3], Cancellation));

        file.Should().Be(new Failure(Failure.FileMissingText, IsRejection: true));
        folder.Should().Be(new Failure(Failure.FileMissingText, IsRejection: true));
    }

    [Test]
    public void Any_other_trouble_with_a_file_says_what_windows_said_and_not_to_close_it_elsewhere()
    {
        var failure = Failure.Of(new IOException("There is not enough space on the disk." + Environment.NewLine + "   at Somewhere()"));

        failure.Should().Be(new Failure("Couldn't read or write the file: There is not enough space on the disk.", IsRejection: true));
    }

    [Test]
    public void A_backup_tool_that_stopped_says_why_in_its_own_words()
    {
        var failure = Failure.Of(new PostgresToolException(
            "pg_dump", "pg_dump: error: connection to server failed: fe_sendauth: no password supplied" + Environment.NewLine + "pg_dump: more"));

        failure.Should().Be(new Failure(
            "PostgreSQL's pg_dump reported a problem: pg_dump: error: connection to server failed: fe_sendauth: no password supplied", IsRejection: false));
    }

    [Test]
    public void A_place_windows_wont_let_the_app_use_says_to_pick_another()
    {
        Failure.Of(new UnauthorizedAccessException(@"Access to the path 'C:\Windows\plan.xlsx' is denied."))
            .Should().Be(new Failure(Failure.NoAccessText, IsRejection: true));
    }

    [Test]
    public void Anything_else_is_a_bug_that_still_says_what_went_wrong()
    {
        var failure = Failure.Of(new InvalidOperationException("Sequence contains no elements" + Environment.NewLine + "   at Somewhere()"));

        failure.Text.Should().Be("Something went wrong, and the details went to the log: Sequence contains no elements");
        failure.IsRejection.Should().BeFalse("it's logged as an error, with its stack");
    }

    /// <summary>Part of a mix's flour weighed into a group, saved straight to the database.</summary>
    private async Task AddPartAsync(int groupId, decimal grams)
    {
        await using var dbContext = CreateDbContext();
        dbContext.MixLineParts.Add(new MixLinePart
        {
            RmsSubAssemblyId = 7, RmsIngredientId = 1, GroupId = groupId, Grams = grams, CachedName = "Flour",
        });
        await dbContext.SaveChangesAsync(Cancellation);
    }

    private static async Task<Failure> FailureOfAsync(Func<Task> act)
    {
        try
        {
            await act();
        }
        catch (Exception ex)
        {
            return Failure.Of(ex);
        }

        throw new InvalidOperationException("It didn't fail.");
    }
}
