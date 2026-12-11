using System.Text;
using AwesomeAssertions;
using TinapayanRMS.Setup.Core;
using TinapayanRMS.Setup.Core.Payloads;
using TinapayanRMS.Setup.Core.Transactions;
using TinapayanRMS.Setup.Core.Windows;

namespace TinapayanRMS.Setup.Tests.Flows;

/// <summary>
/// StepFactory: a plan's steps made with the install's names (docs/adr/0023), so a test copy never touches the shop's; the
/// steps on the database run as the app's role only where the user installing has its password.
/// </summary>
public class StepFactoryTests : IDisposable
{
    private const string UserPassFile = @"C:\Users\someone\AppData\Roaming\postgresql\pgpass.conf";

    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayanrms-factory-tests", Guid.NewGuid().ToString("N"));

    private PayloadReader Payload()
    {
        var app = Path.Combine(root, "app");
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, "TinapayanRMS.Maui.exe"), "the app");
        File.WriteAllBytes(Path.Combine(root, "stub.exe"), [0x4D, 0x5A]);
        var setup = Path.Combine(root, "setup.exe");
        Core.Payloads.Payload.Write(Path.Combine(root, "stub.exe"), [(Core.Payloads.Payload.App, app)], "1.0.200", setup);
        return Core.Payloads.Payload.Open(setup);
    }

    private static InstallPlan Plan(Machine machine, SetupAnswers answers, InstallIdentity identity, bool uninstall = false)
    {
        var flow = new SetupFlow(machine, uninstall, identity);
        return InstallPlanRules.For(machine, flow.Action(answers), flow.Choose(answers, new FakeHost()), identity);
    }

    private static IReadOnlyList<ITransactionStep> Build(InstallPlan plan, Machine machine, InstallIdentity identity, PayloadReader payload) =>
        StepFactory.Build(new StepInputs(plan, machine, identity, payload, @"C:\setup.exe", UserPassFile));

    [Test]
    public void A_first_install_with_the_Recipe_API_is_made_of_the_steps_that_do_it_in_their_order()
    {
        using var payload = Payload();
        var machine = Machines.WithPostgres with { SetupVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers { Database = "tinapayanrms", RecipeApi = true, PostgresPassword = "typed", PostgresPasswordChecked = true }, InstallIdentity.Shop);

        var steps = Build(plan, machine, InstallIdentity.Shop, payload);

        steps.Select(step => step.GetType().Name).Should().Equal(
            nameof(CacheSetupStep), nameof(StageFilesStep), nameof(ServiceStep), nameof(KeepPostgresPasswordStep), nameof(SetUpDatabaseStep),
            nameof(SetUpRecipeApiStep), nameof(AsAppRoleStep), nameof(AsAppRoleStep), nameof(SwapFolderStep), nameof(WriteFileStep), nameof(WriteFileStep),
            nameof(RegistryKeyStep), nameof(ShortcutStep), nameof(ShortcutStep), nameof(RegistryKeyStep), nameof(FirewallRulesStep),
            nameof(StartServiceStep), nameof(CheckRecipeApiStep));
        steps.OfType<AsAppRoleStep>().Select(step => step.Step.GetType().Name).Should().Equal(nameof(CopyDatabaseStep), nameof(UpdateDatabaseStep));
    }

    [Test]
    public void An_update_over_the_MSI_without_the_Recipe_API_takes_its_place_and_sets_PostgreSQL_up_for_nobody_again()
    {
        using var payload = Payload();
        var machine = Machines.Installed with { SetupVersion = "1.0.200", MsiProductCode = "{6B88DB2A-D877-4F5E-86BE-23616934330F}" };
        var plan = Plan(machine, new SetupAnswers(), InstallIdentity.Shop);

        var steps = Build(plan, machine, InstallIdentity.Shop, payload);

        steps.Select(step => step.GetType().Name).Should().Equal(
            nameof(CacheSetupStep), nameof(StageFilesStep), nameof(RemoveMsiStep), nameof(AsAppRoleStep), nameof(AsAppRoleStep), nameof(SwapFolderStep),
            nameof(WriteFileStep), nameof(RegistryKeyStep), nameof(ShortcutStep), nameof(ShortcutStep), nameof(RegistryKeyStep));
    }

    [Test]
    public void A_test_copy_has_no_shortcuts_and_its_service_is_told_its_own_data_folder()
    {
        using var payload = Payload();
        var test = InstallIdentity.ForTest("Test");
        var machine = Machines.WithPostgres with { SetupVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers { Database = test.Database, RecipeApi = true, PostgresPassword = "typed", PostgresPasswordChecked = true }, test);

        var steps = Build(plan, machine, test, payload);

        steps.Should().NotContain(step => step is ShortcutStep);
        StepFactory.Service(test).Should().Be(new ServiceConfig("TinapayanRMSRecipeApiTest", "TinapayanRMS (Test) Recipe API",
            "Serves TinapayanRMS's recipes, ingredients, prices and costs, read-only, to the shop's other apps on port 5297.",
            $"\"{test.RecipeApiExe}\" --data-folder \"{test.RecipeApiDataFolder}\"", @"NT SERVICE\TinapayanRMSRecipeApiTest", true));
        StepFactory.Service(InstallIdentity.Shop).CommandLine.Should().Be($"\"{InstallIdentity.Shop.RecipeApiExe}\"", "the shop's reads the shop's data folder");
        StepFactory.FirewallRules(test).Should().Equal(new FirewallRule("TinapayanRMS (Test) Recipe API", "TCP", 5297,
            "Lets the shop's other apps, on its other PCs, read the recipes from the TinapayanRMS Recipe API."));
        StepFactory.FirewallRules(InstallIdentity.Shop).Single().Name.Should().Be("TinapayanRMS Recipe API", "as the MSI named it");
        test.InstallFolder.Should().EndWith(@"\TinapayanRMS-Test");
        test.Database.Should().Be("tinapayanrms_setuptest");
    }

    [Test]
    public void An_uninstall_is_made_of_steps_that_set_things_aside_rather_than_drop_them()
    {
        using var payload = Payload();
        var machine = Machines.SetUpWithApi with { SetupVersion = "1.0.200", InstalledVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers(), InstallIdentity.Shop, uninstall: true);

        var steps = Build(plan, machine, InstallIdentity.Shop, payload);

        steps.Select(step => step.GetType().Name).Should().Equal(
            nameof(StopServiceStep), nameof(RemoveServiceStep), nameof(RemoveFirewallRulesStep), nameof(RemoveFolderStep),
            nameof(RemoveFileStep), nameof(RemoveFileStep), nameof(RegistryKeyStep), nameof(RegistryKeyStep), nameof(RemoveCachedSetupStep));
    }

    [Test]
    public void The_settings_beside_the_app_name_its_database()
    {
        Encoding.UTF8.GetString(StepFactory.InstallationIni("tinapayanrms_shop")).Should().Be("[Database]\r\nName=tinapayanrms_shop\r\n");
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
