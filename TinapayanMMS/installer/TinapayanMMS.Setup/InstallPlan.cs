using Tinapayan.Shared.Setup;
using TinapayanMMS.Setup.Servers;

namespace TinapayanMMS.Setup;

/// <summary>What's chosen for an install, once setup has asked all it asks.</summary>
public sealed record InstallChoices
{
    /// <summary>The address the app on this PC reaches MMS Server at: its own on the server's PC.</summary>
    public string ServerAddress { get; init; } = ServerAddressRules.OnThisPc;

    /// <summary>The server certificate's fingerprint the app trusts from the start, or null for it to ask.</summary>
    public string? ServerFingerprint { get; init; }

    /// <summary>The database MMS Server keeps the business's data in.</summary>
    public string Database { get; init; } = TinapayanMMSApp.Live.Database;

    /// <summary>The database MMS had to itself, which the data is moved from where it's still there, when <see cref="Database"/> is the one the apps share.</summary>
    public string? MoveFrom { get; init; }

    /// <summary>A server set up on the database MMS had to itself is moved to the one the apps share.</summary>
    public bool MovesData { get; init; }

    public PasswordSource PasswordSource { get; init; }

    /// <summary>The postgres password setup made, or the one typed; null when it's kept, or none is needed.</summary>
    public string? PostgresPassword { get; init; }

    /// <summary>Setup is to install PostgreSQL, and something on this PC listens on its port, 5432, already.</summary>
    public bool PostgresPortTaken { get; init; }
}

/// <summary>What a step of an install does; TinapayanMMS.Setup has the step that does each.</summary>
public enum StepKind
{
    /// <summary>Before the transaction, and kept whatever happens after: a prerequisite installed (its id in <see cref="PlannedStep.Package"/>).</summary>
    InstallPrerequisite,

    /// <summary>Setup's copy of itself, which Apps &amp; features runs to change or remove TinapayanMMS, and which rolls back.</summary>
    CacheSetup,

    /// <summary>The new version unpacked beside the installed one, each file checked.</summary>
    StageFiles,
    StopService,

    /// <summary>
    /// The database the business's apps share, and MMS's section in it, made as postgres, and MMS Server's settings pointed at
    /// it, for the update to move the data into (the repository's docs/adr/0004).
    /// </summary>
    MakeSection,

    /// <summary>The business's database, or MMS's section of it, copied aside, to put back if the update fails.</summary>
    CopyDatabase,

    /// <summary>MMS Server set up in PostgreSQL: its role and database, settings, password file, certificate, data folder.</summary>
    SetUpServer,

    /// <summary>The database brought up to the new version by the new MMS Server (--update-database).</summary>
    UpdateDatabase,

    /// <summary>The MSI an older installer put here taken away, once, its place taken by this setup's install.</summary>
    RemoveMsi,

    /// <summary>The new version swapped in for the installed one.</summary>
    SwapFolder,
    RemoveFolder,

    /// <summary>installation.ini beside the app, and the install's registry values: the server's address and fingerprint.</summary>
    Settings,
    RemoveSettings,
    Shortcuts,
    RemoveShortcuts,
    UninstallEntry,
    RemoveUninstallEntry,

    /// <summary>MMS Server's Windows service, made or set as it should be, and its backups' folder kept for it and administrators.</summary>
    Service,
    RemoveService,
    FirewallRules,
    RemoveFirewallRules,
    StartService,

    /// <summary>MMS Server answers /status with the new version: the last check before the install is kept.</summary>
    CheckServer,
    RemoveCachedSetup,
}

/// <summary>A step of the plan, with what the terminal says of it.</summary>
public sealed record PlannedStep(StepKind Kind, string Title, string? Package = null);

/// <summary>
/// An install worked out (docs/adr/0031): the prerequisites installed first, for good, then the steps of the transaction
/// that's put back as a whole if anything fails.
/// </summary>
public sealed record InstallPlan(
    SetupAction Action,
    PcRole Role,
    InstallChoices Choices,
    IReadOnlyList<PlannedStep> Prerequisites,
    IReadOnlyList<PlannedStep> Steps);

/// <summary>
/// The steps of an install, in their order (docs/adr/0031), from what the PC has and what was chosen. The new version is
/// unpacked and the database brought up to it before the installed version is swapped out; MMS Server is started and
/// checked last, and the install kept only once it answers with its new version.
/// </summary>
public static class InstallPlanRules
{
    public static InstallPlan For(Machine machine, SetupAction action, PcRole role, InstallChoices choices, InstallIdentity identity)
    {
        var needs = SetupPlanRules.Needs(machine, role, choices.MovesData);
        var prerequisites = needs.Prerequisites
            .Where(id => SetupPlanRules.InstallsPrerequisite(needs, action, id))
            .Select(id => new PlannedStep(StepKind.InstallPrerequisite, $"Installing the {SetupPackages.NameOf(id)}", id))
            .ToList();
        return new InstallPlan(action, role, choices, prerequisites, [.. Steps(machine, action, role, needs, choices, identity)]);
    }

    private static IEnumerable<PlannedStep> Steps(Machine machine, SetupAction action, PcRole role, SetupNeeds needs, InstallChoices choices, InstallIdentity identity)
    {
        var server = role == PcRole.Server;
        var version = machine.SetupVersion;
        switch (action)
        {
            case SetupAction.Uninstall:
                if (machine.HasServer)
                {
                    yield return Step(StepKind.StopService, "Stopping MMS Server");
                    yield return Step(StepKind.RemoveService, "Removing MMS Server's Windows service");
                    yield return Step(StepKind.RemoveFirewallRules, "Removing its Windows Firewall rules");
                }

                if (machine.MsiProductCode is not null)
                {
                    yield return Step(StepKind.RemoveMsi, $"Removing TinapayanMMS {machine.InstalledVersion}, as its MSI installed it");
                }

                yield return Step(StepKind.RemoveFolder, "Removing TinapayanMMS's files");
                yield return Step(StepKind.RemoveShortcuts, "Removing its shortcuts");
                yield return Step(StepKind.RemoveSettings, "Removing its settings");
                yield return Step(StepKind.RemoveUninstallEntry, "Removing its entry in Apps & features");
                yield return Step(StepKind.RemoveCachedSetup, "Removing setup's copy of itself");
                yield break;

            case SetupAction.ChangeAddress:
                yield return Step(StepKind.Settings, $"Pointing the application at MMS Server on {ServerCheck.NameIn(choices.ServerAddress)}");
                yield break;

            case SetupAction.RemoveServer:
                yield return Step(StepKind.StopService, "Stopping MMS Server");
                yield return Step(StepKind.RemoveService, "Removing MMS Server's Windows service");
                yield return Step(StepKind.RemoveFirewallRules, "Removing its Windows Firewall rules");
                yield return Step(StepKind.CacheSetup, "Keeping a copy of setup, for Apps & features");
                yield return Step(StepKind.StageFiles, $"Unpacking TinapayanMMS {version}, without MMS Server");
                yield return Step(StepKind.SwapFolder, $"Putting TinapayanMMS {version} in place");
                yield return Step(StepKind.Settings, $"Pointing the application at MMS Server on {ServerCheck.NameIn(choices.ServerAddress)}");
                yield return Step(StepKind.UninstallEntry, "Its entry in Apps & features");
                yield break;
        }

        // Install, Update, AddServer, Repair: the new files beside the installed ones; the MSI's install taken over first,
        // as removing it removes MMS Server's service by its name; the service made (Windows knows its account, which MMS
        // Server's folders are given to, only once it's there); the database, where there is one, copied aside and brought
        // up to the new version by the new server; then the swap, the settings, and MMS Server started and checked.
        yield return Step(StepKind.CacheSetup, "Keeping a copy of setup, for Apps & features");
        yield return Step(StepKind.StageFiles, $"Unpacking TinapayanMMS {version}");
        if (machine.HasServer)
        {
            yield return Step(StepKind.StopService, "Stopping MMS Server");
        }

        if (machine.MsiProductCode is not null)
        {
            yield return Step(StepKind.RemoveMsi, $"Taking the place of TinapayanMMS {machine.InstalledVersion}, installed by its MSI");
        }

        if (server)
        {
            yield return Step(StepKind.Service, "MMS Server as a Windows service");
            if (action != SetupAction.Repair)
            {
                if (!machine.ServerConfigured || needs.SetupServerAgain)
                {
                    yield return Step(StepKind.SetUpServer, "Setting MMS Server up in PostgreSQL");
                }
                else if (choices.MovesData)
                {
                    yield return Step(StepKind.MakeSection, $"Making MMS's section of the database {choices.Database}");
                }

                yield return Step(StepKind.CopyDatabase, "Copying the business's data aside, in case the update fails");
                yield return Step(StepKind.UpdateDatabase, choices.MovesData
                    ? $"Moving the business's data into {choices.Database}, brought up to this version (a backup first)"
                    : "Bringing the business's data up to this version (a backup first)");
            }
        }

        yield return Step(StepKind.SwapFolder, $"Putting TinapayanMMS {version} in place");
        yield return Step(StepKind.Settings, server ? "Its settings" : $"Pointing the application at MMS Server on {ServerCheck.NameIn(choices.ServerAddress)}");
        yield return Step(StepKind.Shortcuts, "Start menu and Desktop shortcuts");
        yield return Step(StepKind.UninstallEntry, "Its entry in Apps & features");
        if (server)
        {
            yield return Step(StepKind.FirewallRules, $"Windows Firewall: port {identity.Port} for the business's other computers");
            yield return Step(StepKind.StartService, "Starting MMS Server");
            yield return Step(StepKind.CheckServer, $"Checking MMS Server answers as {version}");
        }
    }

    /// <summary>What the transaction is called as it runs, after "::": what it does to TinapayanMMS.</summary>
    public static string Heading(SetupAction action, Machine machine) => action switch
    {
        SetupAction.Update => $"Updating TinapayanMMS {machine.InstalledVersion} to {machine.SetupVersion}",
        SetupAction.Repair => $"Repairing TinapayanMMS {machine.InstalledVersion}",
        SetupAction.Uninstall => $"Removing TinapayanMMS {machine.InstalledVersion}",
        SetupAction.AddServer => "Making this computer the server's",
        SetupAction.RemoveServer => "Removing MMS Server from this computer",
        SetupAction.ChangeAddress => "Pointing the application at another MMS Server",
        _ => $"Installing TinapayanMMS {machine.SetupVersion}",
    };

    private static PlannedStep Step(StepKind kind, string title) => new(kind, title);
}
