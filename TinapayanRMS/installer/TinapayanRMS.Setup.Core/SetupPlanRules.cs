namespace TinapayanRMS.Setup.Core;

/// <summary>What setup does to the PC, chosen as it asks or given on its command line.</summary>
public enum SetupAction
{
    /// <summary>A first install.</summary>
    Install,

    /// <summary>A newer TinapayanRMS over the one installed, its database and Recipe API kept.</summary>
    Update,

    /// <summary>The PC runs the Recipe API too, for the shop's other apps.</summary>
    AddRecipeApi,

    /// <summary>The Recipe API is taken off the PC; the app and its database stay.</summary>
    RemoveRecipeApi,

    /// <summary>Every file of TinapayanRMS put back as installed.</summary>
    Repair,

    Uninstall,
}

/// <summary>Where the postgres account's password comes from (docs/adr/0023).</summary>
public enum PasswordSource
{
    /// <summary>None is needed: PostgreSQL is set up for the app, as this Windows user, and for the Recipe API if it's wanted.</summary>
    None,

    /// <summary>The one kept on this PC, by an earlier setup; also for PostgreSQL installed again.</summary>
    Kept,

    /// <summary>PostgreSQL isn't installed: setup makes the password, keeps it, then installs PostgreSQL with it.</summary>
    Generate,

    /// <summary>PostgreSQL was installed by someone else: asked once, checked against it, then kept.</summary>
    Ask,

    /// <summary>
    /// PostgreSQL 19 was uninstalled but its data folder left, which keeps the password it had: asked, and checked only
    /// once PostgreSQL is installed again on that folder.
    /// </summary>
    AskUnchecked,
}

/// <summary>What the PC lacks for TinapayanRMS (and the Recipe API, if it's wanted), and where PostgreSQL's password comes from.</summary>
public sealed record SetupNeeds(
    bool WebView2,
    bool DotNetRuntime,
    bool AspNetCoreRuntime,
    bool PostgreSql,
    PasswordSource Password)
{
    /// <summary>Whether setup asks for the password.</summary>
    public bool AsksPassword => Password is PasswordSource.Ask or PasswordSource.AskUnchecked;

    /// <summary>The prerequisites missing, in the order they're installed.</summary>
    public IReadOnlyList<string> Prerequisites =>
    [
        .. WebView2 ? [SetupPackages.WebView2] : Array.Empty<string>(),
        .. DotNetRuntime ? [SetupPackages.DotNetRuntime] : Array.Empty<string>(),
        .. AspNetCoreRuntime ? [SetupPackages.AspNetCoreRuntime] : Array.Empty<string>(),
        .. PostgreSql ? [SetupPackages.PostgreSql] : Array.Empty<string>(),
    ];
}

/// <summary>
/// What setup does, from what the PC has and what was chosen (docs/adr/0023): the prerequisites it installs, what it sets
/// up in PostgreSQL, and whether the postgres password is asked, made or kept.
/// </summary>
public static class SetupPlanRules
{
    /// <summary>
    /// What the PC lacks to run TinapayanRMS, with the Recipe API or without, and where postgres's password comes from for
    /// <paramref name="action"/>.
    /// </summary>
    public static SetupNeeds Needs(Machine machine, SetupAction action, bool recipeApi) => new(
        WebView2: !machine.WebView2,
        DotNetRuntime: !machine.DotNetRuntime,
        AspNetCoreRuntime: recipeApi && !machine.AspNetCoreRuntime,
        PostgreSql: !machine.PostgresInstalled,
        Password: PasswordFor(machine, action, recipeApi));

    /// <summary>
    /// The tinapayanrms role is to be made, and its password put in the installing user's pgpass.conf: PostgreSQL is being
    /// installed (again), with no role in it yet, or a first install's user has none. An update by a user with none leaves
    /// the database to the app as it opens, as the role is there (made by another Windows user, whose password it keeps),
    /// and setup asks no postgres password for nothing it could do (docs/adr/0023).
    /// </summary>
    public static bool SetsUpDatabase(Machine machine, SetupAction action) =>
        !machine.PostgresInstalled || (action == SetupAction.Install && !machine.RolePasswordKnown);

    /// <summary>The Recipe API's role and settings are to be made: it isn't set up, or PostgreSQL is being installed (again).</summary>
    public static bool SetsUpRecipeApi(Machine machine) => !machine.PostgresInstalled || !machine.RecipeApiConfigured;

    // The postgres account is needed to make a role: where nothing's left to make, none is asked.
    private static PasswordSource PasswordFor(Machine machine, SetupAction action, bool recipeApi) =>
        action is SetupAction.Repair or SetupAction.RemoveRecipeApi or SetupAction.Uninstall
        || (!SetsUpDatabase(machine, action) && !(recipeApi && SetsUpRecipeApi(machine))) ? PasswordSource.None
        : machine.PostgresPasswordKept ? PasswordSource.Kept
        : machine.PostgresInstalled ? PasswordSource.Ask
        : machine.PostgresDataLeft ? PasswordSource.AskUnchecked
        : PasswordSource.Generate;

    /// <summary>Whether the PC runs the Recipe API once an action is done.</summary>
    public static bool RecipeApiAfter(Machine machine, SetupAction action, bool chosen) => action switch
    {
        SetupAction.Install => chosen,
        SetupAction.AddRecipeApi => true,
        SetupAction.RemoveRecipeApi => false,
        _ => machine.HasRecipeApi,
    };

    /// <summary>
    /// Whether a prerequisite is installed by this action: one the PC lacks, by an action that installs. Setup never
    /// uninstalls one (docs/adr/0023).
    /// </summary>
    public static bool InstallsPrerequisite(SetupNeeds needs, SetupAction action, string packageId) =>
        action is SetupAction.Install or SetupAction.Update or SetupAction.AddRecipeApi && needs.Prerequisites.Contains(packageId);

    /// <summary>A typed database's name as it's taken: trimmed and lower-cased, as the app takes one (DatabaseNameRules).</summary>
    public static string CleanDatabaseName(string typed) => typed.Trim().ToLowerInvariant();

    /// <summary>
    /// The ends the app's backups give their scratch databases (a restore's, a restore's set-aside, a proof's), as the app's
    /// DatabaseNameRules has them: Setup.Tests checks the two lists are the same.
    /// </summary>
    public static IReadOnlyList<string> ScratchSuffixes { get; } = ["_restoring", "_replaced", "_proving"];

    /// <summary>The starts of the tests' and the benchmarks' databases, which the app's lists leave out: as DatabaseNameRules's.</summary>
    public static IReadOnlyList<string> TestPrefixes { get; } = ["tinapayanrms_test_", "tinapayanrms_bench_"];

    /// <summary>
    /// Whether a name is the one setup gives the copy of the shop's database it keeps while it updates
    /// (&lt;database&gt;_setup_&lt;date&gt;_&lt;time&gt;, CopyDatabaseStep's), which the app's lists leave out as
    /// DatabaseNameRules.IsSetupCopy has it: Setup.Tests checks the two agree.
    /// </summary>
    public static bool IsSetupCopy(string name)
    {
        // _setup_, then the date and time it was made: yyyyMMdd_HHmmss, 22 characters in all.
        if (name.Length < 22)
        {
            return false;
        }

        var end = name.AsSpan(name.Length - 22);
        return end.StartsWith("_setup_", StringComparison.OrdinalIgnoreCase) && !end[7..15].ContainsAnyExceptInRange('0', '9')
            && end[15] == '_' && !end[16..].ContainsAnyExceptInRange('0', '9');
    }

    /// <summary>
    /// Why a database's name (<see cref="CleanDatabaseName"/>) can't be taken, or null when it can, as the app's own rule
    /// has it (DatabaseNameRules): lower-case letters, digits and _, not starting with a digit, at most 53, none of
    /// PostgreSQL's own, and none the app's backups or tests keep for themselves.
    /// </summary>
    public static string? DatabaseNameProblem(string name) =>
        name.Length == 0 ? "Type the database's name."
        : name.Length > 53 ? "A database's name is at most 53 letters long."
        : !name.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '_') || char.IsAsciiDigit(name[0])
            ? "A database's name is lower-case letters, digits and _ only, and doesn't start with a digit."
        : name is "postgres" or "template0" or "template1" ? $"{name} is PostgreSQL's own database."
        : ScratchSuffixes.Any(suffix => name.EndsWith(suffix, StringComparison.Ordinal))
            ? $"{name} is a name the app's backups keep for their own copies: choose another."
        : IsSetupCopy(name) ? $"{name} is a name setup keeps for the copy it makes while it updates: choose another."
        : TestPrefixes.Any(prefix => name.StartsWith(prefix, StringComparison.Ordinal))
            ? $"{name} starts as the app's tests' databases do, which the app keeps out of its lists: choose another."
        : null;
}
