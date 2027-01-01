using AwesomeAssertions;
using Tinapayan.Shared.Setup;
using TinapayanMMS.Setup.Servers;

namespace TinapayanMMS.Setup.Tests.Flows;

/// <summary>
/// SetupFlow: what setup asks on a PC, from what's installed there, and what's chosen in the end (docs/adr/0029, 0031):
/// a workstation finds its server and trusts it, the server's PC is asked the postgres password only where someone else
/// installed PostgreSQL, an update asks nothing, a run for IT takes its answers from the command line.
/// </summary>
public class SetupFlowTests
{
    private static readonly ServerCheck Office = new("https://office-pc:5292", "OFFICE-PC", "1.0.40", "AA:BB:CC", null);

    private static readonly SetupAnswers Workstation = new() { Role = PcRole.Workstation };

    private static readonly SetupAnswers ServersPc = new() { Role = PcRole.Server };

    [Test]
    public void A_workstation_finds_the_business_server_and_trusts_its_certificate()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, TinapayanMMSApp.Live);

        flow.Start.Should().Be(SetupStart.FirstInstall);
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Role);
        flow.Next(Workstation).Should().Be(SetupQuestion.Server);
        var found = flow.OnlyServer([Office]);
        found.Should().Be(Office);
        flow.OnlyServer([Office, Office with { Name = "BACK-PC", Address = "https://back-pc:5292" }]).Should().BeNull("two answered: it is asked which");
        var answers = Workstation with { Server = found };
        flow.Next(answers).Should().Be(SetupQuestion.Confirm);
        flow.Next(answers with { Confirmed = true }).Should().BeNull();

        var choices = flow.Choose(answers, new FakeHost());

        choices.ServerAddress.Should().Be("https://office-pc:5292");
        choices.ServerFingerprint.Should().Be("AA:BB:CC");
        choices.PasswordSource.Should().Be(PasswordSource.None);
    }

    [Test]
    public void Run_by_the_setup_of_all_the_business_apps_it_asks_only_whats_left()
    {
        SetupAnswers Told(SetupFlow flow, params string[] args)
        {
            var options = SetupOptions.Parse(["--one-of-several", .. args], out var problem);
            problem.Should().BeNull();
            options.OneOfSeveral.Should().BeTrue();
            return flow.Told(options.Request);
        }

        var bare = new SetupFlow(Machines.Bare, uninstall: false, TinapayanMMSApp.Live);
        Told(bare, "--server").Should().Be(ServersPc);
        Told(bare, "--workstation", "office-pc").Should().Be(Workstation);
        bare.Next(Told(bare, "--workstation", "office-pc")).Should().Be(SetupQuestion.Server, "its certificate is still to be trusted");

        var update = new SetupFlow(Machines.InstalledServer with { PostgresPasswordKept = true }, uninstall: false, TinapayanMMSApp.Live);
        update.Next(Told(update)).Should().BeNull("it was gone ahead with there");
        var again = new SetupFlow(Machines.SetupsServer, uninstall: false, TinapayanMMSApp.Live);
        again.Next(Told(again)).Should().Be(SetupQuestion.Change);
    }

    [Test]
    public void A_server_that_doesnt_answer_is_taken_only_when_asked()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, TinapayanMMSApp.Live);
        var silent = ServerCheck.Failed("https://business-pc:5292", "No MMS Server answered at https://business-pc:5292.");

        flow.Next(Workstation with { Server = silent }).Should().Be(SetupQuestion.Server);
        flow.Next(Workstation with { Server = silent, InstallAnyway = true }).Should().Be(SetupQuestion.Confirm);
        flow.Choose(Workstation with { Server = silent, InstallAnyway = true }, new FakeHost())
            .Should().Match<InstallChoices>(choices => choices.ServerAddress == "https://business-pc:5292" && choices.ServerFingerprint == null);
    }

    [Test]
    public void A_certificate_left_untrusted_is_left_for_the_app_to_ask_at_its_first_sign_in()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, TinapayanMMSApp.Live);

        flow.Choose(Workstation with { Server = Office, TrustCertificate = false }, new FakeHost())
            .ServerFingerprint.Should().BeNull();
    }

    [Test]
    public void A_server_of_another_version_is_noted()
    {
        var flow = new SetupFlow(Machines.Bare with { SetupVersion = "1.0.41" }, uninstall: false, TinapayanMMSApp.Live);

        flow.VersionNote(Office).Should().Contain("older than this setup's 1.0.41");
        flow.VersionNote(Office with { Version = "1.0.41" }).Should().BeNull();
        flow.VersionNote(Office with { Version = "1.0.50" }).Should().Contain("install version 1.0.50's setup here instead");
    }

    [Test]
    public void The_server_PC_without_PostgreSQL_is_asked_nothing_and_gets_a_password_made_for_it()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, TinapayanMMSApp.Live);

        flow.Next(ServersPc).Should().Be(SetupQuestion.Confirm);
        var choices = flow.Choose(ServersPc, new FakeHost());

        choices.PasswordSource.Should().Be(PasswordSource.Generate);
        choices.PostgresPassword.Should().HaveLength(PasswordGenerator.Length);
        choices.PostgresPortTaken.Should().BeFalse();
        choices.ServerAddress.Should().Be("https://localhost:5292");
    }

    [Test]
    public void PostgreSQL_on_another_port_than_5432_or_5432_taken_where_it_would_go_stops_the_server_PCs_setup_before_it_starts()
    {
        PortProblem(Machines.Bare, ServersPc, new FakeHost { Taken = [5432] }).Should().Be(PostgresPortRules.PortTakenText);
        PortProblem(Machines.Bare, ServersPc, new FakeHost()).Should().BeNull();
        PortProblem(Machines.WithPostgres with { PostgresPort = 5433 }, ServersPc with { PostgresPassword = "typed", PostgresPasswordChecked = true }, new FakeHost())
            .Should().Contain("listens on port 5433, but the application reaches it on 5432");
        PortProblem(Machines.WithPostgres with { PostgresPort = null }, ServersPc with { PostgresPassword = "typed", PostgresPasswordChecked = true }, new FakeHost())
            .Should().BeNull("a port that cannot be told is not held against it");
        PortProblem(Machines.Bare, new SetupAnswers { Role = PcRole.Workstation, Server = new("https://office-pc:5292", "OFFICE-PC", "1.0.40", "AA", null) }, new FakeHost { Taken = [5432] })
            .Should().BeNull("a workstation does not use PostgreSQL");
        PortProblem(Machines.InstalledServer with { PostgresPort = 5433 }, new SetupAnswers(), new FakeHost(), uninstall: true)
            .Should().BeNull("an uninstall does not reach PostgreSQL");
    }

    private static string? PortProblem(Machine machine, SetupAnswers answers, FakeHost host, bool uninstall = false)
    {
        var flow = new SetupFlow(machine, uninstall, TinapayanMMSApp.Live);
        var plan = InstallPlanRules.For(machine, flow.Action(answers), flow.RoleAfter(answers), flow.Choose(answers, host), TinapayanMMSApp.Live);
        return ServerPortRules.ProblemFor(machine, plan);
    }

    [Test]
    public void The_server_PC_with_someone_elses_PostgreSQL_is_asked_its_password_once_and_has_it_checked()
    {
        var flow = new SetupFlow(Machines.WithPostgres, uninstall: false, TinapayanMMSApp.Live);

        flow.Next(ServersPc).Should().Be(SetupQuestion.PostgresPassword);
        flow.Next(ServersPc with { PostgresPassword = "typed" }).Should().Be(SetupQuestion.PostgresPassword, "it is checked before it is taken");
        var answers = ServersPc with { PostgresPassword = "typed", PostgresPasswordChecked = true };
        flow.Next(answers).Should().Be(SetupQuestion.Confirm);

        var choices = flow.Choose(answers, new FakeHost());
        choices.PasswordSource.Should().Be(PasswordSource.Ask);
        choices.PostgresPassword.Should().Be("typed");
    }

    [Test]
    public void A_password_PostgreSQLs_data_left_behind_holds_is_asked_and_checked_only_once_it_is_installed_again()
    {
        var flow = new SetupFlow(Machines.Bare with { PostgresDataLeft = true }, uninstall: false, TinapayanMMSApp.Live);

        flow.Next(ServersPc).Should().Be(SetupQuestion.PostgresPassword);
        flow.Next(ServersPc with { PostgresPassword = "old" }).Should().Be(SetupQuestion.Confirm);
    }

    [Test]
    public void Another_server_on_the_network_is_noted_when_this_PC_is_to_be_the_server()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, TinapayanMMSApp.Live);

        flow.OtherServerNote(PcRole.Server, [Office]).Should().Contain("MMS Server already answers on OFFICE-PC");
        flow.OtherServerNote(PcRole.Workstation, [Office]).Should().BeNull();
        flow.OtherServerNote(PcRole.Server, [Office with { Name = "BUSINESS-PC" }]).Should().BeNull("this computer is BUSINESS-PC");
    }

    [Test]
    public void An_update_of_the_server_PC_asks_nothing_and_keeps_its_role()
    {
        var flow = new SetupFlow(Machines.InstalledServer, uninstall: false, TinapayanMMSApp.Live);

        flow.Start.Should().Be(SetupStart.Update);
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Confirm);
        flow.RoleAfter(new SetupAnswers()).Should().Be(PcRole.Server);
        flow.UpdateText.Should().Contain("updates it to 1.0.40").And.Contain("MMS Server and the business's data");
    }

    [Test]
    public void A_newer_setup_over_its_own_older_install_updates_it_and_the_same_version_offers_changes()
    {
        new SetupFlow(Machines.InstalledServer with { SetupInstalled = true }, uninstall: false, TinapayanMMSApp.Live).Start
            .Should().Be(SetupStart.Update, "1.0.33 is older than this setup's 1.0.40: an update, its data copied aside, never a repair");
        new SetupFlow(Machines.SetupsServer, uninstall: false, TinapayanMMSApp.Live).Start.Should().Be(SetupStart.Change);
        new SetupFlow(Machines.InstalledServer with { InstalledVersion = "1.0.40" }, uninstall: false, TinapayanMMSApp.Live).Start
            .Should().Be(SetupStart.Update, "the MSI's own version is taken over");
        new SetupFlow(Machines.SetupsServer with { InstalledVersion = "1.0.41" }, uninstall: false, TinapayanMMSApp.Live).Start.Should().Be(SetupStart.Newer);
    }

    [Test]
    public void Setup_run_again_offers_what_it_can_change()
    {
        new SetupFlow(Machines.SetupsWorkstation, uninstall: false, TinapayanMMSApp.Live).ChangeOptions
            .Should().Equal(SetupAction.AddServer, SetupAction.ChangeAddress, SetupAction.Repair, SetupAction.Uninstall);
        new SetupFlow(Machines.SetupsServer, uninstall: false, TinapayanMMSApp.Live).ChangeOptions
            .Should().Equal(SetupAction.RemoveServer, SetupAction.Repair, SetupAction.Uninstall);
        SetupFlow.Describe(SetupAction.RemoveServer).Title.Should().Be("Remove the server role from this computer");
    }

    [Test]
    public void A_workstation_made_the_server_gets_PostgreSQL_with_a_made_password()
    {
        var flow = new SetupFlow(Machines.SetupsWorkstation, uninstall: false, TinapayanMMSApp.Live);
        var answers = new SetupAnswers { Change = SetupAction.AddServer };

        flow.Next(answers).Should().Be(SetupQuestion.Confirm);
        var choices = flow.Choose(answers, new FakeHost());
        choices.PasswordSource.Should().Be(PasswordSource.Generate);
        choices.ServerAddress.Should().Be("https://localhost:5292");
    }

    [Test]
    public void A_workstation_pointed_at_another_server_has_it_checked_first()
    {
        var flow = new SetupFlow(Machines.SetupsWorkstation, uninstall: false, TinapayanMMSApp.Live);
        var answers = new SetupAnswers { Change = SetupAction.ChangeAddress };

        flow.Next(answers).Should().Be(SetupQuestion.Server);
        flow.Choose(answers with { Server = Office with { Address = "https://business-pc:5292" } }, new FakeHost())
            .ServerAddress.Should().Be("https://business-pc:5292");
    }

    [Test]
    public void The_server_PC_given_up_points_its_app_at_the_new_server_and_never_at_itself()
    {
        var flow = new SetupFlow(Machines.SetupsServer with { ServerAddress = "https://localhost:5292" }, uninstall: false, TinapayanMMSApp.Live);
        var answers = new SetupAnswers { Change = SetupAction.RemoveServer };

        flow.Next(answers).Should().Be(SetupQuestion.Server);
        var choices = flow.Choose(answers with { Server = Office }, new FakeHost());
        flow.RoleAfter(answers).Should().Be(PcRole.Workstation);
        choices.ServerAddress.Should().Be("https://office-pc:5292");
        choices.ServerFingerprint.Should().Be("AA:BB:CC");
    }

    [Test]
    public void An_update_keeps_the_address_and_its_fingerprint_and_another_address_keeps_neither()
    {
        var installed = Machines.InstalledWorkstation with { ServerFingerprint = "11:22" };

        new SetupFlow(installed, uninstall: false, TinapayanMMSApp.Live).Choose(new SetupAnswers(), new FakeHost())
            .Should().Match<InstallChoices>(choices => choices.ServerAddress == "https://office-pc:5292" && choices.ServerFingerprint == "11:22");
    }

    [Test]
    public void A_newer_TinapayanMMS_installed_is_left_alone()
    {
        var flow = new SetupFlow(Machines.InstalledServer with { InstalledVersion = "1.0.52" }, uninstall: false, TinapayanMMSApp.Live);

        flow.Start.Should().Be(SetupStart.Newer);
        flow.Next(new SetupAnswers()).Should().BeNull();
        flow.NewerText.Should().Contain("1.0.52 is installed on this computer, newer than this setup's 1.0.40");
    }

    [Test]
    public void A_test_copy_of_the_server_reaches_itself_on_its_own_port()
    {
        new SetupFlow(Machines.Bare, uninstall: false, TinapayanMMSApp.ForTest("Test")).Choose(ServersPc, new FakeHost())
            .ServerAddress.Should().Be("https://localhost:5296");
    }

    [Test]
    public void An_update_that_moves_the_data_into_the_business_database_says_so_and_asks_for_the_postgres_password_where_it_isnt_kept()
    {
        var flow = new SetupFlow(Machines.EarlierServer, uninstall: false, TinapayanMMSApp.Live);

        flow.UpdateText.Should().Contain("tinapayan").And.Contain("tinapayanmms is kept as it is, read-only");
        flow.Needs(new SetupAnswers()).Password.Should().Be(PasswordSource.Ask);
        new SetupFlow(Machines.EarlierServer with { PostgresPasswordKept = true }, uninstall: false, TinapayanMMSApp.Live)
            .Needs(new SetupAnswers()).Password.Should().Be(PasswordSource.Kept);

        var moved = new SetupFlow(Machines.InstalledServer, uninstall: false, TinapayanMMSApp.Live);
        moved.UpdateText.Should().NotContain("read-only");
        moved.Needs(new SetupAnswers()).Password.Should().Be(PasswordSource.None);
    }

    [Test]
    public void MMS_Server_is_put_on_the_business_database_unless_the_business_chose_one_of_its_own()
    {
        InstallChoices For(Machine machine) => new SetupFlow(machine, uninstall: false, TinapayanMMSApp.Live).Choose(ServersPc, new FakeHost());

        For(Machines.Bare).Should().BeEquivalentTo(new { Database = "tinapayan", MoveFrom = "tinapayanmms", MovesData = false });
        For(Machines.EarlierServer).Should().BeEquivalentTo(new { Database = "tinapayan", MoveFrom = "tinapayanmms", MovesData = true });
        For(Machines.InstalledServer).Should().BeEquivalentTo(new { Database = "tinapayan", MoveFrom = "tinapayanmms", MovesData = false });
        For(Machines.InstalledServer with { DatabaseName = "our_stores" }).Should().BeEquivalentTo(new { Database = "our_stores", MoveFrom = (string?)null, MovesData = false });
    }

    [Test]
    public void A_run_for_IT_installs_the_server_PC_with_nothing_given_where_setup_installs_PostgreSQL()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, TinapayanMMSApp.Live);

        flow.Unattended(new UnattendedRequest(false, false, "server", null, null, null), out var answers).Should().BeNull();
        answers.Role.Should().Be(PcRole.Server);
        flow.Next(answers).Should().BeNull();
    }

    [Test]
    public void A_run_for_IT_takes_a_workstations_server_and_fingerprint_and_stops_without_them()
    {
        var flow = new SetupFlow(Machines.Bare, uninstall: false, TinapayanMMSApp.Live);

        flow.Unattended(new UnattendedRequest(false, false, "workstation", null, null, null), out _)
            .Should().Contain("A workstation needs MMS Server's address");
        flow.Unattended(new UnattendedRequest(false, false, "workstation", "office-pc", "AA:BB", null), out var answers).Should().BeNull();
        var choices = flow.Choose(answers, new FakeHost());
        choices.ServerAddress.Should().Be("https://office-pc:5292");
        choices.ServerFingerprint.Should().Be("AA:BB");
        flow.Unattended(new UnattendedRequest(false, false, "cashier", null, null, null), out _).Should().Contain("is not a role");
    }

    [Test]
    public void A_run_for_IT_on_someone_elses_PostgreSQL_needs_its_password_given()
    {
        var flow = new SetupFlow(Machines.WithPostgres, uninstall: false, TinapayanMMSApp.Live);

        flow.Unattended(new UnattendedRequest(false, false, "server", null, null, null), out _).Should().Contain("--postgres-password");
        flow.Unattended(new UnattendedRequest(false, false, "server", null, null, "se\"cret"), out _).Should().Contain("double quote");
        flow.Unattended(new UnattendedRequest(false, false, "server", null, null, "secret"), out var answers).Should().BeNull();
        answers.PostgresPassword.Should().Be("secret");
    }

    [Test]
    public void A_run_for_IT_updates_asking_nothing_and_a_role_given_to_an_installed_setup_changes_it()
    {
        new SetupFlow(Machines.InstalledServer, uninstall: false, TinapayanMMSApp.Live).Unattended(new UnattendedRequest(false, false, null, null, null, null), out var update)
            .Should().BeNull();
        new SetupFlow(Machines.InstalledServer, uninstall: false, TinapayanMMSApp.Live).Action(update).Should().Be(SetupAction.Update);

        var installed = new SetupFlow(Machines.SetupsWorkstation, uninstall: false, TinapayanMMSApp.Live);
        installed.Unattended(new UnattendedRequest(false, false, "server", null, null, null), out var addServer).Should().BeNull();
        installed.Action(addServer).Should().Be(SetupAction.AddServer);
        installed.Unattended(new UnattendedRequest(false, true, null, null, null, null), out var repair).Should().BeNull();
        installed.Action(repair).Should().Be(SetupAction.Repair);
    }

    [Test]
    public void A_run_for_IT_uninstalls_needing_nothing()
    {
        var flow = new SetupFlow(Machines.SetupsServer, uninstall: true, TinapayanMMSApp.Live);

        flow.Unattended(new UnattendedRequest(true, false, null, null, null, null), out var answers).Should().BeNull();
        flow.Action(answers).Should().Be(SetupAction.Uninstall);
    }
}

/// <summary>The PCs setup's tests start from.</summary>
internal static class Machines
{
    public static Machine Bare { get; } = new() { SetupVersion = "1.0.40", ComputerName = "BUSINESS-PC" };

    public static Machine WithPostgres { get; } = Bare with
    {
        DotNetRuntime = true,
        AspNetCoreRuntime = true,
        WebView2 = true,
        PostgresFolder = @"C:\Program Files\PostgreSQL\19",
        PostgresPort = 5432,
    };

    public static Machine InstalledWorkstation { get; } = Bare with
    {
        DotNetRuntime = true,
        WebView2 = true,
        InstalledVersion = "1.0.33",
        ServerAddress = "https://office-pc:5292",
    };

    public static Machine InstalledServer { get; } = WithPostgres with
    {
        InstalledVersion = "1.0.33",
        HasServer = true,
        ServerConfigured = true,
        DatabaseName = "tinapayan",
        ServerAddress = "https://localhost:5292",
    };

    /// <summary>The server's PC from before the business's apps shared a database: its data is in the one MMS had to itself.</summary>
    public static Machine EarlierServer { get; } = InstalledServer with { DatabaseName = "tinapayanmms" };

    /// <summary>The server's PC as this setup's own version installed it: setup run there again offers changes.</summary>
    public static Machine SetupsServer { get; } = InstalledServer with { SetupInstalled = true, InstalledVersion = Bare.SetupVersion };

    /// <summary>A workstation as this setup's own version installed it.</summary>
    public static Machine SetupsWorkstation { get; } = InstalledWorkstation with { SetupInstalled = true, InstalledVersion = Bare.SetupVersion };
}

/// <summary>This PC as setup asks it: the ports something listens on.</summary>
internal sealed class FakeHost : ISetupHost
{
    public IReadOnlyCollection<int> Taken { get; init; } = [];

    public bool IsPortFree(int port) => !Taken.Contains(port);

}
