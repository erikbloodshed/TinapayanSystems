using System.Globalization;
using AwesomeAssertions;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Postgres;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using Tinapayan.Shared.Testing.Setup;

namespace TinapayanRMS.Setup.Tests.Windows;

/// <summary>
/// This PC's PostgreSQL opened to the business's other PCs, as setup does it (the repository's docs/adr/0005): an app's role let
/// in, encrypted, and no other; closed again; and put back whatever point it stops at. On a server of the tests' own
/// (<see cref="ScratchPostgres"/>), whose pg_hba.conf lets postgres alone in from the PC itself, so a role is let in by
/// setup's line or not at all: the tests' connections come from this PC, whose loopback is one of its subnets.
/// </summary>
[NotInParallel("SetupDatabase")]
[ClassDataSource<ScratchPostgres>(Shared = SharedType.PerClass)]
public class OtherPcsTests(ScratchPostgres server) : IDisposable
{
    private const string Role = "tinapayanrms";
    private const string OtherRole = "tinapayansms";
    private const string Mms = "tinapayanmms";
    private const string Database = "tinapayan";
    private const string Service = "postgresql-x64-19";

    /// <summary>This PC, as another is reached: not localhost, so encrypted.</summary>
    private const string ThisPcAsAnother = "127.0.0.1";

    /// <summary>The PC's loopback by an address that isn't one of those an app takes for its own PC's.</summary>
    private const string LoopbackAsAnother = "127.0.0.2";

    private static readonly FirewallRule Firewall = new("Tinapayan PostgreSQL", "TCP", 5432, "The business's other computers");

    /// <summary>The app's own rule, as its script made it before setup opened the database.</summary>
    private static readonly FirewallRule ScriptsFirewall = new("TinapayanRMS database (PostgreSQL)", "TCP", 5432, "The application's other computers");

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayanrms-other-pcs-tests", Guid.NewGuid().ToString("N"));
    private readonly FakeWindows windows = new();

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private PostgresTarget Superuser => server.As("postgres");

    private string Hba => Path.Combine(server.Data, "pg_hba.conf");

    private static string Section(string role) => role["tinapayan".Length..];

    private NetworkAccess Access(string role = Role) => new(Superuser, role, Service, Firewall, ScriptsFirewall);

    private TransactionRunner Runner(IFaults? faults = null) =>
        new(new TransactionContext(Path.Combine(root, "rollback"), faults) { RetryDelays = [], Windows = windows.Ports }, Path.Combine(root, "journal.jsonl"));

    private async Task DoneAsync(ITransactionStep step)
    {
        var outcome = await Runner().RunAsync([step], "tests", null, Cancellation);
        outcome.Result.Should().Be(TransactionResult.Committed, outcome.Failure?.Message);
    }

    /// <summary>The role signing in as the app on another PC does, and the app's section found.</summary>
    private Task<PostgresCheckResult> FromAnotherPcAsync(string role = Role, string? password = null) =>
        PostgresCheck.CheckOtherPcAsync(server.As(role) with { Host = ThisPcAsAnother }, TinapayanRMSApp.Description with { Role = role, Section = Section(role) },
            Database, password ?? server.Password, Cancellation);

    /// <summary>The app as another PC's: ServerConnections.On has this PC's loopback as this one, so the encryption is asked for here.</summary>
    private async Task<ServerAccess> AppThereAsync(string role, string? password = null)
    {
        var passFile = Path.Combine(root, "there", "pgpass.conf");
        Directory.CreateDirectory(Path.GetDirectoryName(passFile)!);
        await File.WriteAllTextAsync(passFile,
            PgPassRules.Line(LoopbackAsAnother, Superuser.Port.ToString(CultureInfo.InvariantCulture), "*", role, password ?? server.Password) + "\n", Cancellation);
        return await new ServerAccount(new NpgsqlConnectionStringBuilder(ServerConnections.On("Database=tinapayan", LoopbackAsAnother))
        {
            Port = Superuser.Port,
            Username = role,
            Passfile = passFile,
        }.ConnectionString, "TinapayanRMS").CheckAsync(Cancellation);
    }

    private Task<ProgramResult> RunAsync(string role, string database, string sql, string sslMode) =>
        new ProcessRunner().RunAsync(Path.Combine(Superuser.Bin, "psql.exe"),
            ["-h", ThisPcAsAnother, "-p", Superuser.Port.ToString(CultureInfo.InvariantCulture), "-U", role, "-d", database, "--no-password", "-v", "ON_ERROR_STOP=1", "-q", "-At", "-c", sql],
            new Dictionary<string, string> { ["PGPASSWORD"] = server.Password, ["PGSSLMODE"] = sslMode, ["LC_MESSAGES"] = "C" }, null, Cancellation);

    private async Task<string> AskAsync(string sql)
    {
        var result = await RunAsync("postgres", "postgres", sql, "prefer");
        result.ExitCode.Should().Be(0, result.Said);
        return result.Output.Trim();
    }

    /// <summary>Everything setup changes to let the others in, as it is now.</summary>
    private async Task<string> StateAsync() =>
        $"""
        {await File.ReadAllTextAsync(Hba, Cancellation)}
        {await File.ReadAllTextAsync(Path.Combine(server.Data, "postgresql.auto.conf"), Cancellation)}
        {string.Join(' ', Directory.GetFiles(server.Data, "tinapayan.*").Select(Path.GetFileName))}
        {windows.State}
        """;

    [Before(Test)]
    public async Task SetUpAsync()
    {
        await File.WriteAllTextAsync(Hba, "host all postgres 127.0.0.1/32 scram-sha-256\nhost all postgres ::1/128 scram-sha-256\n", Cancellation);
        foreach (var made in Directory.GetFiles(server.Data, "tinapayan.*"))
        {
            File.Delete(made);
        }

        await AskAsync("ALTER SYSTEM RESET ALL");
        await AskAsync("SELECT pg_reload_conf()");
        await UntilAsync("off");
        windows.Services.Add(new ServiceConfig(Service, Service, "", "", "", StartsWithWindows: true), ServiceState.Running);
        await AskAsync($"DROP DATABASE IF EXISTS {Database} WITH (FORCE)");
        await AskAsync($"DROP ROLE IF EXISTS {Role}, {OtherRole}, {Mms}");
        foreach (var role in new[] { Role, OtherRole, Mms })
        {
            await AskAsync($"CREATE ROLE {role} LOGIN CREATEDB PASSWORD '{server.Password}'");
        }

        foreach (var role in new[] { Role, OtherRole, Mms })
        {
            await DoneAsync(new MakeSectionStep(Superuser, Database, isShared: true, Section(role), role, "Making the section"));
        }
    }

    // A connection's own setting is the server's once the server has read it again.
    private async Task UntilAsync(string ssl)
    {
        for (var tries = 0; await AskAsync("SHOW ssl") != ssl; tries++)
        {
            tries.Should().BeLessThan(40, $"ssl goes {ssl}");
            await Task.Delay(250, Cancellation);
        }
    }

    [Test]
    public async Task An_app_let_in_signs_in_encrypted_alone_and_no_other_role_does()
    {
        (await FromAnotherPcAsync()).Problem.Should().Contain("choose to allow the business's other computers to use its database");

        await DoneAsync(new LetOtherPcsInStep(Access(), "Letting the others in"));

        (await FromAnotherPcAsync()).Problem.Should().BeNull();
        (await FromAnotherPcAsync(password: "wrong")).Should().Match<PostgresCheckResult>(check => check.Refused && check.Problem!.Contains("refused that password"));
        (await RunAsync(Role, Database, "SELECT ssl FROM pg_stat_ssl WHERE pid = pg_backend_pid()", "require")).Output.Trim().Should().Be("t");
        (await RunAsync(Role, Database, "SELECT 1", "disable")).Said.Should().Contain("no pg_hba.conf entry", "nothing of it goes unencrypted");
        foreach (var kept in new[] { OtherRole, Mms })
        {
            (await FromAnotherPcAsync(kept)).Problem.Should().Contain("does not let", kept);
        }

        (await PostgresCheck.OpenOnAsync(server.As(Role), server.Password, Cancellation)).Should().BeEmpty("every session here is this computer's");
        (await AskAsync("SELECT string_agg(address, ' ' ORDER BY address) FROM pg_hba_file_rules WHERE type = 'hostssl' AND error IS NULL")).Should().Be("fe80:: samenet");

        (await AskAsync("SELECT setting FROM pg_file_settings WHERE name = 'listen_addresses' AND sourcefile LIKE '%auto.conf'")).Should().Be("*");

        // The app's own sign-in, as it opens there.
        (await AppThereAsync(Role)).Should().Be(ServerAccess.Ready);
        (await AppThereAsync(Role, "wrong")).Should().Be(ServerAccess.NoAccount);
        (await AppThereAsync(OtherRole)).Should().Be(ServerAccess.NotLetIn);
        windows.State.Should().Contain("rule ").And.Contain("Tinapayan PostgreSQL").And.Contain("Running");
    }

    [Test]
    public async Task The_next_app_let_in_keeps_the_first_and_the_port_is_closed_with_the_last()
    {
        await DoneAsync(new LetOtherPcsInStep(Access(), "Letting the others in"));
        var certificate = await File.ReadAllTextAsync(Path.Combine(server.Data, "tinapayan.crt"), Cancellation);
        await DoneAsync(new LetOtherPcsInStep(Access(OtherRole), "Letting the others in"));

        (await FromAnotherPcAsync()).Right.Should().BeTrue();
        (await FromAnotherPcAsync(OtherRole)).Right.Should().BeTrue();
        (await File.ReadAllTextAsync(Path.Combine(server.Data, "tinapayan.crt"), Cancellation)).Should().Be(certificate, "encryption was on already");

        await DoneAsync(new KeepOtherPcsOutStep(Access(), "Closing it"));
        (await FromAnotherPcAsync()).Right.Should().BeFalse();
        (await FromAnotherPcAsync(OtherRole)).Right.Should().BeTrue();
        windows.State.Should().Contain("Tinapayan PostgreSQL");

        await DoneAsync(new KeepOtherPcsOutStep(Access(OtherRole), "Closing it"));
        (await FromAnotherPcAsync(OtherRole)).Right.Should().BeFalse();
        windows.State.Should().NotContain("Tinapayan PostgreSQL");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Whatever_point_it_stops_at_PostgreSQL_and_the_firewall_are_as_they_were(bool cut)
    {
        var before = await StateAsync();
        foreach (var point in new[] { "certificate made", "role let in", "step 0 ran" })
        {
            var faults = cut ? new FaultPlan().CrashAt(point) : new FaultPlan().FailAt(point);
            try
            {
                (await Runner(faults).RunAsync([new LetOtherPcsInStep(Access(), "Letting the others in")], "tests", null, Cancellation))
                    .Should().Match<TransactionOutcome>(outcome => outcome.Result == TransactionResult.RolledBack && outcome.Failure is InjectedFailureException, point);
            }
            catch (SimulatedCrashException)
            {
                (await Runner().RecoverAsync(null)).Result.Should().Be(RecoveryResult.RolledBack, point);
            }

            (await StateAsync()).Should().Be(before, point);
            await UntilAsync("off");
            (await FromAnotherPcAsync()).Right.Should().BeFalse(point);
        }
    }

    [Test]
    public async Task What_the_apps_script_opened_is_opened_by_setup_in_its_place_or_put_back()
    {
        await File.AppendAllTextAsync(Hba, $"host    {Role}    {Role}    samenet    scram-sha-256\n", Cancellation);
        await windows.Ports.Firewall.AddAsync(ScriptsFirewall, Cancellation);
        var before = await StateAsync();

        (await Runner(new FaultPlan().FailAt("role let in")).RunAsync([new LetOtherPcsInStep(Access(), "Letting the others in")], "tests", null, Cancellation))
            .Result.Should().Be(TransactionResult.RolledBack);
        (await StateAsync()).Should().Be(before);

        await DoneAsync(new LetOtherPcsInStep(Access(), "Letting the others in"));
        (await FromAnotherPcAsync()).Right.Should().BeTrue();
        NetworkAccessRules.LetsInByScript(await File.ReadAllTextAsync(Hba, Cancellation), Role).Should().BeFalse("it let in unencrypted too");
        (await windows.Ports.Firewall.ExistsAsync(ScriptsFirewall.Name, Cancellation)).Should().BeFalse();
        (await windows.Ports.Firewall.ExistsAsync(Firewall.Name, Cancellation)).Should().BeTrue();
    }

    [Test]
    public async Task A_pg_hba_conf_PostgreSQL_cant_read_is_left_alone_and_named()
    {
        await File.AppendAllTextAsync(Hba, "host all nobody nowhere at all\n", Cancellation);
        var before = await StateAsync();

        var outcome = await Runner().RunAsync([new LetOtherPcsInStep(Access(), "Letting the others in")], "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.RolledBack);
        outcome.Failure!.Message.Should().Contain("could not load").And.Contain("pg_hba.conf");
        (await StateAsync()).Should().Be(before);
    }

    [Test]
    public async Task The_password_for_another_PC_is_kept_for_it_alone_and_put_back_where_it_isnt_taken()
    {
        await DoneAsync(new LetOtherPcsInStep(Access(), "Letting the others in"));
        Directory.CreateDirectory(root);
        var passFile = Path.Combine(root, "pgpass.conf");
        await File.WriteAllTextAsync(passFile, "localhost:5432:*:tinapayanrms:here\r\n", Cancellation);
        var there = server.As(Role) with { Host = ThisPcAsAnother, PassFile = passFile };

        (await Runner().RunAsync([new KeepOtherPcsPasswordStep(there, Database, "wrong", "Keeping it")], "tests", null, Cancellation))
            .Result.Should().Be(TransactionResult.RolledBack);
        (await File.ReadAllTextAsync(passFile, Cancellation)).Should().Be("localhost:5432:*:tinapayanrms:here\r\n");

        // The step writes the port PostgreSQL has at the business, so here only what it wrote is looked at.
        AppRole.WriteLine(Role, passFile, server.Password, ThisPcAsAnother);
        AppRole.PasswordIn(Role, passFile, ThisPcAsAnother).Should().Be(server.Password);
        AppRole.PasswordIn(Role, passFile).Should().Be("here");
        AppRole.PasswordIn(Role, passFile, "another-pc").Should().BeNull();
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
