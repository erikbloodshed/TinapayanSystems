using Tinapayan.Shared.Setup;

namespace TinapayanMMS.Setup;

/// <summary>What setup does to the PC, chosen as it asks or given on its command line.</summary>
public enum SetupAction
{
    /// <summary>A first install.</summary>
    Install,

    /// <summary>A newer TinapayanMMS over the one installed, its role and server kept.</summary>
    Update,

    /// <summary>The PC becomes the server's: MMS Server, and PostgreSQL if it hasn't got it.</summary>
    AddServer,

    /// <summary>MMS Server is taken off the PC; the business's data stays in PostgreSQL.</summary>
    RemoveServer,

    /// <summary>The app on a workstation is pointed at another MMS Server.</summary>
    ChangeAddress,

    /// <summary>Every file of TinapayanMMS put back as installed.</summary>
    Repair,

    Uninstall,
}

/// <summary>What the PC lacks for its role, and where PostgreSQL's password comes from.</summary>
/// <param name="SetupServerAgain">
/// MMS Server was set up here, but PostgreSQL is gone: it's installed again and MMS Server set up in it again.
/// </param>
public sealed record SetupNeeds(
    bool WebView2,
    bool DotNetRuntime,
    bool AspNetCoreRuntime,
    bool PostgreSql,
    PasswordSource Password,
    bool SetupServerAgain)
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
/// What setup does, from what the PC has and what was chosen (docs/adr/0029, 0031): the prerequisites it installs, and
/// whether the postgres password is asked, made or kept.
/// </summary>
public static class SetupPlanRules
{
    /// <summary>
    /// The business's data is to move out of the database MMS had to itself, into the one the business's apps share (the repository's
    /// docs/adr/0004): MMS Server is set up on the first, and this action updates it. A database of any other name is one
    /// the business chose (Setup-Server.ps1), and stays.
    /// </summary>
    public static bool MovesData(Machine machine, SetupAction action, PcRole role, InstallIdentity identity) =>
        role == PcRole.Server && machine.ServerConfigured
        && action is SetupAction.Install or SetupAction.Update or SetupAction.AddServer
        && DatabaseAfter(machine, identity) != (machine.DatabaseName ?? identity.EarlierDatabase);

    /// <summary>The database MMS Server keeps the business's data in once setup is done: the one the apps share, or one the business chose.</summary>
    public static string DatabaseAfter(Machine machine, InstallIdentity identity) =>
        machine is { ServerConfigured: true, DatabaseName: { } chosen } && chosen != identity.EarlierDatabase ? chosen : identity.Database;

    /// <summary>What the PC lacks to be <paramref name="role"/>, and where postgres's password comes from.</summary>
    /// <param name="movesData"><see cref="MovesData"/>: postgres makes the database the data moves into.</param>
    public static SetupNeeds Needs(Machine machine, PcRole role, bool movesData = false)
    {
        var server = role == PcRole.Server;
        var postgres = server && !machine.PostgresInstalled;
        return new SetupNeeds(
            WebView2: !machine.WebView2,
            DotNetRuntime: !machine.DotNetRuntime,
            AspNetCoreRuntime: server && !machine.AspNetCoreRuntime,
            PostgreSql: postgres,
            Password: PasswordFor(machine, server, movesData),
            SetupServerAgain: postgres && machine.ServerConfigured);
    }

    private static PasswordSource PasswordFor(Machine machine, bool server, bool movesData) =>
        (server, machine.PostgresInstalled) switch
        {
            (false, _) => PasswordSource.None,
            (true, true) when machine.ServerConfigured && !movesData => PasswordSource.None,
            (true, _) when machine.PostgresPasswordKept => PasswordSource.Kept,
            (true, true) => PasswordSource.Ask,
            (true, false) when machine.PostgresDataLeft => PasswordSource.AskUnchecked,
            (true, false) => PasswordSource.Generate,
        };

    /// <summary>The role an action leaves the PC in.</summary>
    public static PcRole RoleAfter(Machine machine, SetupAction action, PcRole chosen) => action switch
    {
        SetupAction.Install => chosen,
        SetupAction.AddServer => PcRole.Server,
        SetupAction.RemoveServer or SetupAction.ChangeAddress => PcRole.Workstation,
        _ => machine.InstalledRole,
    };

    /// <summary>
    /// Whether a prerequisite is installed by this action: one the PC lacks for its role, by an action that installs.
    /// Setup never uninstalls one (docs/adr/0029).
    /// </summary>
    public static bool InstallsPrerequisite(SetupNeeds needs, SetupAction action, string packageId) =>
        action is SetupAction.Install or SetupAction.Update or SetupAction.AddServer && needs.Prerequisites.Contains(packageId);
}
