using System.Globalization;
using AwesomeAssertions;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using Tinapayan.Shared.Testing.Setup;

namespace TinapayanRMS.Setup.Tests.Windows;

/// <summary>
/// The database the business's apps share, each in its section (the repository's docs/adr/0004), as setup makes it: each role
/// kept to its own section, and whatever point an update fails or is cut at, every section, role and right as it was. Setup
/// does this as postgres, which no test is on the developer's server, so these have a server of their own
/// (<see cref="ScratchPostgres"/>).
/// </summary>
[NotInParallel("SetupDatabase")]
[ClassDataSource<ScratchPostgres>(Shared = SharedType.PerClass)]
public class SharedDatabaseTests(ScratchPostgres server) : IDisposable
{
    private const string Database = "tinapayan";
    private const string OwnDatabase = "business";
    private const string Role = "tinapayanrms";
    private const string Reader = "tinapayanrms_reader";
    private const string OtherRole = "tinapayansms";

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private PostgresTarget Superuser => server.As("postgres");

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayanrms-shared-database-tests", Guid.NewGuid().ToString("N"));

    private PostgresTarget As(string role) => server.As(role);

    private TransactionContext Context(IFaults? faults = null) =>
        new(Path.Combine(root, "rollback"), faults) { RetryDelays = [], Windows = new FakeWindows().Ports };

    private TransactionRunner Runner(IFaults? faults = null) => new(Context(faults), Path.Combine(root, "journal.jsonl"));

    private MakeSectionStep MakeSection(string section = "rms", string role = Role) =>
        new(Superuser, Database, isShared: true, section, role, "Making the section");

    /// <summary>An update into the shared database, with the API's role let read: the steps an install runs on it.</summary>
    private IReadOnlyList<ITransactionStep> Update() =>
    [
        MakeSection(),
        new ReaderAccessStep(Superuser, Database, "rms", Role, Reader, "Letting the reader in"),
        new CopySectionStep(As(Role), Database, "rms", "Copying the section aside"),
        new SqlStep(As(Role),
            """
            CREATE TABLE IF NOT EXISTS rms.stock (item text PRIMARY KEY, quantity numeric NOT NULL);
            CREATE TABLE rms.added (id int);
            INSERT INTO rms.stock VALUES ('Butter', 3);
            UPDATE rms.stock SET quantity = 0 WHERE item = 'Flour'
            """),
    ];

    [Before(Test)]
    public async Task MakeTheRolesAsync()
    {
        await Sql(Superuser, "postgres", $"DROP DATABASE IF EXISTS {Database} WITH (FORCE)");
        await Sql(Superuser, "postgres", $"DROP DATABASE IF EXISTS {OwnDatabase} WITH (FORCE)");
        await Sql(Superuser, "postgres", $"DROP ROLE IF EXISTS {Role}, {Reader}, {OtherRole}");
        await Sql(Superuser, "postgres",
            $"""
            CREATE ROLE {Role} LOGIN CREATEDB PASSWORD '{server.Password}';
            CREATE ROLE {OtherRole} LOGIN CREATEDB PASSWORD '{server.Password}';
            CREATE ROLE {Reader} LOGIN PASSWORD '{server.Password}';
            GRANT pg_read_all_data TO {Reader}
            """);
    }

    private static async Task<string> Sql(PostgresTarget target, string database, string sql)
    {
        var result = await RunAsync(target, database, sql);
        result.ExitCode.Should().Be(0, result.Said);
        return result.Output.Trim();
    }

    private static Task<ProgramResult> RunAsync(PostgresTarget target, string database, string sql) =>
        new ProcessRunner().RunAsync(Path.Combine(target.Bin, "psql.exe"),
            ["-h", "localhost", "-p", target.Port.ToString(CultureInfo.InvariantCulture), "-U", target.Role, "-d", database, "--no-password", "-v", "ON_ERROR_STOP=1", "-q", "-At", "-c", sql],
            new Dictionary<string, string> { ["PGPASSFILE"] = target.PassFile }, null, Cancellation);

    /// <summary>Another app's section there already, as its setup made it, with a table.</summary>
    private async Task MakeTheOthersAsync()
    {
        (await Runner().RunAsync([MakeSection("sms", OtherRole)], "tests", null, Cancellation)).Result.Should().Be(TransactionResult.Committed);
        await Sql(As(OtherRole), Database, "CREATE TABLE sms.orders (id int PRIMARY KEY); INSERT INTO sms.orders VALUES (1), (2)");
    }

    /// <summary>This app's section there already too, from an install before.</summary>
    private async Task MakeThisAppsAsync()
    {
        (await Runner().RunAsync(Update().Take(2).ToList(), "tests", null, Cancellation)).Result.Should().Be(TransactionResult.Committed);
        await Sql(As(Role), Database, "CREATE TABLE rms.stock (item text PRIMARY KEY, quantity numeric NOT NULL); INSERT INTO rms.stock VALUES ('Flour', 25.5), ('Sugar', 10)");
    }

    /// <summary>The database's sections, tables, rows and rights, and what the reader may read across the server.</summary>
    private async Task<string> StateAsync()
    {
        var readsAll = await Sql(Superuser, "postgres", $"SELECT pg_has_role('{Reader}', 'pg_read_all_data', 'MEMBER')");
        if (await Sql(Superuser, "postgres", $"SELECT count(*) FROM pg_database WHERE datname = '{Database}'") == "0")
        {
            return $"no database | reads all: {readsAll}";
        }

        var lines = await Sql(Superuser, Database,
            """
            SELECT 'schema ' || nspname || ' ' || pg_get_userbyid(nspowner) || ' ' || coalesce(nspacl::text, '') FROM pg_namespace WHERE nspname !~ '^pg_' AND nspname <> 'information_schema'
            UNION ALL SELECT 'table ' || schemaname || '.' || tablename || ' ' || tableowner || ' ' || (xpath('/row/c/text()', query_to_xml(format('SELECT count(*) AS c FROM %I.%I', schemaname, tablename), false, true, '')))[1]::text
                FROM pg_tables WHERE schemaname !~ '^pg_' AND schemaname <> 'information_schema'
            UNION ALL SELECT 'database ' || datacl::text FROM pg_database WHERE datname = current_database()
            UNION ALL SELECT 'default ' || pg_get_userbyid(defaclrole) || ' ' || defaclobjtype::text || ' ' || defaclacl::text FROM pg_default_acl
            ORDER BY 1
            """);
        return $"{lines.ReplaceLineEndings("\n")}\nreads all: {readsAll}";
    }

    [Test]
    public async Task Each_apps_role_opens_its_own_section_alone_and_the_reader_reads_one()
    {
        await MakeTheOthersAsync();
        await MakeThisAppsAsync();

        (await Sql(As(Role), Database, "SELECT count(*) FROM rms.stock")).Should().Be("2");
        (await RunAsync(As(Role), Database, "SELECT count(*) FROM sms.orders")).Said.Should().Contain("permission denied for schema sms");
        (await RunAsync(As(OtherRole), Database, "SELECT count(*) FROM rms.stock")).Said.Should().Contain("permission denied for schema rms");
        (await Sql(As(Reader), Database, "SELECT count(*) FROM rms.stock")).Should().Be("2");
        (await RunAsync(As(Reader), Database, "SELECT count(*) FROM sms.orders")).Said.Should().Contain("permission denied for schema sms");
        (await RunAsync(As(Reader), Database, "DELETE FROM rms.stock")).Said.Should().Contain("permission denied for table stock");
    }

    // A restore brings a copy in beside the section, and renames it into its place (PostgresBackups).
    [Test]
    public async Task The_reader_still_reads_the_section_once_a_restore_has_put_another_in_its_place()
    {
        await MakeThisAppsAsync();

        await Sql(As(Role), Database,
            """
            CREATE SCHEMA rms_restoring;
            CREATE TABLE rms_restoring.stock (item text PRIMARY KEY, quantity numeric NOT NULL);
            DROP SCHEMA rms CASCADE;
            ALTER SCHEMA rms_restoring RENAME TO rms
            """);

        (await Sql(As(Reader), Database, "SELECT count(*) FROM rms.stock")).Should().Be("0");
    }

    [Test]
    public async Task An_update_kept_leaves_the_other_apps_section_and_connections_alone()
    {
        await MakeTheOthersAsync();
        await MakeThisAppsAsync();
        var others = RunAsync(As(OtherRole), Database, "SELECT pg_sleep(6), count(*) FROM sms.orders");

        var outcome = await Runner().RunAsync(Update(), "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.Committed);
        outcome.Warnings.Should().BeEmpty();
        (await Sql(As(Role), Database, "SELECT string_agg(item || '=' || quantity, ',' ORDER BY item) FROM rms.stock")).Should().Be("Butter=3,Flour=0,Sugar=10");
        (await others).ExitCode.Should().Be(0, "its connection was never ended");
    }

    [Test]
    [Arguments("nothing", false)]
    [Arguments("nothing", true)]
    [Arguments("another application's", false)]
    [Arguments("another application's", true)]
    [Arguments("this application's too", false)]
    [Arguments("this application's too", true)]
    public async Task Whatever_point_it_stops_at_the_database_and_the_roles_rights_are_as_they_were(string there, bool cut)
    {
        if (there != "nothing")
        {
            await MakeTheOthersAsync();
        }

        if (there == "this application's too")
        {
            await MakeThisAppsAsync();
        }

        var before = await StateAsync();
        string[] points = ["database made", "section made", "reader let in", "section dumped", "section copied", "step 3 ran"];
        var reached = 0;
        foreach (var point in points)
        {
            var faults = cut ? new FaultPlan().CrashAt(point) : new FaultPlan().FailAt(point);
            try
            {
                var outcome = await Runner(faults).RunAsync(Update(), "tests", null, Cancellation);
                outcome.Result.Should().Be(TransactionResult.RolledBack, point);
                outcome.Warnings.Should().BeEmpty(point);
                reached += outcome.Failure is FaultNotReachedException ? 0 : 1;
            }
            catch (SimulatedCrashException)
            {
                (await Runner().RecoverAsync(null)).Result.Should().Be(RecoveryResult.RolledBack, point);
                reached++;
            }

            (await StateAsync()).Should().Be(before, point);
        }

        reached.Should().Be(there switch { "nothing" => 4, "another application's" => 3, _ => 5 });
    }

    /// <summary>A name the business chose: the database is the app's own, made by setup, copied whole and updated.</summary>
    [Test]
    public async Task A_database_the_business_named_is_the_apps_to_copy_and_the_reader_reads_it()
    {
        var steps = new ITransactionStep[]
        {
            new MakeSectionStep(Superuser, OwnDatabase, isShared: false, "rms", Role, "Making the section"),
            new ReaderAccessStep(Superuser, OwnDatabase, "rms", Role, Reader, "Letting the reader in"),
            new CopyDatabaseStep(As(Role), OwnDatabase, "Copying the database aside"),
            new SqlStep(As(Role), "CREATE TABLE rms.stock (item text)", OwnDatabase),
        };

        var outcome = await Runner().RunAsync(steps, "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.Committed, outcome.Failure?.Message);
        (await Sql(As(Reader), OwnDatabase, "SELECT count(*) FROM rms.stock")).Should().Be("0");
    }

    [Test]
    public async Task Put_back_the_role_keeps_what_it_could_do_in_a_database_that_was_its_own()
    {
        await Sql(As(Role), "postgres", $"CREATE DATABASE {OwnDatabase}");

        var outcome = await Runner(new FaultPlan().FailAt("section made")).RunAsync(
            [new MakeSectionStep(Superuser, OwnDatabase, isShared: false, "rms", Role, "Making the section")], "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.RolledBack);
        await Sql(As(Role), OwnDatabase, "CREATE SCHEMA rms");
    }

    [Test]
    public async Task A_shared_database_dropped_since_the_install_is_left_to_the_app_to_make()
    {
        var update = new ITransactionStep[]
        {
            new CopySectionStep(As(Role), Database, "rms", "Copying the section aside"),
            new SqlStep(As(Role), $"CREATE DATABASE {Database}", "postgres"),
        };

        (await Runner(new FaultPlan().FailAt("step 1 ran")).RunAsync(update, "tests", null, Cancellation)).Result.Should().Be(TransactionResult.RolledBack);
        (await StateAsync()).Should().StartWith("no database");
        (await Runner().RunAsync(update, "tests", null, Cancellation)).Result.Should().Be(TransactionResult.Committed);
    }

    /// <summary>
    /// The old database as a failed move leaves it: one the app closed to saves is opened again, whatever else is set on it;
    /// one its data had been moved out of before stays read-only.
    /// </summary>
    [Test]
    [Arguments("", "off")]
    [Arguments("COMMENT ON DATABASE business IS 'Moved into tinapayan'", "on")]
    [Arguments("COMMENT ON DATABASE business IS 'The business''s'", "off")]
    public async Task A_move_put_back_opens_the_old_database_again_unless_its_data_had_left_before(string before, string readOnlyAfter)
    {
        await Sql(As(Role), "postgres", $"CREATE DATABASE {OwnDatabase}");
        await Sql(As(Role), "postgres", $"ALTER DATABASE {OwnDatabase} SET timezone = 'Asia/Manila'");
        if (before.Length > 0)
        {
            await Sql(As(Role), "postgres", before);
        }

        var moving = new SqlStep(As(Role), $"ALTER DATABASE {OwnDatabase} SET default_transaction_read_only = on", "postgres",
            context => ReopenDatabaseUndo.OfMoveAsync(context, As(Role), OwnDatabase, Cancellation));
        (await Runner(new FaultPlan().FailAt("step 0 ran")).RunAsync([moving], "tests", null, Cancellation)).Result.Should().Be(TransactionResult.RolledBack);

        (await Sql(As(Role), OwnDatabase, "SHOW default_transaction_read_only")).Should().Be(readOnlyAfter);
        (await Sql(As(Role), OwnDatabase, "SHOW timezone")).Should().Be("Asia/Manila");
    }

    /// <summary>SQL as a step, for the app's own update.</summary>
    private sealed class SqlStep(PostgresTarget target, string sql, string database = Database, Func<TransactionContext, Task<StepChanges>>? changes = null) : ITransactionStep
    {
        public string Title => "The application's update";

        public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => changes?.Invoke(context) ?? Task.FromResult(StepChanges.None);

        public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct) => Sql(target, database, sql);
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
