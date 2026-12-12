using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using TinapayanMMS.Setup.Servers;

namespace TinapayanMMS.Setup.Tests.Flows;

/// <summary>
/// StepFactory: a plan's steps made with the install's names (docs/adr/0031), so a test copy of the server never touches
/// the shop's; MMS Server's settings and the app's as setup writes them.
/// </summary>
public class StepFactoryTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayanmms-factory-tests", Guid.NewGuid().ToString("N"));

    private PayloadReader Payload()
    {
        var app = Path.Combine(root, "app");
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, "TinapayanMMS.Maui.exe"), "the app");
        File.WriteAllBytes(Path.Combine(root, "stub.exe"), [0x4D, 0x5A]);
        var setup = Path.Combine(root, "setup.exe");
        Tinapayan.Shared.Setup.Payloads.Payload.Write(Path.Combine(root, "stub.exe"), [(Tinapayan.Shared.Setup.Payloads.Payload.App, app)], "1.0.200", setup);
        return Tinapayan.Shared.Setup.Payloads.Payload.Open(setup);
    }

    private static InstallPlan Plan(Machine machine, SetupAnswers answers, InstallIdentity identity, bool uninstall = false)
    {
        var flow = new SetupFlow(machine, uninstall);
        return InstallPlanRules.For(machine, flow.Action(answers), flow.RoleAfter(answers), flow.Choose(answers, new FakeHost(), identity), identity);
    }

    [Test]
    public void A_server_PCs_first_install_is_made_of_the_steps_that_do_it_in_their_order()
    {
        using var payload = Payload();
        var machine = Machines.WithPostgres with { SetupVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers { Role = PcRole.Server, PostgresPassword = "typed", PostgresPasswordChecked = true }, TinapayanMMSApp.Shop);

        var steps = StepFactory.Build(new StepInputs(plan, machine, TinapayanMMSApp.Shop, payload, @"C:\setup.exe"));

        steps.Select(step => step.GetType().Name).Should().Equal(
            nameof(CacheSetupStep), nameof(StageFilesStep), nameof(ServiceStep), nameof(KeepPostgresPasswordStep), nameof(SetUpServerStep),
            nameof(CopyDatabaseStep), nameof(UpdateServerDatabaseStep), nameof(SwapFolderStep), nameof(WriteFileStep), nameof(RegistryKeyStep),
            nameof(ShortcutStep), nameof(ShortcutStep), nameof(RegistryKeyStep), nameof(FirewallRulesStep), nameof(StartServiceStep), nameof(CheckServerStep));
    }

    [Test]
    public void A_test_copy_has_no_shortcuts_and_its_service_is_told_its_own_data_folder()
    {
        using var payload = Payload();
        var test = TinapayanMMSApp.ForTest("Test");
        var machine = Machines.WithPostgres with { SetupVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers { Role = PcRole.Server, PostgresPassword = "typed", PostgresPasswordChecked = true }, test);

        var steps = StepFactory.Build(new StepInputs(plan, machine, test, payload, @"C:\setup.exe"));

        steps.Should().NotContain(step => step is ShortcutStep);
        StepFactory.Service(test).Should().Be(new ServiceConfig("TinapayanMMSServerTest", "TinapayanMMS (Test) Server",
            "MMS Server: the TinapayanMMS app on every PC reaches its database through it, on port 5296.",
            $"\"{test.ServiceExe}\" \"--Server:DataFolder={test.ServiceDataFolder}\"", @"NT SERVICE\TinapayanMMSServerTest", true));
        StepFactory.FirewallRules(test).Select(rule => rule.Name).Should().Equal("TinapayanMMS (Test) Server", "TinapayanMMS (Test) Server (setup finding it)");
        test.InstallFolder.Should().EndWith(@"\TinapayanMMS-Test");
        test.Database.Should().Be("tinapayanmms_setuptest");
        test.ServerRole.Should().Be("tinapayanmms_setuptest");
        TinapayanMMSApp.Shop.ServerRole.Should().Be("tinapayanmms");
    }

    [Test]
    public void An_uninstall_is_made_of_steps_that_set_things_aside_rather_than_drop_them()
    {
        using var payload = Payload();
        var machine = Machines.InstalledServer with { SetupInstalled = true, SetupVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers(), TinapayanMMSApp.Shop, uninstall: true);

        var steps = StepFactory.Build(new StepInputs(plan, machine, TinapayanMMSApp.Shop, payload, @"C:\setup.exe"));

        steps.Select(step => step.GetType().Name).Should().Equal(
            nameof(StopServiceStep), nameof(RemoveServiceStep), nameof(RemoveFirewallRulesStep), nameof(RemoveFolderStep),
            nameof(RemoveFileStep), nameof(RemoveFileStep), nameof(RegistryKeyStep), nameof(RegistryKeyStep), nameof(RemoveCachedSetupStep));
    }

    [Test]
    public void The_apps_settings_name_its_server_and_the_fingerprint_it_trusts()
    {
        Encoding.UTF8.GetString(StepFactory.InstallationIni(new InstallChoices { ServerAddress = "https://office-pc:5292", ServerFingerprint = "AA:BB" }))
            .Should().Be("[Server]\r\nAddress=https://office-pc:5292\r\nFingerprint=AA:BB\r\n");
        Encoding.UTF8.GetString(StepFactory.InstallationIni(new InstallChoices { ServerAddress = "https://office-pc:5292" }))
            .Should().Be("[Server]\r\nAddress=https://office-pc:5292\r\n");
    }

    [Test]
    public void MMS_Servers_settings_name_its_database_and_a_test_copys_its_own_port()
    {
        var shop = JsonElement.Parse(ServerSettings.Json(TinapayanMMSApp.Shop));
        shop.GetProperty("ConnectionStrings").GetProperty("Default").GetString()
            .Should().Be($@"Host=localhost;Database=tinapayanmms;Username=tinapayanmms;Passfile={TinapayanMMSApp.Shop.ServiceDataFolder}\pgpass.conf");
        shop.TryGetProperty("Kestrel", out _).Should().BeFalse("the shop's port is the installed server.json's");

        var test = JsonElement.Parse(ServerSettings.Json(TinapayanMMSApp.ForTest("Test")));
        test.GetProperty("ConnectionStrings").GetProperty("Default").GetString()
            .Should().StartWith("Host=localhost;Database=tinapayanmms_setuptest;Username=tinapayanmms_setuptest;", "a test copy has a role of its own, apart from the shop's, on PostgreSQL's own port");
        test.GetProperty("Kestrel").GetProperty("Endpoints").GetProperty("Https").GetProperty("Url").GetString().Should().Be("https://*:5296");
        test.GetProperty("Server").GetProperty("Discovery").GetProperty("Port").GetInt32().Should().Be(5296);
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
