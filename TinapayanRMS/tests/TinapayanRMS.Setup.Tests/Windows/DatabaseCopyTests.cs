using System.Diagnostics;
using System.Globalization;
using AwesomeAssertions;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using Tinapayan.Shared.Testing.Setup;

namespace TinapayanRMS.Setup.Tests.Windows;

/// <summary>
/// The business's database copied aside before an update and put back if the update fails (the repository's docs/adr/0003), on the PostgreSQL
/// the tests run on, in Setup.Tests' own database (tests/CLAUDE.md), as the tinapayanrms role with its password in the
/// developer's pgpass.conf: whatever point the update fails or is cut at, the tables and rows are as they were, and no
/// copy is left behind.
/// </summary>
[NotInParallel("SetupDatabase")]
public class DatabaseCopyTests : IDisposable
{
    private const string Database = "tinapayanrms_test_setup";

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private static readonly PostgresTarget Target = new(@"C:\Program Files\PostgreSQL\19\bin", 5432, "tinapayanrms",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "postgresql", "pgpass.conf"));

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayanrms-database-tests", Guid.NewGuid().ToString("N"));

    private TransactionContext Context(IFaults? faults = null) =>
        new(Path.Combine(root, "rollback"), faults) { RetryDelays = [], Windows = new FakeWindows().Ports };

    private TransactionRunner Runner(IFaults? faults = null) => new(Context(faults), Path.Combine(root, "journal.jsonl"));

    private static IReadOnlyList<ITransactionStep> Update() =>
    [
        new CopyDatabaseStep(Target, Database, "Copying the business's data aside"),
        new SqlStep(Database, "CREATE TABLE added (id int); INSERT INTO stock (item, quantity) VALUES ('Butter', 3); UPDATE stock SET quantity = 0 WHERE item = 'Flour';"),
    ];

    [Before(Test)]
    public async Task MakeTheBusinessDatabaseAsync()
    {
        await DropAllAsync();
        await Sql("postgres", $"CREATE DATABASE \"{Database}\" TEMPLATE template0 ENCODING 'UTF8'");
        await Sql(Database, "CREATE TABLE stock (item text PRIMARY KEY, quantity numeric NOT NULL); INSERT INTO stock VALUES ('Flour', 25.5), ('Sugar', 10);");
    }

    [After(Test)]
    public Task DropTheBusinessDatabaseAsync() => DropAllAsync();

    private static async Task DropAllAsync()
    {
        var left = await Sql("postgres", $"SELECT string_agg(datname, ',') FROM pg_database WHERE datname LIKE '{Database}%'");
        foreach (var name in left.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            // Not WITH (FORCE): it also ends an autovacuum worker in the database, which this role may not; a plain drop stops one itself.
            await Sql("postgres", $"DROP DATABASE \"{name}\"");
        }
    }

    private static async Task<string> Sql(string database, string sql)
    {
        var result = await new ProcessRunner().RunAsync(Path.Combine(Target.Bin, "psql.exe"),
            ["-h", "localhost", "-p", Target.Port.ToString(CultureInfo.InvariantCulture), "-U", Target.Role, "-d", database, "--no-password", "-v", "ON_ERROR_STOP=1", "-At", "-c", sql],
            new Dictionary<string, string> { ["PGPASSFILE"] = Target.PassFile }, null, Cancellation);
        result.ExitCode.Should().Be(0, result.Said);
        return result.Output.Trim();
    }

    /// <summary>The business's tables and rows, and the databases there are.</summary>
    private static async Task<string> BusinessAsync() =>
        $"{await Sql(Database, "SELECT string_agg(table_name, ',' ORDER BY table_name) FROM information_schema.tables WHERE table_schema = 'public'")}" +
        $" | {await Sql(Database, "SELECT string_agg(item || '=' || quantity, ',' ORDER BY item) FROM stock")}" +
        $" | {await Sql("postgres", $"SELECT string_agg(datname, ',' ORDER BY datname) FROM pg_database WHERE datname LIKE '{Database}%'")}";

    [Test]
    public async Task An_update_kept_drops_the_copy_and_keeps_what_it_changed()
    {
        var outcome = await Runner().RunAsync(Update(), "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.Committed);
        (await BusinessAsync()).Should().Be($"added,stock | Butter=3,Flour=0,Sugar=10 | {Database}");
    }

    [Test]
    public async Task An_update_kept_drops_the_copy_even_with_someone_in_it()
    {
        using var someone = new OpenTheCopyStep();

        var outcome = await Runner().RunAsync([.. Update(), someone], "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.Committed);
        outcome.Warnings.Should().BeEmpty();
        (await BusinessAsync()).Should().Be($"added,stock | Butter=3,Flour=0,Sugar=10 | {Database}");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task A_first_installs_database_made_by_the_update_goes_again_if_the_install_fails(bool cut)
    {
        await DropAllAsync();
        IReadOnlyList<ITransactionStep> firstInstall =
        [
            new CopyDatabaseStep(Target, Database, "Copying the business's data aside"),
            new SqlStep("postgres", $"CREATE DATABASE \"{Database}\" TEMPLATE template0 ENCODING 'UTF8'"),
        ];
        var faults = cut ? new FaultPlan().CrashAt("step 1 ran") : new FaultPlan().FailAt("step 1 ran");

        try
        {
            (await Runner(faults).RunAsync(firstInstall, "tests", null, Cancellation)).Result.Should().Be(TransactionResult.RolledBack);
        }
        catch (SimulatedCrashException)
        {
            await Runner().RecoverAsync(null);
        }

        (await Sql("postgres", $"SELECT count(*) FROM pg_database WHERE datname LIKE '{Database}%'")).Should().Be("0");
    }

    [Test]
    public void The_copys_name_is_kept_whole_by_PostgreSQL_however_long_the_databases_is()
    {
        var at = new DateTime(2026, 12, 11, 14, 30, 5);

        CopyDatabaseStep.CopyName("tinapayanrms", at).Should().Be("tinapayanrms_setup_20261211_143005");
        var longest = CopyDatabaseStep.CopyName(new string('a', 49), at);
        longest.Should().HaveLength(Psql.MaxNameLength).And.EndWith("_setup_20261211_143005");
    }

    [Test]
    public async Task A_failure_or_a_power_cut_at_any_point_puts_the_business_data_back_as_it_was()
    {
        var before = await BusinessAsync();
        var rehearsal = new FaultPlan();
        await Runner(rehearsal).RunAsync(Update(), "tests", null, Cancellation);
        var points = rehearsal.Passed.Where(point => !point.StartsWith("commit", StringComparison.Ordinal) && point != "committed").ToList();

        foreach (var point in points)
        {
            foreach (var crash in new[] { false, true })
            {
                await MakeTheBusinessDatabaseAsync();
                var faults = crash ? new FaultPlan().CrashAt(point) : new FaultPlan().FailAt(point);
                try
                {
                    await Runner(faults).RunAsync(Update(), "tests", null, Cancellation);
                }
                catch (SimulatedCrashException)
                {
                    await Runner().RecoverAsync(null);
                }

                (await BusinessAsync()).Should().Be(before, $"{(crash ? "cut" : "failed")} at {point}");
            }
        }
    }

    /// <summary>A session opened in the copy as the update runs, as the app's own role (the app, opened again too soon).</summary>
    private sealed class OpenTheCopyStep : ITransactionStep, IDisposable
    {
        private Process? psql;

        public string Title => "Someone opening the copy";

        public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.None);

        public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
        {
            var copy = await Sql("postgres", $"SELECT datname FROM pg_database WHERE datname LIKE '{Database}_setup_%'");
            var start = new ProcessStartInfo(Path.Combine(Target.Bin, "psql.exe"))
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            foreach (var argument in new[] { "-h", "localhost", "-p", "5432", "-U", Target.Role, "-d", copy, "--no-password", "-c", "SELECT pg_sleep(60)" })
            {
                start.ArgumentList.Add(argument);
            }

            start.Environment["PGPASSFILE"] = Target.PassFile;
            psql = Process.Start(start);
            var giveUpAt = DateTime.UtcNow.AddSeconds(15);
            while (await Sql("postgres", $"SELECT count(*) FROM pg_stat_activity WHERE datname = '{copy}'") == "0")
            {
                DateTime.UtcNow.Should().BeBefore(giveUpAt, "psql should be in the copy by now");
                await Task.Delay(100, ct);
            }
        }

        public void Dispose()
        {
            if (psql is { HasExited: false })
            {
                psql.Kill();
            }

            psql?.Dispose();
        }
    }

    /// <summary>A step changing the database, as the app's --update-database does.</summary>
    private sealed class SqlStep(string database, string sql) : ITransactionStep
    {
        public string Title => "Updating the business's data";

        public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.None);

        public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
        {
            var result = await context.Windows.Programs.RunAsync(Path.Combine(Target.Bin, "psql.exe"),
                ["-h", "localhost", "-p", "5432", "-U", Target.Role, "-d", database, "--no-password", "-v", "ON_ERROR_STOP=1", "-c", sql],
                new Dictionary<string, string> { ["PGPASSFILE"] = Target.PassFile }, null, ct);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException(result.Said);
            }
        }
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);
        try
        {
            Directory.Delete(root, recursive: true);
        }
        catch (IOException)
        {
            // A test's leftovers in the temp folder do no harm.
        }
    }
}
