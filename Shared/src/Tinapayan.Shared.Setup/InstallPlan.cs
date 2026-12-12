namespace Tinapayan.Shared.Setup;

/// <summary>What's chosen for an install, once setup has asked all it asks.</summary>
public sealed record InstallChoices
{
    /// <summary>The database the app and the app's API open on this PC: installation.ini's, beside each.</summary>
    public required string Database { get; init; }

    /// <summary>
    /// The database the app had to itself, when <see cref="Database"/> is the one the shop's apps share: where its section
    /// there holds nothing yet, its data is moved in from this one, by setup or by the app as it opens.
    /// </summary>
    public string? MoveFrom { get; init; }

    /// <summary>The database, where it isn't there, and the app's section in it are to be made, as postgres.</summary>
    public bool MakesSection { get; init; }

    /// <summary>This PC runs the app's API, for the shop's other apps.</summary>
    public bool Api { get; init; }

    public PasswordSource PasswordSource { get; init; }

    /// <summary>The postgres password setup made, or the one typed; null when it's kept, or none is needed.</summary>
    public string? PostgresPassword { get; init; }

    /// <summary>Setup is to install PostgreSQL, and something else on this PC listens on its port, 5432, which the app reaches it on.</summary>
    public bool PostgresPortTaken { get; init; }
}

/// <summary>What a step of an install does; StepFactory has the steps that do each.</summary>
public enum StepKind
{
    /// <summary>Before the transaction, and kept whatever happens after: a prerequisite installed (its id in <see cref="PlannedStep.Package"/>).</summary>
    InstallPrerequisite,

    /// <summary>Setup's copy of itself, which Apps &amp; features runs to change or remove the app, and which rolls back.</summary>
    CacheSetup,

    /// <summary>The new version unpacked beside the installed one, each file checked.</summary>
    StageFiles,

    /// <summary>The app's API's service stopped, before its files and the database change.</summary>
    StopService,

    /// <summary>The MSI the installer from before this setup put here taken away, once, its place taken by this setup's install.</summary>
    RemoveMsi,

    /// <summary>The app's API's Windows service, made or set as it should be.</summary>
    Service,

    /// <summary>A postgres password typed (PostgreSQL installed by someone else) kept for this PC's administrators.</summary>
    KeepPostgresPassword,

    /// <summary>The app's role made, where it isn't there, and its password in the installing user's pgpass.conf.</summary>
    SetUpDatabase,

    /// <summary>The database made, where it isn't there, and the app's section in it, which its role owns and no other app's can open.</summary>
    MakeSection,

    /// <summary>The app's API's role, the one it reads the database as, and its settings: its key and that role's password.</summary>
    SetUpApi,

    /// <summary>That role let read the app's section of the database, and nothing else on the server.</summary>
    ReaderAccess,

    /// <summary>The database, or the app's section of a shared one, copied aside, to put back if the update fails.</summary>
    CopyDatabase,

    /// <summary>The database brought up to the new version by the new app (--update-database).</summary>
    UpdateDatabase,

    /// <summary>The new version swapped in for the installed one.</summary>
    SwapFolder,
    RemoveFolder,

    /// <summary>installation.ini beside the app and the app's API, and the install's registry values: the database's name.</summary>
    Settings,
    RemoveSettings,
    Shortcuts,
    RemoveShortcuts,
    UninstallEntry,
    RemoveUninstallEntry,
    RemoveService,
    FirewallRules,
    RemoveFirewallRules,
    StartService,

    /// <summary>The app's API answers /status as the new version: the last check before the install is kept.</summary>
    CheckApi,
    RemoveCachedSetup,
}

/// <summary>A step of the plan, with what the terminal says of it.</summary>
public sealed record PlannedStep(StepKind Kind, string Title, string? Package = null);

/// <summary>
/// An install worked out (the repository's docs/adr/0003): the prerequisites installed first, for good, then the steps of the transaction
/// that's put back as a whole if anything fails.
/// </summary>
public sealed record InstallPlan(
    SetupAction Action,
    InstallChoices Choices,
    IReadOnlyList<PlannedStep> Prerequisites,
    IReadOnlyList<PlannedStep> Steps);

/// <summary>
/// The steps of an install, in their order (the repository's docs/adr/0003), from what the PC has and what was chosen. The new version is
/// unpacked and the database brought up to it before the installed version is swapped out; the app's API is started and
/// checked last, and the install kept only once it answers as the new version.
/// </summary>
public static class InstallPlanRules
{
    public static InstallPlan For(Machine machine, SetupAction action, InstallChoices choices, InstallIdentity identity)
    {
        var needs = SetupPlanRules.Needs(machine, action, choices.Api, choices.MakesSection);
        var prerequisites = needs.Prerequisites
            .Where(id => SetupPlanRules.InstallsPrerequisite(needs, action, id))
            .Select(id => new PlannedStep(StepKind.InstallPrerequisite, $"Installing the {SetupPackages.NameOf(id)}", id))
            .ToList();
        return new InstallPlan(action, choices, prerequisites, [.. Steps(machine, action, choices, identity)]);
    }

    private static IEnumerable<PlannedStep> Steps(Machine machine, SetupAction action, InstallChoices choices, InstallIdentity identity)
    {
        var api = choices.Api;
        var version = machine.SetupVersion;
        switch (action)
        {
            case SetupAction.Uninstall:
                if (machine.HasApi)
                {
                    yield return Step(StepKind.StopService, $"Stopping the {identity.ApiTitle}");
                    yield return Step(StepKind.RemoveService, $"Removing the {identity.ApiTitle}'s Windows service");
                    yield return Step(StepKind.RemoveFirewallRules, "Removing its Windows Firewall rule");
                }

                if (machine.MsiProductCode is not null)
                {
                    yield return Step(StepKind.RemoveMsi, $"Removing {identity.AppName} {machine.InstalledVersion}, as its MSI installed it");
                }

                yield return Step(StepKind.RemoveFolder, $"Removing {identity.AppName}'s files");
                yield return Step(StepKind.RemoveShortcuts, "Removing its shortcuts");
                yield return Step(StepKind.RemoveSettings, "Removing its settings");
                yield return Step(StepKind.RemoveUninstallEntry, "Removing its entry in Apps & features");
                yield return Step(StepKind.RemoveCachedSetup, "Removing setup's copy of itself");
                yield break;

            case SetupAction.RemoveApi:
                yield return Step(StepKind.StopService, $"Stopping the {identity.ApiTitle}");
                yield return Step(StepKind.RemoveService, $"Removing the {identity.ApiTitle}'s Windows service");
                yield return Step(StepKind.RemoveFirewallRules, "Removing its Windows Firewall rule");
                yield return Step(StepKind.CacheSetup, "Keeping a copy of setup, for Apps & features");
                yield return Step(StepKind.StageFiles, $"Unpacking {identity.AppName} {version}, without the {identity.ApiTitle}");
                yield return Step(StepKind.SwapFolder, $"Putting {identity.AppName} {version} in place");
                yield return Step(StepKind.Settings, "Its settings");
                yield return Step(StepKind.UninstallEntry, "Its entry in Apps & features");
                yield break;
        }

        // Install, Update, AddApi, Repair: the new files beside the installed ones; the MSI's install taken over
        // first, as removing it removes the app's API's service by its name; the service made (Windows knows its account,
        // which the app's API's folder is given to, only once it's there); PostgreSQL set up for the user installing and
        // for the app's API where it isn't yet; the database copied aside and brought up to the new version by the new
        // app; then the swap, the settings, and the app's API started and checked.
        yield return Step(StepKind.CacheSetup, "Keeping a copy of setup, for Apps & features");
        yield return Step(StepKind.StageFiles, api ? $"Unpacking {identity.AppName} {version}, with the {identity.ApiTitle}" : $"Unpacking {identity.AppName} {version}");
        if (machine.HasApi)
        {
            yield return Step(StepKind.StopService, $"Stopping the {identity.ApiTitle}");
        }

        if (machine.MsiProductCode is not null)
        {
            yield return Step(StepKind.RemoveMsi, $"Taking the place of {identity.AppName} {machine.InstalledVersion}, installed by its MSI");
        }

        if (api)
        {
            yield return Step(StepKind.Service, $"The {identity.ApiTitle} as a Windows service");
        }

        if (action != SetupAction.Repair)
        {
            if (choices.PasswordSource is PasswordSource.Ask or PasswordSource.AskUnchecked && choices.PostgresPassword is not null)
            {
                yield return Step(StepKind.KeepPostgresPassword, "Keeping the postgres password for this PC's administrators");
            }

            if (SetupPlanRules.SetsUpDatabase(machine, action))
            {
                yield return Step(StepKind.SetUpDatabase, "Setting PostgreSQL up for the app, as this Windows user");
            }

            if (choices.MakesSection)
            {
                yield return Step(StepKind.MakeSection, $"Making {identity.AppName}'s section of the database {choices.Database}");
            }

            if (api && SetupPlanRules.SetsUpApi(machine))
            {
                yield return Step(StepKind.SetUpApi, $"Setting the {identity.ApiTitle} up: its key, and the role it reads the database as");
            }

            if (api && SetupPlanRules.LetsApiRead(machine, action, choices.MakesSection))
            {
                yield return Step(StepKind.ReaderAccess, $"Letting the {identity.ApiTitle} read {identity.AppName}'s data, and only that");
            }

            yield return Step(StepKind.CopyDatabase, identity.IsShared(choices.Database)
                ? $"Copying {identity.AppName}'s section of {choices.Database} aside, in case the update fails"
                : $"Copying {choices.Database} aside, in case the update fails");
            yield return Step(StepKind.UpdateDatabase, choices is { MoveFrom: { } from, MakesSection: true }
                ? $"Bringing {choices.Database} up to this version, with {identity.AppName}'s data from {from} where it's still there (a backup first)"
                : $"Bringing {choices.Database} up to this version (a backup first)");
        }

        yield return Step(StepKind.SwapFolder, $"Putting {identity.AppName} {version} in place");
        yield return Step(StepKind.Settings, "Its settings");
        yield return Step(StepKind.Shortcuts, "Start menu and Desktop shortcuts");
        yield return Step(StepKind.UninstallEntry, "Its entry in Apps & features");
        if (api)
        {
            yield return Step(StepKind.FirewallRules, $"Windows Firewall: port {identity.Port} for the shop's other PCs");
            yield return Step(StepKind.StartService, $"Starting the {identity.ApiTitle}");
            yield return Step(StepKind.CheckApi, $"Checking the {identity.ApiTitle} answers as {version}");
        }
    }

    /// <summary>What the transaction is called as it runs, after "::": what it does to the app.</summary>
    public static string Heading(SetupAction action, Machine machine, InstallIdentity identity) => action switch
    {
        SetupAction.Update when machine.InstalledComparedWithSetup() == 0 => $"Taking over {identity.AppName} {machine.SetupVersion} from its MSI",
        SetupAction.Update =>$"Updating {identity.AppName} {machine.InstalledVersion} to {machine.SetupVersion}",
        SetupAction.Repair => $"Repairing {identity.AppName} {machine.InstalledVersion}",
        SetupAction.Uninstall => $"Removing {identity.AppName} {machine.InstalledVersion}",
        SetupAction.AddApi => $"Making this PC the {identity.ApiTitle}'s",
        SetupAction.RemoveApi => $"Taking the {identity.ApiTitle} off this PC",
        _ => $"Installing {identity.AppName} {machine.SetupVersion}",
    };

    private static PlannedStep Step(StepKind kind, string title) => new(kind, title);
}
