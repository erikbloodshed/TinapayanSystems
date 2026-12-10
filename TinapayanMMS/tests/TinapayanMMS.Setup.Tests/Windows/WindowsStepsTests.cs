using AwesomeAssertions;
using Microsoft.Win32;
using TinapayanMMS.Setup.Core.Transactions;
using TinapayanMMS.Setup.Core.Windows;

namespace TinapayanMMS.Setup.Tests.Windows;

/// <summary>
/// Setup's Windows steps (docs/adr/0031): MMS Server's service, its firewall rules, the MSI setup takes the place of, the
/// install's registry keys and its shortcut, each put back as it was whatever point the install fails or is cut at. The
/// registry is the test's own key under HKEY_CURRENT_USER, the shortcut a real one in a folder of its own; the service,
/// the firewall and Windows Installer are fakes (ADR 0014).
/// </summary>
public class WindowsStepsTests
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private static readonly ServiceConfig OldService = new("TinapayanMMSServerTests", "TinapayanMMS Server", "MMS Server (as the MSI set it).",
        "\"C:\\Program Files\\TinapayanMMS\\Server\\TinapayanMMS.Server.exe\"", @"NT SERVICE\TinapayanMMSServerTests", true);

    private static readonly string[] Lines = ["a", "b"];

    private static readonly FirewallRule Https = new("TinapayanMMS Tests Server", "TCP", 5292, "Lets the shop's PCs reach MMS Server.");

    private static readonly FirewallRule Discovery = new("TinapayanMMS Tests Server (setup finding it)", "UDP", 5292, "Lets setup find MMS Server.");

    /// <summary>A server's PC with the MSI's TinapayanMMS 1.0.33, running; and the update's steps.</summary>
    private sealed class World : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), "tinapayanmms-setup-tests", Guid.NewGuid().ToString("N"));

        public World()
        {
            Windows.Services.Add(OldService, ServiceState.Running);
            _ = Windows.Firewall.AddAsync(Https, CancellationToken.None);
            Directory.CreateDirectory(root);
            File.WriteAllText(Cached, "1.0.33");
            Windows.Installer.Product = new MsiProduct("{6B88DB2A-D877-4F5E-86BE-23616934330F}", "1.0.33", Cached, ["Client", "Server"]);
            using var key = Registry.CurrentUser.CreateSubKey(SettingsKey);
            key.SetValue("ServerAddress", "https://localhost:5292");
            key.SetValue("ServerConfigured", 1, RegistryValueKind.DWord);
            key.SetValue("Lines", Lines, RegistryValueKind.MultiString);
        }

        public FakeWindows Windows { get; } = new();

        public string RegistryRoot { get; } = $@"Software\TinapayanMMS-SetupTests\{Guid.NewGuid():N}";

        public string SettingsKey => $@"{RegistryRoot}\TinapayanMMS";

        public string UninstallKey => $@"{RegistryRoot}\Uninstall\TinapayanMMS";

        public string Cached => Path.Combine(root, "22597a0.msi");

        public string Shortcut => Path.Combine(root, "Start Menu", "TinapayanMMS.lnk");

        public IReadOnlyList<ITransactionStep> Update() =>
        [
            new StopServiceStep(OldService.Name, "Stopping MMS Server"),
            new RemoveMsiStep("{DA828E82-35A7-4A48-B7F7-9ED54684B7B9}", new Dictionary<string, string> { ["SERVERADDRESS"] = "https://localhost:5292" }, "Taking the MSI's place"),
            new ServiceStep(OldService with { Description = "MMS Server.", CommandLine = "\"C:\\Program Files\\TinapayanMMS\\Server\\TinapayanMMS.Server.exe\"" }, "MMS Server as a Windows service"),
            new RegistryKeyStep(Core.Windows.RegistryRoot.CurrentUser, SettingsKey, new Dictionary<string, RegistryValueData?>
            {
                ["ServerAddress"] = RegistryValueData.Of("ServerAddress", "https://localhost:5292"),
                ["ServerFingerprint"] = RegistryValueData.Of("ServerFingerprint", "AA:BB"),
                ["Lines"] = null,
            }, removeKey: false, "Its settings"),
            new RegistryKeyStep(Core.Windows.RegistryRoot.CurrentUser, UninstallKey, new Dictionary<string, RegistryValueData?>
            {
                ["DisplayName"] = RegistryValueData.Of("DisplayName", "TinapayanMMS"),
                ["NoRepair"] = RegistryValueData.Of("NoRepair", 1),
            }, removeKey: false, "Its entry in Apps & features"),
            new ShortcutStep(Shortcut, Environment.ProcessPath!, Path.GetTempPath(), "TinapayanMMS", "Its shortcut"),
            new FirewallRulesStep([Https, Discovery], "Windows Firewall"),
            new StartServiceStep(OldService.Name, "Starting MMS Server"),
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
    public async Task An_update_over_the_MSI_takes_its_place_and_leaves_MMS_Server_running_as_set()
    {
        using var world = new World();

        var outcome = await world.Runner().RunAsync(world.Update(), "tests", null, Cancellation);

        outcome.Result.Should().Be(TransactionResult.Committed);
        world.Windows.Installer.Product.Should().BeNull();
        world.Windows.Services.State(OldService.Name).Should().Be(ServiceState.Running);
        world.Windows.Services.Query(OldService.Name)!.Description.Should().Be("MMS Server.");
        (await world.Windows.Firewall.ExistsAsync(Discovery.Name, Cancellation)).Should().BeTrue();
        RegistryPlaces.Values(Core.Windows.RegistryRoot.CurrentUser, world.SettingsKey)!.Select(v => v.Name)
            .Should().BeEquivalentTo("ServerAddress", "ServerFingerprint", "ServerConfigured");
        ShellLinks.Target(world.Shortcut).Should().BeEquivalentTo(Environment.ProcessPath);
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
    public async Task The_MSI_is_put_back_from_Windows_copy_of_it_with_its_features_and_address()
    {
        using var world = new World();

        await world.Runner(new FaultPlan().FailAt("step 7 ran")).RunAsync(world.Update(), "tests", null, Cancellation);

        world.Windows.Installer.Reinstalled.Should().Be("1.0.33 [Client,Server] SERVERADDRESS=https://localhost:5292");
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
