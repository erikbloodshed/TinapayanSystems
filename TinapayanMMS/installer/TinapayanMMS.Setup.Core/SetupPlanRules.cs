namespace TinapayanMMS.Setup.Core;

/// <summary>What setup does to the PC, chosen on its pages or given on its command line.</summary>
public enum SetupAction
{
    /// <summary>A first install.</summary>
    Install,

    /// <summary>A newer TinapayanMMS over the one installed, its role and server kept.</summary>
    Update,

    /// <summary>The PC becomes the server's: MMS Server, and PostgreSQL if it hasn't got it.</summary>
    AddServer,

    /// <summary>MMS Server is taken off the PC; the shop's data stays in PostgreSQL.</summary>
    RemoveServer,

    /// <summary>The app on a workstation is pointed at another MMS Server.</summary>
    ChangeAddress,

    /// <summary>Every file of TinapayanMMS put back as installed.</summary>
    Repair,

    Uninstall,
}

/// <summary>Where the postgres account's password comes from, on the server's PC (docs/adr/0029).</summary>
public enum PasswordSource
{
    /// <summary>None is needed: a workstation, or MMS Server set up already with PostgreSQL there.</summary>
    None,

    /// <summary>The one kept on this PC, by an earlier setup or Setup-Server.ps1; also for PostgreSQL installed again.</summary>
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
    /// <summary>Whether a page asks for the password.</summary>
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

/// <summary>What was chosen on setup's pages (or its command line), for <see cref="SetupPlanRules.Variables"/>.</summary>
public sealed record SetupChoices
{
    public SetupAction Action { get; init; }

    public PcRole Role { get; init; }

    /// <summary>The address the app reaches MMS Server at; on the server's PC, its own.</summary>
    public string? ServerAddress { get; init; }

    /// <summary>The server certificate's fingerprint the app trusts from the start, or null for it to ask.</summary>
    public string? ServerFingerprint { get; init; }

    /// <summary>The postgres password typed, or the one setup made.</summary>
    public string? PostgresPassword { get; init; }

    /// <summary>The port PostgreSQL is installed on, or the one it was found answering on.</summary>
    public int? PostgresPort { get; init; }

    /// <summary>The tinapayanmms role's password from the installing user's own pgpass.conf, if it has it.</summary>
    public string? RolePassword { get; init; }
}

/// <summary>A variable of the setup's bundle (installer/Bundle/Bundle.wxs). A secret one is hidden from Burn's log.</summary>
public sealed record SetupVariable(string Name, string Value, bool Secret = false);

/// <summary>
/// What setup does, from what the PC has and what was chosen (docs/adr/0029): the packages it installs, whether the
/// postgres password is asked, made or kept, and the bundle's variables, which become the MSI's properties.
/// </summary>
public static class SetupPlanRules
{
    // The bundle's variables (installer/Bundle/Bundle.wxs).
    public const string RoleVariable = "Role";
    public const string ServerAddressVariable = "ServerAddress";
    public const string ServerFingerprintVariable = "ServerFingerprint";
    public const string PostgresPasswordVariable = "PostgresPassword";
    public const string PostgresInstallPasswordVariable = "PostgresInstallPassword";
    public const string PostgresPortVariable = "PostgresPort";
    public const string RolePasswordVariable = "RolePassword";
    public const string ServerSetupVariable = "ServerSetup";

    /// <summary>What the PC lacks to be <paramref name="role"/>, and where postgres's password comes from.</summary>
    public static SetupNeeds Needs(Machine machine, PcRole role)
    {
        var server = role == PcRole.Server;
        var postgres = server && !machine.PostgresInstalled;
        return new SetupNeeds(
            WebView2: !machine.WebView2,
            DotNetRuntime: !machine.DotNetRuntime,
            AspNetCoreRuntime: server && !machine.AspNetCoreRuntime,
            PostgreSql: postgres,
            Password: PasswordFor(machine, server),
            SetupServerAgain: postgres && machine.ServerConfigured);
    }

    private static PasswordSource PasswordFor(Machine machine, bool server) =>
        (server, machine.PostgresInstalled) switch
        {
            (false, _) => PasswordSource.None,
            (true, true) when machine.ServerConfigured => PasswordSource.None,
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

    /// <summary>The bundle's variables for the action: an empty one leaves the MSI's property as it would be without it.</summary>
    public static IReadOnlyList<SetupVariable> Variables(Machine machine, SetupChoices choices)
    {
        var role = RoleAfter(machine, choices.Action, choices.Role);
        var needs = Needs(machine, role);
        var server = role == PcRole.Server;

        // The address: the one chosen, the server's own on its PC, or else the one installed, which the MSI keeps.
        var address = choices.ServerAddress
            ?? (server && choices.Action is SetupAction.Install or SetupAction.AddServer ? ServerAddressRules.OnThisPc : null);
        var fingerprint = address is null ? null : choices.ServerFingerprint;

        var installing = needs.PostgreSql && choices.Action is SetupAction.Install or SetupAction.Update or SetupAction.AddServer;
        var typedForMsi = needs.Password == PasswordSource.Ask ? choices.PostgresPassword : null;
        var forPostgresInstall = installing && needs.Password is PasswordSource.Generate or PasswordSource.AskUnchecked
            ? choices.PostgresPassword
            : null;

        return
        [
            new SetupVariable(RoleVariable, role.ToString()),
            new SetupVariable(ServerAddressVariable, address ?? ""),
            new SetupVariable(ServerFingerprintVariable, fingerprint ?? ""),
            new SetupVariable(PostgresPasswordVariable, typedForMsi ?? "", Secret: true),
            new SetupVariable(PostgresInstallPasswordVariable, forPostgresInstall ?? "", Secret: true),
            new SetupVariable(PostgresPortVariable, choices.PostgresPort is { } port && (installing || typedForMsi is not null) ? port.ToString(System.Globalization.CultureInfo.InvariantCulture) : ""),
            new SetupVariable(RolePasswordVariable, server ? choices.RolePassword ?? "" : "", Secret: true),
            new SetupVariable(ServerSetupVariable, installing && needs.SetupServerAgain ? "1" : ""),
        ];
    }
}
