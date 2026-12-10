using AwesomeAssertions;
using TinapayanMMS.Setup.Core;

namespace TinapayanMMS.Setup.Tests.Flows;

/// <summary>Setup on a PC with TinapayanMMS already: an update, the Change page, an uninstall, and a newer version.</summary>
public class InstalledPcTests
{
    [Test]
    public async Task An_update_of_the_server_PC_asks_nothing_and_keeps_its_role()
    {
        var burn = new FakeBurn();
        using var state = new FakePc().NewState(burn);

        state.Detected(Machines.ServerAt33, uninstall: false);

        state.Page.Should().Be(SetupPage.Update);
        state.Flow.Should().Equal(SetupPage.Update, SetupPage.Progress, SetupPage.Done);
        state.UpdateText.Should().Contain("1.0.33").And.Contain("1.0.40").And.Contain("MMS Server");
        state.NextText.Should().Be("Update");
        await state.NextAsync();

        burn.Plans.Should().Equal(BurnAction.Install);
        burn[SetupPlanRules.RoleVariable].Should().Be("Server");
        burn[SetupPlanRules.PostgresPasswordVariable].Should().BeEmpty();
        burn[SetupPlanRules.ServerAddressVariable].Should().BeEmpty();
        state.Planned!.ServerFeature.Should().BeTrue();
    }

    [Test]
    public void Setup_run_again_on_a_workstation_offers_what_it_can_change()
    {
        using var state = new FakePc().NewState(new FakeBurn());

        state.Detected(Machines.WorkstationAt40, uninstall: false);

        state.Page.Should().Be(SetupPage.Change);
        state.RoleNowText.Should().Contain("https://office-pc:5292");
        state.ChangeOptions.Should().Equal(SetupAction.AddServer, SetupAction.ChangeAddress, SetupAction.Repair, SetupAction.Uninstall);
        state.CanGoNext.Should().BeFalse();
    }

    [Test]
    public async Task A_workstation_made_the_server_gets_PostgreSQL_with_a_made_password()
    {
        var burn = new FakeBurn();
        using var state = new FakePc().NewState(burn);
        state.Detected(Machines.WorkstationAt40, uninstall: false);

        state.ChangeChoice = SetupAction.AddServer;
        state.Flow.Should().Equal(SetupPage.Change, SetupPage.Ready, SetupPage.Progress, SetupPage.Done);
        await state.NextAsync();
        state.NextText.Should().Be("Change");
        await state.NextAsync();

        burn.Plans.Should().Equal(BurnAction.Repair);
        burn[SetupPlanRules.RoleVariable].Should().Be("Server");
        burn[SetupPlanRules.ServerAddressVariable].Should().Be(ServerAddressRules.OnThisPc);
        burn[SetupPlanRules.PostgresInstallPasswordVariable].Should().HaveLength(32);
        state.Planned!.Installs(SetupPackages.PostgreSql).Should().BeTrue();
        state.Planned.ServerFeature.Should().BeTrue();
    }

    [Test]
    public async Task A_workstation_pointed_at_another_server_has_it_checked_first()
    {
        var pc = new FakePc { Servers = { FakePc.Server("NEW-PC", fingerprint: "56:78") } };
        var burn = new FakeBurn();
        using var state = pc.NewState(burn);
        state.Detected(Machines.WorkstationAt40, uninstall: false);

        state.ChangeChoice = SetupAction.ChangeAddress;
        await state.NextAsync();
        state.Page.Should().Be(SetupPage.Server);
        state.TypedAddress.Should().Be("https://new-pc:5292");
        await state.NextAsync();
        await state.NextAsync();

        burn.Plans.Should().Equal(BurnAction.Repair);
        burn[SetupPlanRules.ServerAddressVariable].Should().Be("https://new-pc:5292");
        burn[SetupPlanRules.ServerFingerprintVariable].Should().Be("56:78");
        state.Planned!.ServerFeature.Should().BeFalse();
        state.Planned.Installs(SetupPackages.DotNetRuntime).Should().BeFalse();
    }

    [Test]
    public async Task The_server_PC_given_up_points_its_app_at_the_new_server_and_never_at_itself()
    {
        var pc = new FakePc { Servers = { FakePc.Server("OFFICE-PC") } };
        var burn = new FakeBurn();
        using var state = pc.NewState(burn);
        state.Detected(Machines.ServerAt33 with { InstalledVersion = "1.0.40", SetupInstalled = true }, uninstall: false);

        state.ChangeOptions.Should().Equal(SetupAction.RemoveServer, SetupAction.Repair, SetupAction.Uninstall);
        state.ChangeChoice = SetupAction.RemoveServer;
        await state.NextAsync();

        state.Page.Should().Be(SetupPage.Server);
        state.TypedAddress.Should().BeEmpty();
        state.TypedAddress = "https://new-pc:5292";
        state.InstallAnyway = true;
        await state.NextAsync();
        await state.NextAsync();
        await state.NextAsync();

        burn.Plans.Should().Equal(BurnAction.Repair);
        burn[SetupPlanRules.RoleVariable].Should().Be("Workstation");
        state.Planned!.ServerFeature.Should().BeFalse();
    }

    [Test]
    public async Task Uninstalling_leaves_the_shops_data_and_opens_nothing()
    {
        var pc = new FakePc();
        var burn = new FakeBurn();
        using var state = pc.NewState(burn);

        state.Detected(Machines.WorkstationAt40, uninstall: true);
        state.Page.Should().Be(SetupPage.Uninstall);
        state.NextText.Should().Be("Uninstall");
        await state.NextAsync();
        burn.Plans.Should().Equal(BurnAction.Uninstall);
        state.Planned!.ServerFeature.Should().BeNull();
        state.Planned.Installs(SetupPackages.WebView2).Should().BeFalse();

        state.PlanFinished(0);
        state.Executing(SetupPackages.TinapayanMMS, removing: true);
        state.ProgressText.Should().Be("Removing TinapayanMMS…");
        state.Finished(0, restartNeeded: false);
        state.DoneText.Should().Contain("PostgreSQL, .NET and the shop's data are still here");
        state.CanOpenApp.Should().BeFalse();
        state.Close();
        pc.AppsOpened.Should().Be(0);
        burn.ClosedWith.Should().Be(0);
    }

    [Test]
    public async Task A_newer_TinapayanMMS_installed_is_left_alone()
    {
        var burn = new FakeBurn();
        using var state = new FakePc().NewState(burn);

        state.Detected(Machines.Ready with { InstalledVersion = "1.0.50" }, uninstall: false);

        state.Page.Should().Be(SetupPage.Newer);
        state.NewerText.Should().Contain("1.0.50").And.Contain("1.0.40");
        state.NextText.Should().Be("Close");
        await state.NextAsync();
        burn.Plans.Should().BeEmpty();
        burn.ClosedWith.Should().Be(ExitCodes.Cancelled);
    }

    [Test]
    public void A_restart_Burn_asks_for_is_said_and_returned()
    {
        var burn = new FakeBurn();
        using var state = new FakePc().NewState(burn);
        state.Detected(Machines.ServerAt33, uninstall: false);
        _ = state.NextAsync();

        state.Finished(0, restartNeeded: true);

        state.DoneText.Should().EndWith("Restart this PC to finish.");
        state.CanOpenApp.Should().BeFalse();
        state.Close();
        burn.ClosedWith.Should().Be(ExitCodes.RestartNeeded);
    }
}
