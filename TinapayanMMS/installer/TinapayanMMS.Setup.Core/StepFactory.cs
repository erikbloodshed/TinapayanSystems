using System.Text;
using TinapayanMMS.Setup.Core.Payloads;
using TinapayanMMS.Setup.Core.Transactions;
using TinapayanMMS.Setup.Core.Windows;

namespace TinapayanMMS.Setup.Core;

/// <summary>What the steps of an install are made from: the plan, the PC as it is now, the install's names, what setup carries.</summary>
/// <param name="SetupExe">Setup's own exe, which the install keeps a copy of.</param>
public sealed record StepInputs(InstallPlan Plan, Machine Machine, InstallIdentity Identity, PayloadReader Payload, string SetupExe);

/// <summary>
/// The transaction's steps for a plan (docs/adr/0031): each planned step made into the steps that do it, with the paths,
/// names and settings of the install's <see cref="InstallIdentity"/>, so a test copy of the server never touches the shop's.
/// </summary>
public static class StepFactory
{
    public const string Publisher = "Tinapayan Festival Bakeshoppe";

    public static IReadOnlyList<ITransactionStep> Build(StepInputs inputs) => [.. inputs.Plan.Steps.SelectMany(step => Make(inputs, step))];

    private static IEnumerable<ITransactionStep> Make(StepInputs inputs, PlannedStep step) => step.Kind switch
    {
        StepKind.CacheSetup or StepKind.StageFiles or StepKind.SwapFolder or StepKind.RemoveFolder or StepKind.RemoveCachedSetup or StepKind.RemoveMsi
            => Files(inputs, step),
        StepKind.Settings or StepKind.RemoveSettings or StepKind.Shortcuts or StepKind.RemoveShortcuts or StepKind.UninstallEntry or StepKind.RemoveUninstallEntry
            => Settings(inputs, step),
        StepKind.SetUpServer or StepKind.CopyDatabase or StepKind.UpdateDatabase => Database(inputs, step),
        _ => Server(inputs, step),
    };

    // The install's files: setup's copy of itself, the new version staged and swapped in, the MSI's taken over, an uninstall's set aside.
    private static IEnumerable<ITransactionStep> Files(StepInputs inputs, PlannedStep step)
    {
        var (plan, machine, identity, payload, setupExe) = inputs;
        var version = payload.Manifest.Version;
        switch (step.Kind)
        {
            case StepKind.CacheSetup:
                yield return new CacheSetupStep(identity, version, setupExe, step.Title);
                break;
            case StepKind.StageFiles:
                yield return new StageFilesStep(plan.Role == PcRole.Server ? payload.Source(Payload.App, Payload.Server, Payload.Scripts) : payload.Source(Payload.App, Payload.Scripts),
                    identity.StagedFolder, step.Title);
                break;
            case StepKind.RemoveMsi:
                yield return new RemoveMsiStep(MsiInstaller.TinapayanMMSUpgradeCode, MsiProperties(machine), step.Title);
                break;
            case StepKind.SwapFolder:
                yield return new SwapFolderStep(identity.InstallFolder, identity.StagedFolder, identity.AsideFolder, step.Title);
                break;
            case StepKind.RemoveFolder:
                yield return new RemoveFolderStep(identity.InstallFolder, identity.AsideFolder, step.Title);
                break;
            case StepKind.RemoveCachedSetup:
                var cached = Path.Combine(identity.SetupFolder, version);
                yield return new RemoveFolderStep(cached, cached + ".removed", step.Title);
                break;
        }
    }

    // The app's settings, its shortcuts and its entry in Apps & features.
    private static IEnumerable<ITransactionStep> Settings(StepInputs inputs, PlannedStep step)
    {
        var (plan, _, identity, payload, _) = inputs;
        switch (step.Kind)
        {
            case StepKind.Settings:
                yield return new WriteFileStep(Path.Combine(identity.InstallFolder, "installation.ini"), InstallationIni(plan.Choices), step.Title);
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.RegistryKey, new Dictionary<string, RegistryValueData?>
                {
                    ["ServerAddress"] = RegistryValueData.Of("ServerAddress", plan.Choices.ServerAddress),
                    ["ServerFingerprint"] = plan.Choices.ServerFingerprint is { } fingerprint ? RegistryValueData.Of("ServerFingerprint", fingerprint) : null,
                }, removeKey: false, "Its settings in the registry");
                break;
            case StepKind.RemoveSettings:
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.RegistryKey,
                    new Dictionary<string, RegistryValueData?> { ["ServerAddress"] = null, ["ServerFingerprint"] = null }, removeKey: false, step.Title);
                break;
            case StepKind.Shortcuts when identity.IsShop:
                foreach (var shortcut in Shortcuts(identity))
                {
                    yield return new ShortcutStep(shortcut, identity.AppExe, identity.InstallFolder, "The raw-materials stores of Tinapayan Festival Bakeshoppe.", step.Title);
                }

                break;
            case StepKind.RemoveShortcuts when identity.IsShop:
                foreach (var shortcut in Shortcuts(identity))
                {
                    yield return new RemoveFileStep(shortcut, step.Title);
                }

                break;
            case StepKind.UninstallEntry:
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.UninstallKey, UninstallEntry(identity, payload.Manifest.Version, payload), removeKey: false, step.Title);
                break;
            case StepKind.RemoveUninstallEntry:
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.UninstallKey, new Dictionary<string, RegistryValueData?>(), removeKey: true, step.Title);
                break;
        }
    }

    // MMS Server's set-up in PostgreSQL, and the shop's database copied aside and brought up to the new version.
    private static IEnumerable<ITransactionStep> Database(StepInputs inputs, PlannedStep step)
    {
        var (plan, machine, identity, _, _) = inputs;
        var postgresBin = Path.Combine(machine.PostgresFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL", "19"), "bin");
        var postgresPort = File.Exists(Path.Combine(identity.ServerDataFolder, "server.json")) ? ServerSettings.PostgresPortOf(identity) : plan.Choices.PostgresPort;
        switch (step.Kind)
        {
            case StepKind.SetUpServer:
                if (plan.Choices.PasswordSource is PasswordSource.Ask or PasswordSource.AskUnchecked && plan.Choices.PostgresPassword is { } typed)
                {
                    yield return new KeepPostgresPasswordStep(typed, "Keeping the postgres password for this PC's administrators");
                }

                yield return new SetUpServerStep(identity, identity.StagedFolder, postgresBin, postgresPort, step.Title);
                break;
            case StepKind.CopyDatabase:
                yield return new CopyDatabaseStep(new PostgresTarget(postgresBin, postgresPort, SetUpServerStep.Role, Path.Combine(identity.ServerDataFolder, "pgpass.conf")),
                    identity.Database, step.Title);
                break;
            case StepKind.UpdateDatabase:
                yield return new UpdateDatabaseStep(identity, identity.StagedFolder, step.Title);
                break;
        }
    }

    // MMS Server's service and its firewall rules.
    private static IEnumerable<ITransactionStep> Server(StepInputs inputs, PlannedStep step)
    {
        var identity = inputs.Identity;
        ITransactionStep? made = step.Kind switch
        {
            StepKind.StopService => new StopServiceStep(identity.ServiceName, step.Title),
            StepKind.Service => new ServiceStep(Service(identity), step.Title),
            StepKind.RemoveService => new RemoveServiceStep(identity.ServiceName, step.Title),
            StepKind.FirewallRules => new FirewallRulesStep(FirewallRules(identity), step.Title),
            StepKind.RemoveFirewallRules => new RemoveFirewallRulesStep(FirewallRules(identity), step.Title),
            StepKind.StartService => new StartServiceStep(identity.ServiceName, step.Title),
            StepKind.CheckServer => new CheckServerStep(identity, inputs.Payload.Manifest.Version, step.Title),
            _ => null,
        };
        return made is null ? [] : [made];
    }

    /// <summary>MMS Server's service as the MSI set it; a test copy's told its own data folder.</summary>
    public static ServiceConfig Service(InstallIdentity identity) => new(
        identity.ServiceName,
        $"{identity.DisplayName} Server",
        $"MMS Server: the TinapayanMMS app on every PC reaches its database through it, on port {identity.Port}.",
        $"\"{identity.ServerExe}\"" + (identity.IsShop ? "" : $" \"--Server:DataFolder={identity.ServerDataFolder}\""),
        $@"NT SERVICE\{identity.ServiceName}",
        StartsWithWindows: true);

    public static IReadOnlyList<FirewallRule> FirewallRules(InstallIdentity identity) =>
    [
        new(identity.FirewallRule, "TCP", identity.Port, "Lets the TinapayanMMS app on the shop's other PCs reach MMS Server."),
        new(identity.DiscoveryFirewallRule, "UDP", identity.Port, "Lets TinapayanMMS's setup on the shop's other PCs find MMS Server."),
    ];

    /// <summary>The app's settings beside it ([Server] Address and Fingerprint), which it reads over its own.</summary>
    public static byte[] InstallationIni(InstallChoices choices)
    {
        var ini = new StringBuilder("[Server]\r\n").Append("Address=").Append(choices.ServerAddress).Append("\r\n");
        if (choices.ServerFingerprint is { } fingerprint)
        {
            ini.Append("Fingerprint=").Append(fingerprint).Append("\r\n");
        }

        return new UTF8Encoding(false).GetBytes(ini.ToString());
    }

    private static Dictionary<string, string> MsiProperties(Machine machine)
    {
        var properties = new Dictionary<string, string>();
        if (machine.ServerAddress is { Length: > 0 } address)
        {
            properties["SERVERADDRESS"] = address;
        }

        if (machine.ServerFingerprint is { Length: > 0 } fingerprint)
        {
            properties["SERVERFINGERPRINT"] = fingerprint;
        }

        return properties;
    }

    private static string[] Shortcuts(InstallIdentity identity) =>
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), identity.DisplayName + ".lnk"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), identity.DisplayName + ".lnk"),
    ];

    /// <summary>The install's entry in Apps &amp; features: Modify and Uninstall run setup's copy of itself.</summary>
    private static Dictionary<string, RegistryValueData?> UninstallEntry(InstallIdentity identity, string version, PayloadReader payload)
    {
        var cached = CacheSetupStep.CachedExe(identity, version);
        var instance = identity.IsShop ? "" : $" --test-instance {identity.Name["TinapayanMMS-".Length..]}";
        var kilobytes = (int)Math.Min(int.MaxValue, payload.Manifest.Files.Where(file => file.Part != Payload.Prerequisites).Sum(file => file.Length) / 1024);
        return new Dictionary<string, RegistryValueData?>
        {
            ["DisplayName"] = RegistryValueData.Of("DisplayName", identity.DisplayName),
            ["DisplayVersion"] = RegistryValueData.Of("DisplayVersion", version),
            ["Publisher"] = RegistryValueData.Of("Publisher", Publisher),
            ["DisplayIcon"] = RegistryValueData.Of("DisplayIcon", identity.AppExe),
            ["InstallLocation"] = RegistryValueData.Of("InstallLocation", identity.InstallFolder),
            ["UninstallString"] = RegistryValueData.Of("UninstallString", $"\"{cached}\" --uninstall{instance}"),
            ["QuietUninstallString"] = RegistryValueData.Of("QuietUninstallString", $"\"{cached}\" --uninstall --yes{instance}"),
            ["ModifyPath"] = RegistryValueData.Of("ModifyPath", $"\"{cached}\"{instance}"),
            ["NoRepair"] = RegistryValueData.Of("NoRepair", 1),
            ["EstimatedSize"] = RegistryValueData.Of("EstimatedSize", kilobytes),
            [MachineReader.SetupMarker] = RegistryValueData.Of(MachineReader.SetupMarker, 1),
        };
    }
}
