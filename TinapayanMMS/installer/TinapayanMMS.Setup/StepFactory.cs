using System.Text;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using TinapayanMMS.Setup.Servers;

namespace TinapayanMMS.Setup;

/// <summary>What the steps of an install are made from: the plan, the PC as it is now, the install's names, what setup carries.</summary>
/// <param name="SetupExe">Setup's own exe, which the install keeps a copy of.</param>
public sealed record StepInputs(InstallPlan Plan, Machine Machine, InstallIdentity Identity, PayloadReader Payload, string SetupExe);

/// <summary>
/// The transaction's steps for a plan (docs/adr/0031): each planned step made into the steps that do it, with the paths,
/// names and settings of the install's <see cref="InstallIdentity"/>, so a test copy of the server never touches the business's.
/// </summary>
public static class StepFactory
{
    private const string DataMovedByValue = Tinapayan.Shared.Setup.StepFactory.DataMovedByValue;

    public static IReadOnlyList<ITransactionStep> Build(StepInputs inputs) => [.. inputs.Plan.Steps.SelectMany(step => Make(inputs, step))];

    private static IEnumerable<ITransactionStep> Make(StepInputs inputs, PlannedStep step) => step.Kind switch
    {
        StepKind.CacheSetup or StepKind.StageFiles or StepKind.SwapFolder or StepKind.RemoveFolder or StepKind.RemoveCachedSetup or StepKind.RemoveMsi
            => Files(inputs, step),
        StepKind.Settings or StepKind.RemoveSettings or StepKind.Shortcuts or StepKind.RemoveShortcuts or StepKind.UninstallEntry or StepKind.RemoveUninstallEntry
            => Settings(inputs, step),
        StepKind.SetUpServer or StepKind.MakeSection or StepKind.CopyDatabase or StepKind.UpdateDatabase => Database(inputs, step),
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
                yield return new StageFilesStep(plan.Role == PcRole.Server ? payload.Source(identity.App.Service!.Folder, Payload.App, Payload.Service, Payload.Scripts) : payload.Source("", Payload.App, Payload.Scripts),
                    identity.StagedFolder, step.Title);
                break;
            case StepKind.RemoveMsi:
                yield return new RemoveMsiStep(identity.App.MsiUpgradeCode, MsiProperties(machine), step.Title);
                break;
            case StepKind.SwapFolder:
                yield return new SwapFolderStep(identity.InstallFolder, identity.StagedFolder, identity.AsideFolder, step.Title);
                break;
            case StepKind.RemoveFolder:
                yield return new RemoveFolderStep(identity.InstallFolder, identity.AsideFolder, step.Title);
                break;
            case StepKind.RemoveCachedSetup:
                yield return new RemoveCachedSetupStep(Path.GetDirectoryName(CacheSetupStep.CachedExe(identity, version))!, step.Title);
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
                var values = new Dictionary<string, RegistryValueData?>
                {
                    ["ServerAddress"] = RegistryValueData.Of("ServerAddress", plan.Choices.ServerAddress),
                    ["ServerFingerprint"] = plan.Choices.ServerFingerprint is { } fingerprint ? RegistryValueData.Of("ServerFingerprint", fingerprint) : null,
                };
                if (plan.Choices.MoveFrom is not null && plan.Steps.Any(planned => planned.Kind is StepKind.SetUpServer or StepKind.MakeSection))
                {
                    values[DataMovedByValue] = RegistryValueData.Of(DataMovedByValue, payload.Manifest.Version);
                }

                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.RegistryKey, values, removeKey: false, "Its settings in the registry");
                break;
            case StepKind.RemoveSettings:
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.RegistryKey,
                    new Dictionary<string, RegistryValueData?> { ["ServerAddress"] = null, ["ServerFingerprint"] = null, [DataMovedByValue] = null }, removeKey: false, step.Title);
                break;
            case StepKind.Shortcuts when identity.IsLive:
                foreach (var shortcut in Tinapayan.Shared.Setup.StepFactory.Shortcuts(identity))
                {
                    yield return new ShortcutStep(shortcut, identity.AppExe, identity.InstallFolder, identity.App.About, step.Title);
                }

                break;
            case StepKind.RemoveShortcuts when identity.IsLive:
                foreach (var shortcut in Tinapayan.Shared.Setup.StepFactory.Shortcuts(identity))
                {
                    yield return new RemoveFileStep(shortcut, step.Title);
                }

                break;
            case StepKind.UninstallEntry:
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.UninstallKey, Tinapayan.Shared.Setup.StepFactory.UninstallEntry(identity, payload.Manifest.Version, payload), removeKey: false, step.Title);
                break;
            case StepKind.RemoveUninstallEntry:
                yield return new RegistryKeyStep(RegistryRoot.LocalMachine, identity.UninstallKey, new Dictionary<string, RegistryValueData?>(), removeKey: true, step.Title);
                break;
        }
    }

    // MMS Server's set-up in PostgreSQL, and the business's data copied aside and brought up to the new version.
    private static IEnumerable<ITransactionStep> Database(StepInputs inputs, PlannedStep step)
    {
        var (plan, machine, identity, _, _) = inputs;
        var choices = plan.Choices;
        var postgresBin = Path.Combine(machine.PostgresFolder ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL", "19"), "bin");
        var serverRole = new PostgresTarget(postgresBin, PostgresPortRules.Default, identity.ServerRole, Path.Combine(identity.ServiceDataFolder, "pgpass.conf"));
        if (step.Kind is StepKind.SetUpServer or StepKind.MakeSection
            && choices.PasswordSource is PasswordSource.Ask or PasswordSource.AskUnchecked && choices.PostgresPassword is { } typed)
        {
            yield return new KeepPostgresPasswordStep(typed, "Keeping the postgres password for this computer's administrators");
        }

        switch (step.Kind)
        {
            case StepKind.SetUpServer:
                yield return new SetUpServerStep(identity, choices.Database, identity.StagedFolder, postgresBin, step.Title);
                break;
            case StepKind.MakeSection:
                yield return new MakeSectionStep(new PostgresTarget(postgresBin, PostgresPortRules.Default, "postgres",
                        choices.PasswordSource is PasswordSource.Ask or PasswordSource.AskUnchecked ? KeptPassword.NewFile : KeptPassword.FileFor(identity.App)),
                    choices.Database, identity.IsShared(choices.Database), identity.App.Section, identity.ServerRole, step.Title);
                yield return new PointServerStep(identity, choices.Database, "MMS Server's settings");
                break;
            case StepKind.CopyDatabase:
                yield return identity.IsShared(choices.Database)
                    ? new CopySectionStep(serverRole, choices.Database, identity.App.Section, step.Title)
                    : new CopyDatabaseStep(serverRole, choices.Database, step.Title);
                break;
            case StepKind.UpdateDatabase:
                yield return new UpdateServerDatabaseStep(identity, identity.StagedFolder, serverRole, choices.MoveFrom, step.Title);
                break;
        }
    }

    // MMS Server's service, its backups kept for it as soon as Windows knows its account, and its firewall rules.
    private static IEnumerable<ITransactionStep> Server(StepInputs inputs, PlannedStep step)
    {
        var identity = inputs.Identity;
        return step.Kind switch
        {
            StepKind.StopService => [new StopServiceStep(identity.ServiceName, step.Title)],
            StepKind.Service =>
            [
                new ServiceStep(Service(identity), step.Title),
                new KeepBackupsStep(identity.BackupsFolder, identity.ServiceName, "Its backups, kept for it and this computer's administrators"),
            ],
            StepKind.RemoveService => [new RemoveServiceStep(identity.ServiceName, step.Title)],
            StepKind.FirewallRules => [new FirewallRulesStep(FirewallRules(identity), step.Title)],
            StepKind.RemoveFirewallRules => [new RemoveFirewallRulesStep(FirewallRules(identity), step.Title)],
            StepKind.StartService => [new StartServiceStep(identity.ServiceName, identity.ServiceDataFolder, step.Title)],
            StepKind.CheckServer => [new CheckServerStep(identity, inputs.Payload.Manifest.Version, step.Title)],
            _ => [],
        };
    }

    /// <summary>MMS Server's service as the MSI set it; a test copy's told its own data folder.</summary>
    public static ServiceConfig Service(InstallIdentity identity) => new(
        identity.ServiceName,
        $"{identity.DisplayName} Server",
        $"MMS Server: the TinapayanMMS application on every computer reaches its database through it, on port {identity.Port}.",
        $"\"{identity.ServiceExe}\"" + (identity.IsLive ? "" : $" \"--Server:DataFolder={identity.ServiceDataFolder}\""),
        $@"NT SERVICE\{identity.ServiceName}",
        StartsWithWindows: true);

    public static IReadOnlyList<FirewallRule> FirewallRules(InstallIdentity identity) =>
    [
        new(identity.FirewallRule, "TCP", identity.Port, "Lets the TinapayanMMS application on the business's other computers reach MMS Server."),
        new(identity.DiscoveryFirewallRule, "UDP", identity.Port, "Lets TinapayanMMS's setup on the business's other computers find MMS Server."),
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
}
