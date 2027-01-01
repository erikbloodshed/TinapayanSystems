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
/// the business's; MMS Server's settings and the app's as setup writes them.
/// </summary>
public class StepFactoryTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayanmms-factory-tests", Guid.NewGuid().ToString("N"));

    private PayloadReader Payload()
    {
        var app = Path.Combine(root, "app");
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, "TinapayanMMS.Maui.exe"), "the application");
        File.WriteAllBytes(Path.Combine(root, "stub.exe"), [0x4D, 0x5A]);
        var setup = Path.Combine(root, "setup.exe");
        Tinapayan.Shared.Setup.Payloads.Payload.Write(Path.Combine(root, "stub.exe"), [(Tinapayan.Shared.Setup.Payloads.Payload.App, app)], "1.0.200", setup);
        return Tinapayan.Shared.Setup.Payloads.Payload.Open(setup);
    }

    private static InstallPlan Plan(Machine machine, SetupAnswers answers, InstallIdentity identity, bool uninstall = false)
    {
        var flow = new SetupFlow(machine, uninstall, identity);
        return InstallPlanRules.For(machine, flow.Action(answers), flow.RoleAfter(answers), flow.Choose(answers, new FakeHost()), identity);
    }

    [Test]
    public void A_server_PCs_first_install_is_made_of_the_steps_that_do_it_in_their_order()
    {
        using var payload = Payload();
        var machine = Machines.WithPostgres with { SetupVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers { Role = PcRole.Server, PostgresPassword = "typed", PostgresPasswordChecked = true }, TinapayanMMSApp.Live);

        var steps = StepFactory.Build(new StepInputs(plan, machine, TinapayanMMSApp.Live, payload, @"C:\setup.exe"));

        steps.Select(step => step.GetType().Name).Should().Equal(
            nameof(CacheSetupStep), nameof(StageFilesStep), nameof(ServiceStep), nameof(KeepBackupsStep), nameof(KeepPostgresPasswordStep), nameof(SetUpServerStep),
            nameof(CopySectionStep), nameof(UpdateServerDatabaseStep), nameof(SwapFolderStep), nameof(WriteFileStep), nameof(RegistryKeyStep),
            nameof(ShortcutStep), nameof(ShortcutStep), nameof(RegistryKeyStep), nameof(FirewallRulesStep), nameof(StartServiceStep), nameof(CheckServerStep));
    }

    [Test]
    public void An_update_that_moves_the_data_makes_the_section_as_postgres_and_points_MMS_Server_at_it()
    {
        using var payload = Payload();
        var machine = Machines.EarlierServer with { SetupVersion = "1.0.200", SetupInstalled = true };
        var plan = Plan(machine, new SetupAnswers { PostgresPassword = "typed", PostgresPasswordChecked = true }, TinapayanMMSApp.Live);

        var steps = StepFactory.Build(new StepInputs(plan, machine, TinapayanMMSApp.Live, payload, @"C:\setup.exe"));

        steps.Select(step => step.GetType().Name).Should().ContainInConsecutiveOrder(
            nameof(KeepPostgresPasswordStep), nameof(MakeSectionStep), nameof(PointServerStep), nameof(CopySectionStep), nameof(UpdateServerDatabaseStep));
    }

    [Test]
    [Arguments(SetupAction.Update)]
    [Arguments(SetupAction.Repair)]
    public void An_update_and_a_repair_keep_the_backups_for_MMS_Server_and_administrators_too(SetupAction action)
    {
        using var payload = Payload();
        var repairs = action == SetupAction.Repair;
        var machine = repairs ? Machines.SetupsServer : Machines.InstalledServer with { SetupInstalled = true };
        var plan = Plan(machine, new SetupAnswers { Change = repairs ? action : null }, TinapayanMMSApp.Live);
        plan.Action.Should().Be(action);

        var steps = StepFactory.Build(new StepInputs(plan, machine, TinapayanMMSApp.Live, payload, @"C:\setup.exe"));

        steps.Select(step => step.GetType().Name).Should().ContainInConsecutiveOrder(nameof(ServiceStep), nameof(KeepBackupsStep));
    }

    [Test]
    public void A_database_the_business_chose_is_copied_whole()
    {
        using var payload = Payload();
        var machine = Machines.InstalledServer with { SetupVersion = "1.0.200", SetupInstalled = true, DatabaseName = "our_stores" };

        var steps = StepFactory.Build(new StepInputs(Plan(machine, new SetupAnswers(), TinapayanMMSApp.Live), machine, TinapayanMMSApp.Live, payload, @"C:\setup.exe"));

        steps.Should().Contain(step => step is CopyDatabaseStep).And.NotContain(step => step is CopySectionStep || step is MakeSectionStep);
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
            "MMS Server: the TinapayanMMS application on every computer reaches its database through it, on port 5296.",
            $"\"{test.ServiceExe}\" \"--Server:DataFolder={test.ServiceDataFolder}\"", @"NT SERVICE\TinapayanMMSServerTest", true));
        StepFactory.FirewallRules(test).Select(rule => rule.Name).Should().Equal("TinapayanMMS (Test) Server", "TinapayanMMS (Test) Server (setup finding it)");
        test.InstallFolder.Should().EndWith(@"\TinapayanMMS-Test");
        test.Database.Should().Be("tinapayan_setuptest");
        test.ServerRole.Should().Be("tinapayanmms_setuptest");
        TinapayanMMSApp.Live.ServerRole.Should().Be("tinapayanmms");
    }

    [Test]
    public void An_uninstall_is_made_of_steps_that_set_things_aside_rather_than_drop_them()
    {
        using var payload = Payload();
        var machine = Machines.InstalledServer with { SetupInstalled = true, SetupVersion = "1.0.200" };
        var plan = Plan(machine, new SetupAnswers(), TinapayanMMSApp.Live, uninstall: true);

        var steps = StepFactory.Build(new StepInputs(plan, machine, TinapayanMMSApp.Live, payload, @"C:\setup.exe"));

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
        var business = JsonElement.Parse(ServerSettings.Json(TinapayanMMSApp.Live, "tinapayan"));
        business.GetProperty("ConnectionStrings").GetProperty("Default").GetString()
            .Should().Be($@"Host=localhost;Database=tinapayan;Username=tinapayanmms;Passfile={TinapayanMMSApp.Live.ServiceDataFolder}\pgpass.conf");
        business.GetProperty("Database").GetProperty("MoveFrom").GetString().Should().Be("tinapayanmms");
        JsonElement.Parse(ServerSettings.Json(TinapayanMMSApp.Live, "our_stores")).TryGetProperty("Database", out _)
            .Should().BeFalse("nothing is moved into a database the business chose");
        business.TryGetProperty("Kestrel", out _).Should().BeFalse("the business's port is the installed server.json's");

        var test = JsonElement.Parse(ServerSettings.Json(TinapayanMMSApp.ForTest("Test"), "tinapayan_setuptest"));
        test.GetProperty("ConnectionStrings").GetProperty("Default").GetString()
            .Should().StartWith("Host=localhost;Database=tinapayan_setuptest;Username=tinapayanmms_setuptest;", "a test copy has a role of its own, apart from the business's, on PostgreSQL's own port");
        test.GetProperty("Kestrel").GetProperty("Endpoints").GetProperty("Https").GetProperty("Url").GetString().Should().Be("https://*:5296");
        test.GetProperty("Server").GetProperty("Discovery").GetProperty("Port").GetInt32().Should().Be(5296);
    }

    [Test]
    public void MMS_Servers_settings_are_pointed_at_the_business_database_with_everything_else_in_them_kept()
    {
        const string before = """
            { "ConnectionStrings": { "Default": "Host=localhost;Port=5433;Database=tinapayanmms;Username=tinapayanmms;Passfile=C:\\a b\\pgpass.conf" },
              "Server": { "DataFolder": "C:\\data" }, "Backups": { "ToolsFolder": "D:\\pg" } }
            """;
        ServerSettings.DatabaseIn(before).Should().Be("tinapayanmms");

        var after = ServerSettings.On(before, "tinapayan", "tinapayanmms");

        ServerSettings.DatabaseIn(after).Should().Be("tinapayan");
        var settings = JsonElement.Parse(after);
        settings.GetProperty("ConnectionStrings").GetProperty("Default").GetString()
            .Should().Be(@"Host=localhost;Port=5433;Database=tinapayan;Username=tinapayanmms;Passfile=C:\a b\pgpass.conf");
        settings.GetProperty("Database").GetProperty("MoveFrom").GetString().Should().Be("tinapayanmms");
        settings.GetProperty("Server").GetProperty("DataFolder").GetString().Should().Be(@"C:\data");
        settings.GetProperty("Backups").GetProperty("ToolsFolder").GetString().Should().Be(@"D:\pg");
        ServerSettings.DatabaseIn("{}").Should().BeNull();
    }

    [Test]
    public void MMS_Servers_settings_with_a_comment_and_a_last_comma_are_read_as_the_server_reads_them()
    {
        const string byHand = """
            {
              "ConnectionStrings": { "Default": "Host=localhost;Database=tinapayan" },
              // PostgreSQL's tools are on D:
              "Backups": { "ToolsFolder": "D:\\pg", },
            }
            """;

        ServerSettings.DatabaseIn(byHand).Should().Be("tinapayan");
        ServerSettings.DatabaseIn(ServerSettings.On(byHand, "our_stores", null)).Should().Be("our_stores");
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
