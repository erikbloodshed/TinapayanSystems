namespace TinapayanRMS.Setup.Core;

/// <summary>What's chosen for an install, once setup has asked all it asks.</summary>
public sealed record InstallChoices
{
    /// <summary>The database the app and the Recipe API open on this PC: installation.ini's, beside each.</summary>
    public string Database { get; init; } = InstallIdentity.Shop.Database;

    /// <summary>This PC runs the Recipe API, for the shop's other apps.</summary>
    public bool RecipeApi { get; init; }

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

    /// <summary>Setup's copy of itself, which Apps &amp; features runs to change or remove TinapayanRMS, and which rolls back.</summary>
    CacheSetup,

    /// <summary>The new version unpacked beside the installed one, each file checked.</summary>
    StageFiles,

    /// <summary>The Recipe API's service stopped, before its files and the database change.</summary>
    StopService,

    /// <summary>The MSI the installer from before this setup put here taken away, once, its place taken by this setup's install.</summary>
    RemoveMsi,

    /// <summary>The Recipe API's Windows service, made or set as it should be.</summary>
    Service,

    /// <summary>A postgres password typed (PostgreSQL installed by someone else) kept for this PC's administrators.</summary>
    KeepPostgresPassword,

    /// <summary>The tinapayanrms role made, where it isn't there, and its password in the installing user's pgpass.conf.</summary>
    SetUpDatabase,

    /// <summary>The Recipe API's role, the one it reads the database as, and its settings: its key and that role's password.</summary>
    SetUpRecipeApi,

    /// <summary>The database copied aside, to put back if the update fails.</summary>
    CopyDatabase,

    /// <summary>The database brought up to the new version by the new app (--update-database).</summary>
    UpdateDatabase,

    /// <summary>The new version swapped in for the installed one.</summary>
    SwapFolder,
    RemoveFolder,

    /// <summary>installation.ini beside the app and the Recipe API, and the install's registry values: the database's name.</summary>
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

    /// <summary>The Recipe API answers /status as the new version: the last check before the install is kept.</summary>
    CheckRecipeApi,
    RemoveCachedSetup,
}

/// <summary>A step of the plan, with what the terminal says of it.</summary>
public sealed record PlannedStep(StepKind Kind, string Title, string? Package = null);

/// <summary>
/// An install worked out (docs/adr/0023): the prerequisites installed first, for good, then the steps of the transaction
/// that's put back as a whole if anything fails.
/// </summary>
public sealed record InstallPlan(
    SetupAction Action,
    InstallChoices Choices,
    IReadOnlyList<PlannedStep> Prerequisites,
    IReadOnlyList<PlannedStep> Steps);

/// <summary>
/// The steps of an install, in their order (docs/adr/0023), from what the PC has and what was chosen. The new version is
/// unpacked and the database brought up to it before the installed version is swapped out; the Recipe API is started and
/// checked last, and the install kept only once it answers as the new version.
/// </summary>
public static class InstallPlanRules
{
    public static InstallPlan For(Machine machine, SetupAction action, InstallChoices choices, InstallIdentity identity)
    {
        var needs = SetupPlanRules.Needs(machine, action, choices.RecipeApi);
        var prerequisites = needs.Prerequisites
            .Where(id => SetupPlanRules.InstallsPrerequisite(needs, action, id))
            .Select(id => new PlannedStep(StepKind.InstallPrerequisite, $"Installing the {SetupPackages.NameOf(id)}", id))
            .ToList();
        return new InstallPlan(action, choices, prerequisites, [.. Steps(machine, action, choices, identity)]);
    }

    private static IEnumerable<PlannedStep> Steps(Machine machine, SetupAction action, InstallChoices choices, InstallIdentity identity)
    {
        var api = choices.RecipeApi;
        var version = machine.SetupVersion;
        switch (action)
        {
            case SetupAction.Uninstall:
                if (machine.HasRecipeApi)
                {
                    yield return Step(StepKind.StopService, "Stopping the Recipe API");
                    yield return Step(StepKind.RemoveService, "Removing the Recipe API's Windows service");
                    yield return Step(StepKind.RemoveFirewallRules, "Removing its Windows Firewall rule");
                }

                if (machine.MsiProductCode is not null)
                {
                    yield return Step(StepKind.RemoveMsi, $"Removing TinapayanRMS {machine.InstalledVersion}, as its MSI installed it");
                }

                yield return Step(StepKind.RemoveFolder, "Removing TinapayanRMS's files");
                yield return Step(StepKind.RemoveShortcuts, "Removing its shortcuts");
                yield return Step(StepKind.RemoveSettings, "Removing its settings");
                yield return Step(StepKind.RemoveUninstallEntry, "Removing its entry in Apps & features");
                yield return Step(StepKind.RemoveCachedSetup, "Removing setup's copy of itself");
                yield break;

            case SetupAction.RemoveRecipeApi:
                yield return Step(StepKind.StopService, "Stopping the Recipe API");
                yield return Step(StepKind.RemoveService, "Removing the Recipe API's Windows service");
                yield return Step(StepKind.RemoveFirewallRules, "Removing its Windows Firewall rule");
                yield return Step(StepKind.CacheSetup, "Keeping a copy of setup, for Apps & features");
                yield return Step(StepKind.StageFiles, $"Unpacking TinapayanRMS {version}, without the Recipe API");
                yield return Step(StepKind.SwapFolder, $"Putting TinapayanRMS {version} in place");
                yield return Step(StepKind.Settings, "Its settings");
                yield return Step(StepKind.UninstallEntry, "Its entry in Apps & features");
                yield break;
        }

        // Install, Update, AddRecipeApi, Repair: the new files beside the installed ones; the MSI's install taken over
        // first, as removing it removes the Recipe API's service by its name; the service made (Windows knows its account,
        // which the Recipe API's folder is given to, only once it's there); PostgreSQL set up for the user installing and
        // for the Recipe API where it isn't yet; the database copied aside and brought up to the new version by the new
        // app; then the swap, the settings, and the Recipe API started and checked.
        yield return Step(StepKind.CacheSetup, "Keeping a copy of setup, for Apps & features");
        yield return Step(StepKind.StageFiles, api ? $"Unpacking TinapayanRMS {version}, with the Recipe API" : $"Unpacking TinapayanRMS {version}");
        if (machine.HasRecipeApi)
        {
            yield return Step(StepKind.StopService, "Stopping the Recipe API");
        }

        if (machine.MsiProductCode is not null)
        {
            yield return Step(StepKind.RemoveMsi, $"Taking the place of TinapayanRMS {machine.InstalledVersion}, installed by its MSI");
        }

        if (api)
        {
            yield return Step(StepKind.Service, "The Recipe API as a Windows service");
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

            if (api && SetupPlanRules.SetsUpRecipeApi(machine))
            {
                yield return Step(StepKind.SetUpRecipeApi, "Setting the Recipe API up: its key, and the role it reads the database as");
            }

            yield return Step(StepKind.CopyDatabase, $"Copying {choices.Database} aside, in case the update fails");
            yield return Step(StepKind.UpdateDatabase, $"Bringing {choices.Database} up to this version (a backup first)");
        }

        yield return Step(StepKind.SwapFolder, $"Putting TinapayanRMS {version} in place");
        yield return Step(StepKind.Settings, "Its settings");
        yield return Step(StepKind.Shortcuts, "Start menu and Desktop shortcuts");
        yield return Step(StepKind.UninstallEntry, "Its entry in Apps & features");
        if (api)
        {
            yield return Step(StepKind.FirewallRules, $"Windows Firewall: port {identity.Port} for the shop's other PCs");
            yield return Step(StepKind.StartService, "Starting the Recipe API");
            yield return Step(StepKind.CheckRecipeApi, $"Checking the Recipe API answers as {version}");
        }
    }

    /// <summary>What the transaction is called as it runs, after "::": what it does to TinapayanRMS.</summary>
    public static string Heading(SetupAction action, Machine machine) => action switch
    {
        SetupAction.Update when machine.InstalledComparedWithSetup() == 0 => $"Taking over TinapayanRMS {machine.SetupVersion} from its MSI",
        SetupAction.Update =>$"Updating TinapayanRMS {machine.InstalledVersion} to {machine.SetupVersion}",
        SetupAction.Repair => $"Repairing TinapayanRMS {machine.InstalledVersion}",
        SetupAction.Uninstall => $"Removing TinapayanRMS {machine.InstalledVersion}",
        SetupAction.AddRecipeApi => "Making this PC the Recipe API's",
        SetupAction.RemoveRecipeApi => "Taking the Recipe API off this PC",
        _ => $"Installing TinapayanRMS {machine.SetupVersion}",
    };

    private static PlannedStep Step(StepKind kind, string title) => new(kind, title);
}
