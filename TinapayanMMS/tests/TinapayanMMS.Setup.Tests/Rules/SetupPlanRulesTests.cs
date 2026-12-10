using AwesomeAssertions;
using TinapayanMMS.Setup.Core;

namespace TinapayanMMS.Setup.Tests.Rules;

/// <summary>
/// SetupPlanRules: what a PC lacks for its role, when the postgres password is asked, made or kept (docs/adr/0029's
/// table, a test a row), and the bundle's variables the MSI's properties come from.
/// </summary>
public class SetupPlanRulesTests
{
    private static readonly Machine Bare = new() { SetupVersion = "1.0.40", ComputerName = "OFFICE-PC" };

    private static readonly Machine WithPostgres = Bare with
    {
        DotNetRuntime = true,
        AspNetCoreRuntime = true,
        WebView2 = true,
        PostgresFolder = @"C:\Program Files\PostgreSQL\19",
        PostgresRegisteredPort = 5432,
    };

    [Test]
    public void A_workstation_is_never_asked_and_gets_no_server_prerequisites()
    {
        var needs = SetupPlanRules.Needs(Bare, PcRole.Workstation);

        needs.Password.Should().Be(PasswordSource.None);
        needs.Prerequisites.Should().Equal(SetupPackages.WebView2, SetupPackages.DotNetRuntime);
    }

    [Test]
    public void A_server_without_PostgreSQL_gets_it_with_a_made_password_and_nothing_asked()
    {
        var needs = SetupPlanRules.Needs(Bare, PcRole.Server);

        needs.Password.Should().Be(PasswordSource.Generate);
        needs.AsksPassword.Should().BeFalse();
        needs.SetupServerAgain.Should().BeFalse();
        needs.Prerequisites.Should().Equal(SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.AspNetCoreRuntime, SetupPackages.PostgreSql);
    }

    [Test]
    public void A_server_set_up_already_is_never_asked()
    {
        var needs = SetupPlanRules.Needs(WithPostgres with { ServerConfigured = true }, PcRole.Server);

        needs.Password.Should().Be(PasswordSource.None);
        needs.Prerequisites.Should().BeEmpty();
    }

    [Test]
    public void A_server_whose_password_setup_kept_is_never_asked()
    {
        SetupPlanRules.Needs(WithPostgres with { PostgresPasswordKept = true }, PcRole.Server).Password.Should().Be(PasswordSource.Kept);
    }

    [Test]
    public void A_server_whose_PostgreSQL_someone_else_installed_is_asked_once()
    {
        var needs = SetupPlanRules.Needs(WithPostgres, PcRole.Server);

        needs.Password.Should().Be(PasswordSource.Ask);
        needs.AsksPassword.Should().BeTrue();
    }

    [Test]
    public void A_server_set_up_once_whose_PostgreSQL_is_gone_gets_it_again_and_is_set_up_again()
    {
        var needs = SetupPlanRules.Needs(Bare with { ServerConfigured = true, PostgresPasswordKept = true }, PcRole.Server);

        needs.PostgreSql.Should().BeTrue();
        needs.Password.Should().Be(PasswordSource.Kept);
        needs.SetupServerAgain.Should().BeTrue();
    }

    [Test]
    public void A_server_whose_PostgreSQL_left_its_data_is_asked_the_old_password()
    {
        SetupPlanRules.Needs(Bare with { PostgresDataLeft = true }, PcRole.Server).Password.Should().Be(PasswordSource.AskUnchecked);
    }

    [Test]
    public void A_first_server_install_passes_the_made_password_to_PostgreSQLs_install_only()
    {
        var variables = Variables(Bare, new SetupChoices { Action = SetupAction.Install, Role = PcRole.Server, PostgresPassword = "Made", PostgresPort = 5433 });

        variables[SetupPlanRules.RoleVariable].Should().Be("Server");
        variables[SetupPlanRules.ServerAddressVariable].Should().Be(ServerAddressRules.OnThisPc);
        variables[SetupPlanRules.PostgresInstallPasswordVariable].Should().Be("Made");
        variables[SetupPlanRules.PostgresPasswordVariable].Should().BeEmpty();
        variables[SetupPlanRules.PostgresPortVariable].Should().Be("5433");
        variables[SetupPlanRules.ServerSetupVariable].Should().BeEmpty();
    }

    [Test]
    public void A_typed_password_goes_to_the_MSI_with_the_port_it_answered_on()
    {
        var variables = Variables(WithPostgres, new SetupChoices { Action = SetupAction.Install, Role = PcRole.Server, PostgresPassword = "Typed", PostgresPort = 5432 });

        variables[SetupPlanRules.PostgresPasswordVariable].Should().Be("Typed");
        variables[SetupPlanRules.PostgresInstallPasswordVariable].Should().BeEmpty();
        variables[SetupPlanRules.PostgresPortVariable].Should().Be("5432");
    }

    [Test]
    public void Passwords_are_secret_variables()
    {
        var secret = SetupPlanRules.Variables(Bare, new SetupChoices { Action = SetupAction.Install, Role = PcRole.Server })
            .Where(variable => variable.Secret).Select(variable => variable.Name);

        secret.Should().BeEquivalentTo(SetupPlanRules.PostgresPasswordVariable, SetupPlanRules.PostgresInstallPasswordVariable, SetupPlanRules.RolePasswordVariable);
    }

    [Test]
    public void An_update_leaves_the_address_and_fingerprint_to_the_MSI_which_keeps_them()
    {
        var installed = WithPostgres with { InstalledVersion = "1.0.33", ServerAddress = "https://office-pc:5292" };

        var variables = Variables(installed, new SetupChoices { Action = SetupAction.Update });

        variables[SetupPlanRules.RoleVariable].Should().Be("Workstation");
        variables[SetupPlanRules.ServerAddressVariable].Should().BeEmpty();
        variables[SetupPlanRules.ServerFingerprintVariable].Should().BeEmpty();
        variables[SetupPlanRules.RolePasswordVariable].Should().BeEmpty();
    }

    [Test]
    public void A_server_reinstalling_PostgreSQL_on_an_update_is_set_up_again_with_the_kept_password()
    {
        var installed = Bare with { InstalledVersion = "1.0.33", HasServer = true, ServerConfigured = true, PostgresPasswordKept = true };

        var variables = Variables(installed, new SetupChoices { Action = SetupAction.Update, PostgresPort = 5432 });

        variables[SetupPlanRules.ServerSetupVariable].Should().Be("1");
        variables[SetupPlanRules.PostgresInstallPasswordVariable].Should().BeEmpty();
    }

    [Test]
    public void Only_an_install_an_update_or_adding_the_server_installs_prerequisites()
    {
        var needs = SetupPlanRules.Needs(Bare, PcRole.Server);

        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.AddServer, SetupPackages.PostgreSql).Should().BeTrue();
        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.Repair, SetupPackages.DotNetRuntime).Should().BeFalse();
        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.Uninstall, SetupPackages.WebView2).Should().BeFalse();
        SetupPlanRules.InstallsPrerequisite(SetupPlanRules.Needs(WithPostgres, PcRole.Server), SetupAction.Install, SetupPackages.PostgreSql).Should().BeFalse();
    }

    private static Dictionary<string, string> Variables(Machine machine, SetupChoices choices) =>
        SetupPlanRules.Variables(machine, choices).ToDictionary(variable => variable.Name, variable => variable.Value);
}
