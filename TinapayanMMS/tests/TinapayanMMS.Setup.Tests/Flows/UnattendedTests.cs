using AwesomeAssertions;
using TinapayanMMS.Setup.Core;

namespace TinapayanMMS.Setup.Tests.Flows;

/// <summary>Setup run with nobody to ask (/quiet, /passive): what it's given, or what it refuses for lack of it.</summary>
public class UnattendedTests
{
    [Test]
    public void A_server_install_needs_nothing_given_when_setup_installs_PostgreSQL()
    {
        var burn = new FakeBurn();
        using var state = new FakePc().NewState(burn);

        var refused = state.RunUnattended(Machines.Bare, new UnattendedRequest(BurnAction.Install, "server", null, null, null));

        refused.Should().BeNull();
        burn.Plans.Should().Equal(BurnAction.Install);
        burn[SetupPlanRules.RoleVariable].Should().Be("Server");
        burn[SetupPlanRules.PostgresInstallPasswordVariable].Should().HaveLength(32);
    }

    [Test]
    public void A_workstation_install_takes_the_address_and_fingerprint_given()
    {
        var burn = new FakeBurn();
        using var state = new FakePc().NewState(burn);

        var refused = state.RunUnattended(Machines.Bare, new UnattendedRequest(BurnAction.Install, null, "office-pc", "12:34", null));

        refused.Should().BeNull();
        burn[SetupPlanRules.RoleVariable].Should().Be("Workstation");
        burn[SetupPlanRules.ServerAddressVariable].Should().Be("https://office-pc:5292");
        burn[SetupPlanRules.ServerFingerprintVariable].Should().Be("12:34");
    }

    [Test]
    [Arguments(null, null, "*give ServerAddress=*")]
    [Arguments("Chef", null, "Role=Chef isn't a role*")]
    [Arguments(null, "http://office-pc", "ServerAddress=http://office-pc: *https://, never http://*")]
    public void What_a_workstation_lacks_stops_it_before_anything_changes(string? role, string? address, string why)
    {
        var burn = new FakeBurn();
        using var state = new FakePc().NewState(burn);

        var refused = state.RunUnattended(Machines.Bare, new UnattendedRequest(BurnAction.Install, role, address, null, null));

        refused.Should().Match(why);
        state.Page.Should().Be(SetupPage.Failed);
        burn.Plans.Should().BeEmpty();
        burn.Logged.Should().Contain(line => line.Contains(refused!, StringComparison.Ordinal));
    }

    [Test]
    public void Someone_elses_PostgreSQL_needs_its_password_given()
    {
        var burn = new FakeBurn();
        using var state = new FakePc().NewState(burn);

        var refused = state.RunUnattended(Machines.WithPostgres, new UnattendedRequest(BurnAction.Install, "Server", null, null, null));
        refused.Should().Contain("PostgresPassword=");

        using var given = new FakePc().NewState(burn);
        given.RunUnattended(Machines.WithPostgres, new UnattendedRequest(BurnAction.Install, "Server", null, null, "secret")).Should().BeNull();
        burn[SetupPlanRules.PostgresPasswordVariable].Should().Be("secret");
    }

    [Test]
    public void An_update_keeps_the_role_and_asks_nothing()
    {
        var burn = new FakeBurn();
        using var state = new FakePc().NewState(burn);

        state.RunUnattended(Machines.ServerAt33, new UnattendedRequest(BurnAction.Install, null, null, null, null)).Should().BeNull();

        burn.Plans.Should().Equal(BurnAction.Install);
        burn[SetupPlanRules.RoleVariable].Should().Be("Server");
    }

    [Test]
    public void A_role_given_to_an_installed_setup_changes_the_PCs_role()
    {
        var burn = new FakeBurn();
        using var state = new FakePc().NewState(burn);

        state.RunUnattended(Machines.WorkstationAt40, new UnattendedRequest(BurnAction.Modify, "Server", null, null, null)).Should().BeNull();

        state.Action.Should().Be(SetupAction.AddServer);
        burn.Plans.Should().Equal(BurnAction.Repair);
    }

    [Test]
    public void An_uninstall_needs_nothing()
    {
        var burn = new FakeBurn();
        using var state = new FakePc().NewState(burn);

        state.RunUnattended(Machines.WorkstationAt40, new UnattendedRequest(BurnAction.Uninstall, null, null, null, null)).Should().BeNull();

        burn.Plans.Should().Equal(BurnAction.Uninstall);
    }
}
