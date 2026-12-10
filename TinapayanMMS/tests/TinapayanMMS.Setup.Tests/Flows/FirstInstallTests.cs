using AwesomeAssertions;
using TinapayanMMS.Setup.Core;

namespace TinapayanMMS.Setup.Tests.Flows;

/// <summary>A first install, page by page, as a person goes through setup's window (docs/adr/0029).</summary>
public class FirstInstallTests
{
    [Test]
    public async Task A_workstation_finds_the_shops_server_and_installs_the_app_trusting_its_certificate()
    {
        var pc = new FakePc { Servers = { FakePc.Server("STORE-PC") } };
        var burn = new FakeBurn();
        using var state = pc.NewState(burn);

        state.Detected(Machines.Bare, uninstall: false);
        state.Page.Should().Be(SetupPage.Welcome);
        await state.NextAsync();
        state.IsWorkstationRole = true;
        await state.NextAsync();

        state.Page.Should().Be(SetupPage.Server);
        state.TypedAddress.Should().Be("https://store-pc:5292");
        state.CheckedServer!.Fingerprint.Should().Be("12:34");
        state.TrustCertificate.Should().BeTrue();
        await state.NextAsync();

        state.Page.Should().Be(SetupPage.Ready);
        state.ReadyItems.Should().Contain(new ReadyItem("Microsoft Edge WebView2 Runtime", "In this setup, 2 MB"))
            .And.Contain(new ReadyItem(".NET Runtime 11", "Downloads 32 MB"))
            .And.NotContain(item => item.Name.StartsWith("PostgreSQL", StringComparison.Ordinal));
        state.NextText.Should().Be("Install");
        state.StartsInstall.Should().BeTrue();
        await state.NextAsync();

        burn.Plans.Should().Equal(BurnAction.Install);
        burn[SetupPlanRules.RoleVariable].Should().Be("Workstation");
        burn[SetupPlanRules.ServerAddressVariable].Should().Be("https://store-pc:5292");
        burn[SetupPlanRules.ServerFingerprintVariable].Should().Be("12:34");
        state.Page.Should().Be(SetupPage.Progress);
        state.Planned!.Installs(SetupPackages.AspNetCoreRuntime).Should().BeFalse();
        state.Planned.ServerFeature.Should().BeFalse();

        state.PlanFinished(0);
        burn.Applies.Should().Be(1);
        state.Executing(SetupPackages.TinapayanMMS, removing: false);
        state.ProgressText.Should().Be("Installing TinapayanMMS 1.0.40…");
        state.Finished(0, restartNeeded: false);

        state.Page.Should().Be(SetupPage.Done);
        state.AddressForOthers.Should().BeNull();
        state.Close();
        pc.AppsOpened.Should().Be(1);
        burn.ClosedWith.Should().Be(0);
    }

    [Test]
    public async Task A_typed_address_is_checked_first_and_taken_unanswered_only_when_asked()
    {
        var pc = new FakePc();
        var burn = new FakeBurn();
        using var state = await AtServerPageAsync(pc, burn);

        state.TypedAddress = "store-pc";
        await state.NextAsync();

        state.Page.Should().Be(SetupPage.Server);
        state.ServerProblem.Should().Contain("No MMS Server answered");
        state.CanGoNext.Should().BeFalse();
        state.InstallAnyway = true;
        await state.NextAsync();
        await state.NextAsync();

        burn[SetupPlanRules.ServerAddressVariable].Should().Be("https://store-pc:5292");
        burn[SetupPlanRules.ServerFingerprintVariable].Should().BeEmpty();
    }

    [Test]
    public async Task A_certificate_left_unticked_isnt_trusted_from_the_start()
    {
        var pc = new FakePc { Servers = { FakePc.Server("STORE-PC") } };
        var burn = new FakeBurn();
        using var state = await AtServerPageAsync(pc, burn);

        state.TrustCertificate = false;
        await state.NextAsync();
        await state.NextAsync();

        burn[SetupPlanRules.ServerFingerprintVariable].Should().BeEmpty();
    }

    [Test]
    public async Task A_server_of_another_version_is_noted()
    {
        var pc = new FakePc { Servers = { FakePc.Server("STORE-PC", version: "1.0.38") } };
        using var state = await AtServerPageAsync(pc, new FakeBurn());

        state.VersionNote.Should().Contain("update the server's PC to 1.0.40");
    }

    [Test]
    public async Task The_server_PC_without_PostgreSQL_is_asked_nothing_and_shown_the_password_made()
    {
        var pc = new FakePc();
        var burn = new FakeBurn();
        using var state = pc.NewState(burn);
        state.Detected(Machines.Bare, uninstall: false);
        await state.NextAsync();
        state.IsServerRole = true;

        state.Flow.Should().Equal(SetupPage.Welcome, SetupPage.Role, SetupPage.Ready, SetupPage.Progress, SetupPage.Done);
        await state.NextAsync();
        state.ReadyItems.Should().Contain(new ReadyItem("PostgreSQL 19 and pgAdmin", "Downloads 110 MB"))
            .And.Contain(item => item.Name == "The postgres password");
        await state.NextAsync();

        var made = burn.Variables[SetupPlanRules.PostgresInstallPasswordVariable];
        made.Secret.Should().BeTrue();
        made.Value.Should().HaveLength(32);
        burn[SetupPlanRules.PostgresPasswordVariable].Should().BeEmpty();
        burn[SetupPlanRules.PostgresPortVariable].Should().Be("5432");
        burn[SetupPlanRules.ServerAddressVariable].Should().Be(ServerAddressRules.OnThisPc);
        state.Planned!.Installs(SetupPackages.PostgreSql).Should().BeTrue();
        state.Planned.ServerFeature.Should().BeTrue();

        state.PlanFinished(0);
        state.Finished(0, restartNeeded: false);
        state.GeneratedPostgresPassword.Should().Be(made.Value);
        state.AddressForOthers.Should().Be("https://office-pc:5292");
        state.FingerprintForOthers.Should().Be("AA:BB");
        state.KeptPasswordNote.Should().Contain(@"%ProgramData%\TinapayanMMS\Postgres\pgpass.conf");
        state.PublicNetwork.Should().BeFalse();
    }

    [Test]
    public async Task PostgreSQL_gets_the_next_port_when_5432_is_taken()
    {
        var pc = new FakePc { TakenPorts = { 5432 } };
        var burn = new FakeBurn();
        using var state = pc.NewState(burn);
        state.Detected(Machines.Bare, uninstall: false);
        await state.NextAsync();
        state.IsServerRole = true;
        IReadOnlyList<ReadyItem> shown = [];
        state.PropertyChanged += (_, _) => shown = state.ReadyItems;
        await state.NextAsync();

        shown.Should().Contain(item => item.Detail == "PostgreSQL gets port 5433: something on this PC has 5432 already.",
            "the window reads the page's items when it's told the page changed");
        await state.NextAsync();
        burn[SetupPlanRules.PostgresPortVariable].Should().Be("5433");
    }

    [Test]
    public async Task The_server_PC_with_someone_elses_PostgreSQL_is_asked_its_password_once_and_it_is_checked()
    {
        var pc = new FakePc { Postgres = ("right", 5433) };
        var burn = new FakeBurn();
        using var state = pc.NewState(burn);
        state.Detected(Machines.WithPostgres, uninstall: false);
        await state.NextAsync();
        state.IsServerRole = true;
        await state.NextAsync();

        state.Page.Should().Be(SetupPage.Postgres);
        state.CanGoNext.Should().BeFalse();
        state.SetPostgresPassword("wrong");
        await state.NextAsync();
        state.Page.Should().Be(SetupPage.Postgres);
        state.PostgresProblem.Should().Contain("refused");

        state.SetPostgresPassword("right");
        await state.NextAsync();
        state.Page.Should().Be(SetupPage.Ready);
        await state.NextAsync();

        burn[SetupPlanRules.PostgresPasswordVariable].Should().Be("right");
        burn[SetupPlanRules.PostgresPortVariable].Should().Be("5433");
        burn[SetupPlanRules.PostgresInstallPasswordVariable].Should().BeEmpty();
    }

    [Test]
    public async Task Another_server_on_the_network_is_noted_when_this_PC_is_to_be_the_server()
    {
        var pc = new FakePc { Servers = { FakePc.Server("STORE-PC") } };
        using var state = pc.NewState(new FakeBurn());
        state.Detected(Machines.Bare, uninstall: false);
        await state.NextAsync();

        state.IsServerRole = true;

        state.OtherServerNote.Should().Contain("STORE-PC");
        state.IsWorkstationRole = true;
        state.OtherServerNote.Should().BeNull();
    }

    [Test]
    public async Task The_steps_say_where_setup_is()
    {
        var pc = new FakePc { Servers = { FakePc.Server("STORE-PC") } };
        using var state = await AtServerPageAsync(pc, new FakeBurn());
        await state.NextAsync();

        state.Steps.Select(step => step.Name).Should().Equal("Welcome", "This PC", "MMS Server", "Ready", "Installing", "Done");
        state.Steps.Single(step => step.Current).Name.Should().Be("Ready");
        state.Steps.Count(step => step.Passed).Should().Be(3);
    }

    [Test]
    public async Task Cancel_before_installing_ends_setup_with_nothing_changed()
    {
        var burn = new FakeBurn();
        using var state = await AtServerPageAsync(new FakePc(), burn);

        state.Cancel();

        burn.ClosedWith.Should().Be(ExitCodes.Cancelled);
        burn.Plans.Should().BeEmpty();
    }

    [Test]
    public async Task Cancel_while_installing_stops_Burn_and_says_what_stays()
    {
        var pc = new FakePc { Servers = { FakePc.Server("STORE-PC") } };
        var burn = new FakeBurn();
        using var state = await AtServerPageAsync(pc, burn);
        await state.NextAsync();
        await state.NextAsync();

        state.Cancel();
        state.CancelRequested.Should().BeTrue();
        state.Finished(unchecked((int)0x80070642), restartNeeded: false);

        state.Page.Should().Be(SetupPage.Failed);
        state.FailureText.Should().Contain("Setup was stopped");
        state.Close();
        burn.ClosedWith.Should().Be(ExitCodes.Cancelled);
        pc.AppsOpened.Should().Be(0);
    }

    [Test]
    public async Task A_failed_package_is_named_on_the_failed_page()
    {
        var burn = new FakeBurn();
        using var state = new FakePc().NewState(burn);
        state.Detected(Machines.Bare, uninstall: false);
        await state.NextAsync();
        state.IsServerRole = true;
        await state.NextAsync();
        await state.NextAsync();

        state.ErrorReported(SetupPackages.PostgreSql, "Exit code 1.");
        state.Finished(unchecked((int)0x80004005), restartNeeded: false);

        state.Page.Should().Be(SetupPage.Failed);
        state.FailureText.Should().StartWith("PostgreSQL 19 couldn't be installed. Exit code 1.");
        state.Close();
        burn.ClosedWith.Should().Be(unchecked((int)0x80004005));
    }

    private static async Task<SetupState> AtServerPageAsync(FakePc pc, FakeBurn burn)
    {
        var state = pc.NewState(burn);
        state.Detected(Machines.Bare, uninstall: false);
        await state.NextAsync();
        state.IsWorkstationRole = true;
        await state.NextAsync();
        state.Page.Should().Be(SetupPage.Server);
        return state;
    }
}
