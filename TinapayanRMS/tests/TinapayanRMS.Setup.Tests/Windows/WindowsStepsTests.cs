using AwesomeAssertions;
using Microsoft.Win32;
using TinapayanRMS.Setup.Core.Transactions;
using TinapayanRMS.Setup.Core.Windows;

namespace TinapayanRMS.Setup.Tests.Windows;

/// <summary>
/// Setup's Windows steps (docs/adr/0023): the Recipe API's service, its firewall rule, the MSI setup takes the place of, the
/// install's registry keys and its shortcut, each put back as it was whatever point the install fails or is cut at. The
/// registry is the test's own key under HKEY_CURRENT_USER, the shortcut a real one in a folder of its own; the service,
/// the firewall and Windows Installer are fakes (ADR 0006).
/// </summary>
public class WindowsStepsTests
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private static readonly ServiceConfig OldService = new("TinapayanRMSRecipeApiTests", "TinapayanRMS Recipe API", "The Recipe API (as the MSI set it).",
        "\"C:\\Program Files\\TinapayanRMS\\RecipeApi\\TinapayanRMS.RecipeApi.exe\"", @"NT SERVICE\TinapayanRMSRecipeApiTests", true);

    private static readonly string[] Lines = ["a", "b"];

    private static readonly FirewallRule RecipeApi = new("TinapayanRMS Tests Recipe API", "TCP", 5290, "Lets the shop's other apps read the recipes.");

    /// <summary>
    /// A PC with the MSI's TinapayanRMS 1.0.33 and its Recipe API running, the API's firewall rule gone with the MSI as
    /// an update takes its place; and the update's steps.
    /// </summary>
    private sealed class World : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayanrms-setup-tests", Guid.NewGuid().ToString("N"));

        public World()
        {
            Windows.Services.Add(OldService, ServiceState.Running);
            Directory.CreateDirectory(root);
            File.WriteAllText(Cached, "1.0.33");
            Windows.Installer.Product = new MsiProduct("{6B88DB2A-D877-4F5E-86BE-23616934330F}", "1.0.33", Cached, ["Main", "RecipeApi"]);
            using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
            key.SetValue("DatabaseName", "tinapayanrms_shop");
            key.SetValue("PostgresPasswordKept", 1, RegistryValueKind.DWord);
            key.SetValue("Lines", Lines, RegistryValueKind.MultiString);
        }

        public FakeWindows Windows { get; } = new();

        public string RegistryRoot { get; } = $@"Software\TinapayanRMS-SetupTests\{Guid.NewGuid():N}";

        public string SettingsKey => $@"{RegistryRoot}\TinapayanRMS";

        public string UninstallKey => $@"{RegistryRoot}\Uninstall\TinapayanRMS";

        public string Cached => Path.Combine(root, "22597a0.msi");

        public string Shortcut => Path.Combine(root, "Start Menu", "TinapayanRMS.lnk");

        public IReadOnlyList<ITransactionStep> Update() =>
        [
            new StopServiceStep(OldService.Name, "Stopping the Recipe API"),
            new RemoveMsiStep(MsiInstaller.TinapayanRMSUpgradeCode, new Dictionary<string, string> { ["DATABASENAME"] = "tinapayanrms_shop" }, "Taking the MSI's place"),
            new ServiceStep(OldService with { Description = "The Recipe API.", CommandLine = "\"C:\\Program Files\\TinapayanRMS\\RecipeApi\\TinapayanRMS.RecipeApi.exe\"" }, "The Recipe API as a Windows service"),
            new RegistryKeyStep(Core.Windows.RegistryRoot.CurrentUser, SettingsKey, new Dictionary<string, RegistryValueData?>
            {
                ["DatabaseName"] = RegistryValueData.Of("DatabaseName", "tinapayanrms_shop"),
                ["RecipeApiConfigured"] = RegistryValueData.Of("RecipeApiConfigured", 1),
                ["Lines"] = null,
            }, removeKey: false, "Its settings"),
            new RegistryKeyStep(Core.Windows.RegistryRoot.CurrentUser, UninstallKey, new Dictionary<string, RegistryValueData?>
            {
                ["DisplayName"] = RegistryValueData.Of("DisplayName", "TinapayanRMS"),
                ["NoRepair"] = RegistryValueData.Of("NoRepair", 1),
            }, removeKey: false, "Its entry in Apps & features"),
            new ShortcutStep(Shortcut, Environment.ProcessPath!, Path.GetTempPath(), "TinapayanRMS", "Its shortcut"),
            new FirewallRulesStep([RecipeApi], "Windows Firewall"),
            new StartServiceStep(OldService.Name, "Starting the Recipe API"),
        ];

        public TransactionRunner Runner(IFaults? faults = null) =>
            new(new TransactionContext(Path.Combine(root, "Rollback"), faults) { RetryDelays = [], Windows = Windows.Ports }, Path.Combine(root, "journal.jsonl"));

        /// <summary>The services, firewall rules, MSI, registry keys and shortcut, whole.</summary>
        public string State()
        {
            var registry = new List<string>();
            foreach (var path in new[] { SettingsKey, UninstallKey })
            {
                var values = RegistryPlaces.Values(Core.Windows.RegistryRoot.CurrentUser, path);
                registry.Add(values is null
                    ? $"no {path}"
                    : $"{path}: {string.Join("; ", values.OrderBy(v => v.Name, StringComparer.Ordinal).Select(v => $"{v.Name}={v.Kind}:{v.Text}{v.Number}{string.Join(",", v.Lines ?? [])}"))}");
            }

            var shortcut = File.Exists(Shortcut) ? $"shortcut to {ShellLinks.Target(Shortcut)}" : "no shortcut";
            return string.Join("\n", [Windows.State, .. registry, shortcut]);
        }

        public void Dispose()
        {
            Registry.CurrentUser.DeleteSubKeyTree(RegistryRoot, throwOnMissingSubKey: false);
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

    [Test]
    public async Task An_update_over_the_MSI_takes_its_place_and_leaves_the_Recipe_API_running_as_set()
    {
        using var world = new World();

        var outcome = await world.Runner().RunAsync(world.Update(), "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.Committed);
        world.Windows.Installer.Product.Should().BeNull();
        world.Windows.Services.State(OldService.Name).Should().Be(ServiceState.Running);
        world.Windows.Services.Query(OldService.Name)!.Description.Should().Be("The Recipe API.");
        (await world.Windows.Firewall.ExistsAsync(RecipeApi.Name, Cancellation)).Should().BeTrue();
        RegistryPlaces.Values(Core.Windows.RegistryRoot.CurrentUser, world.SettingsKey)!.Select(v => v.Name)
            .Should().BeEquivalentTo("DatabaseName", "RecipeApiConfigured", "PostgresPasswordKept");
        ShellLinks.Target(world.Shortcut).Should().BeEquivalentTo(Environment.ProcessPath);
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task A_key_taken_away_by_a_failed_install_comes_back_with_the_keys_under_it(bool cut)
    {
        using var world = new World();
        using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey($@"{world.SettingsKey}\Copies\Old"))
        {
            key.SetValue("Name", "tinapayanrms_old");
            key.SetValue("Bytes", new byte[] { 1, 2, 3 }, RegistryValueKind.Binary);
        }

        Microsoft.Win32.Registry.CurrentUser.CreateSubKey($@"{world.SettingsKey}\Empty").Dispose();
        var before = RegistryPlaces.Key(Core.Windows.RegistryRoot.CurrentUser, world.SettingsKey);
        var faults = cut ? new FaultPlan().CrashAt("step 0 ran") : new FaultPlan().FailAt("step 0 ran");
        IReadOnlyList<ITransactionStep> removal =
            [new RegistryKeyStep(Core.Windows.RegistryRoot.CurrentUser, world.SettingsKey, new Dictionary<string, RegistryValueData?>(), removeKey: true, "Its settings")];

        try
        {
            (await world.Runner(faults).RunAsync(removal, "tests", null, Cancellation)).Result.Should().Be(TransactionResult.RolledBack);
        }
        catch (SimulatedCrashException)
        {
            RegistryPlaces.Key(Core.Windows.RegistryRoot.CurrentUser, world.SettingsKey).Should().BeNull("the power was cut once it was gone");
            await world.Runner().RecoverAsync(null);
        }

        RegistryPlaces.Key(Core.Windows.RegistryRoot.CurrentUser, world.SettingsKey).Should().BeEquivalentTo(before);
        before!.Keys.Select(key => key.Name).Should().BeEquivalentTo("Copies", "Empty");
    }

    [Test]
    public async Task A_failure_at_any_point_puts_the_service_the_firewall_the_MSI_the_registry_and_the_shortcut_back()
    {
        var rehearsal = new FaultPlan();
        using (var clean = new World())
        {
            await clean.Runner(rehearsal).RunAsync(clean.Update(), "tests", null, Cancellation);
        }

        foreach (var point in rehearsal.Passed.Where(point => !point.StartsWith("commit", StringComparison.Ordinal)))
        {
            using var world = new World();
            var before = world.State();

            var outcome = await world.Runner(new FaultPlan().FailAt(point)).RunAsync(world.Update(), "tests", null, Cancellation);

            outcome.Result.Should().Be(TransactionResult.RolledBack, point);
            world.State().Should().Be(before, point);
        }
    }

    [Test]
    public async Task A_power_cut_at_any_point_is_put_back_by_the_next_setup()
    {
        var rehearsal = new FaultPlan();
        using (var clean = new World())
        {
            await clean.Runner(rehearsal).RunAsync(clean.Update(), "tests", null, Cancellation);
        }

        foreach (var point in rehearsal.Passed.Where(point => !point.StartsWith("commit", StringComparison.Ordinal) && point != "committed"))
        {
            using var world = new World();
            var before = world.State();

            var cut = () => world.Runner(new FaultPlan().CrashAt(point)).RunAsync(world.Update(), "tests", null, Cancellation);
            await cut.Should().ThrowAsync<SimulatedCrashException>(point);
            await world.Runner().RecoverAsync(null);

            world.State().Should().Be(before, point);
        }
    }

    [Test]
    public async Task The_MSI_is_put_back_from_Windows_copy_of_it_with_its_features_and_database()
    {
        using var world = new World();

        await world.Runner(new FaultPlan().FailAt("step 7 ran")).RunAsync(world.Update(), "tests", null, Cancellation);

        world.Windows.Installer.Reinstalled.Should().Be("1.0.33 [Main,RecipeApi] DATABASENAME=tinapayanrms_shop");
    }

    [Test]
    public async Task A_firewall_rule_there_already_is_kept_as_it_is_whatever_happens()
    {
        using var world = new World();
        await world.Windows.Firewall.AddAsync(RecipeApi with { Description = "Made by hand." }, Cancellation);
        var before = world.State();

        var outcome = await world.Runner(new FaultPlan().FailAt("step 0 ran")).RunAsync([new FirewallRulesStep([RecipeApi], "Windows Firewall")], "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.RolledBack);
        world.State().Should().Be(before);
        (await world.Runner().RunAsync([new FirewallRulesStep([RecipeApi], "Windows Firewall")], "tests", null, Cancellation)).Result.Should().Be(TransactionResult.Committed);
        world.State().Should().Be(before, "a rule there already isn't made again");
    }

    [Test]
    public async Task An_MSI_whose_copy_Windows_lost_stops_the_install_before_anything_changes()
    {
        using var world = new World();
        File.Delete(world.Cached);
        var before = world.State();

        var outcome = await world.Runner().RunAsync(world.Update(), "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.RolledBack);
        outcome.Failure!.Message.Should().Contain("Uninstall it from Settings > Apps first");
        world.State().Should().Be(before);
    }
}
