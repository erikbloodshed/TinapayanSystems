using System.Globalization;
using AwesomeAssertions;
using TinapayanMMS.Setup.Core.Transactions;
using TinapayanMMS.Setup.Core.Windows;

namespace TinapayanMMS.Setup.Tests.Windows;

/// <summary>
/// The shop's database copied aside before an update and put back if the update fails (docs/adr/0031), on the PostgreSQL
/// the tests run on, in Setup.Tests' own database (tests/CLAUDE.md), as the tinapayanmms role with its password in the
/// developer's pgpass.conf: whatever point the update fails or is cut at, the tables and rows are as they were, and no
/// copy is left behind.
/// </summary>
[NotInParallel("SetupDatabase")]
public class DatabaseCopyTests : IDisposable
{
    private const string Database = "tinapayanmms_test_setup";

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private static readonly PostgresTarget Target = new(@"C:\Program Files\PostgreSQL\19\bin", 5432, "tinapayanmms",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "postgresql", "pgpass.conf"));

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayanmms-database-tests", Guid.NewGuid().ToString("N"));

    private TransactionContext Context(IFaults? faults = null) =>
        new(Path.Combine(root, "rollback"), faults) { RetryDelays = [], Windows = new FakeWindows().Ports };

    private TransactionRunner Runner(IFaults? faults = null) => new(Context(faults), Path.Combine(root, "journal.jsonl"));

    private static IReadOnlyList<ITransactionStep> Update() =>
    [
        new CopyDatabaseStep(Target, Database, "Copying the shop's data aside"),
        new SqlStep(Database, "CREATE TABLE added (id int); INSERT INTO stock (item, quantity) VALUES ('Butter', 3); UPDATE stock SET quantity = 0 WHERE item = 'Flour';"),
    ];

    [Before(Test)]
    public async Task MakeTheShopsDatabaseAsync()
    {
        await DropAllAsync();
        await Sql("postgres", $"CREATE DATABASE \"{Database}\" TEMPLATE template0 ENCODING 'UTF8'");
        await Sql(Database, "CREATE TABLE stock (item text PRIMARY KEY, quantity numeric NOT NULL); INSERT INTO stock VALUES ('Flour', 25.5), ('Sugar', 10);");
    }

    [After(Test)]
    public Task DropTheShopsDatabaseAsync() => DropAllAsync();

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

    /// <summary>The shop's tables and rows, and the databases there are.</summary>
    private static async Task<string> ShopAsync() =>
        $"{await Sql(Database, "SELECT string_agg(table_name, ',' ORDER BY table_name) FROM information_schema.tables WHERE table_schema = 'public'")}" +
        $" | {await Sql(Database, "SELECT string_agg(item || '=' || quantity, ',' ORDER BY item) FROM stock")}" +
        $" | {await Sql("postgres", $"SELECT string_agg(datname, ',' ORDER BY datname) FROM pg_database WHERE datname LIKE '{Database}%'")}";

    [Test]
    public async Task An_update_kept_drops_the_copy_and_keeps_what_it_changed()
    {
        var outcome = await Runner().RunAsync(Update(), "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.Committed);
        (await ShopAsync()).Should().Be($"added,stock | Butter=3,Flour=0,Sugar=10 | {Database}");
    }

    [Test]
    public async Task A_failure_or_a_power_cut_at_any_point_puts_the_shops_data_back_as_it_was()
    {
        var before = await ShopAsync();
        var rehearsal = new FaultPlan();
        await Runner(rehearsal).RunAsync(Update(), "tests", null, Cancellation);
        var points = rehearsal.Passed.Where(point => !point.StartsWith("commit", StringComparison.Ordinal) && point != "committed").ToList();

        foreach (var point in points)
        {
            foreach (var crash in new[] { false, true })
            {
                await MakeTheShopsDatabaseAsync();
                var faults = crash ? new FaultPlan().CrashAt(point) : new FaultPlan().FailAt(point);
                try
                {
                    await Runner(faults).RunAsync(Update(), "tests", null, Cancellation);
                }
                catch (SimulatedCrashException)
                {
                    await Runner().RecoverAsync(null);
                }

                (await ShopAsync()).Should().Be(before, $"{(crash ? "cut" : "failed")} at {point}");
            }
        }
    }

    /// <summary>A step changing the database, as MMS Server's update does.</summary>
    private sealed class SqlStep(string database, string sql) : ITransactionStep
    {
        public string Title => "Updating the shop's data";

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
