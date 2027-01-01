using Tinapayan.Shared.Setup;
using TinapayanMMS.Setup.Servers;

namespace TinapayanMMS.Setup;

/// <summary>How setup starts on a PC, from what's installed there.</summary>
public enum SetupStart
{
    FirstInstall,

    /// <summary>An older TinapayanMMS is installed (by an older setup, or the MSI): it's updated, asking nothing.</summary>
    Update,

    /// <summary>This setup is installed: run again, it offers what it can change.</summary>
    Change,
    Uninstall,

    /// <summary>A newer TinapayanMMS is installed: left alone.</summary>
    Newer,
}

/// <summary>What setup asks next.</summary>
public enum SetupQuestion
{
    /// <summary>A workstation, or the server's PC.</summary>
    Role,

    /// <summary>What to change, on a PC with this setup installed.</summary>
    Change,

    /// <summary>Which MMS Server the app reaches: found on the network, or typed, and checked.</summary>
    Server,

    /// <summary>The postgres account's password, where someone else installed PostgreSQL.</summary>
    PostgresPassword,

    /// <summary>The summary of what setup will do, to go ahead with.</summary>
    Confirm,
}

/// <summary>What was answered so far.</summary>
public sealed record SetupAnswers
{
    public PcRole? Role { get; init; }

    public SetupAction? Change { get; init; }

    /// <summary>The MMS Server chosen, as it was checked; one that didn't answer is taken only with <see cref="InstallAnyway"/>.</summary>
    public ServerCheck? Server { get; init; }

    public bool InstallAnyway { get; init; }

    /// <summary>The app trusts the checked server's certificate from the start, rather than asking at its first sign-in.</summary>
    public bool TrustCertificate { get; init; } = true;

    public string? PostgresPassword { get; init; }

    /// <summary>PostgreSQL took the typed password, on its port.</summary>
    public bool PostgresPasswordChecked { get; init; }

    public bool Confirmed { get; init; }
}

/// <summary>What a run with nobody to ask was given on its command line, for IT.</summary>
/// <param name="Role">"server" or "workstation" (--server, --workstation), or null.</param>
public sealed record UnattendedRequest(bool Uninstall, bool Repair, string? Role, string? ServerAddress, string? ServerFingerprint, string? PostgresPassword);

/// <summary>
/// What setup asks and decides on a PC (docs/adr/0029, 0031), without the terminal: how it starts from what's installed,
/// what it asks next, what it says, and what's chosen in the end, which <see cref="InstallPlanRules"/> makes a plan of.
/// TinapayanMMS.Setup asks the questions; a run for IT takes them from its command line.
/// </summary>
public sealed class SetupFlow(Machine machine, bool uninstall, InstallIdentity identity)
{
    public Machine Machine { get; } = machine;

    // The versions first: an older TinapayanMMS is updated, whichever installer put it there, its data copied aside and
    // brought up by setup; this setup's own version run again offers changes; the MSI's same version is taken over.
    public SetupStart Start { get; } = uninstall ? SetupStart.Uninstall
        : machine.InstalledVersion is null ? SetupStart.FirstInstall
        : machine.InstalledComparedWithSetup() switch
        {
            > 0 => SetupStart.Newer,
            < 0 => SetupStart.Update,
            _ => machine.SetupInstalled ? SetupStart.Change : SetupStart.Update,
        };

    public SetupAction Action(SetupAnswers answers) => Start switch
    {
        SetupStart.Update => SetupAction.Update,
        SetupStart.Change => answers.Change ?? SetupAction.Repair,
        SetupStart.Uninstall => SetupAction.Uninstall,
        _ => SetupAction.Install,
    };

    /// <summary>The PC's role once setup is done.</summary>
    public PcRole RoleAfter(SetupAnswers answers) =>
        SetupPlanRules.RoleAfter(Machine, Action(answers), answers.Role ?? PcRole.Workstation);

    public SetupNeeds Needs(SetupAnswers answers) => SetupPlanRules.Needs(Machine, RoleAfter(answers), MovesData(answers));

    private bool MovesData(SetupAnswers answers) => SetupPlanRules.MovesData(Machine, Action(answers), RoleAfter(answers), identity);

    /// <summary>What setup run again offers this PC.</summary>
    public IReadOnlyList<SetupAction> ChangeOptions =>
        Machine.InstalledRole == PcRole.Server
            ? [SetupAction.RemoveServer, SetupAction.Repair, SetupAction.Uninstall]
            : [SetupAction.AddServer, SetupAction.ChangeAddress, SetupAction.Repair, SetupAction.Uninstall];

    /// <summary>Setup asks which MMS Server the app on this PC reaches.</summary>
    public bool AsksServer(SetupAnswers answers) => Action(answers) switch
    {
        SetupAction.Install => RoleAfter(answers) == PcRole.Workstation,
        SetupAction.ChangeAddress or SetupAction.RemoveServer => true,
        _ => false,
    };

    /// <summary>Setup asks for the postgres password: someone else installed PostgreSQL here (docs/adr/0029).</summary>
    public bool AsksPostgresPassword(SetupAnswers answers) =>
        Action(answers) is SetupAction.Install or SetupAction.Update or SetupAction.AddServer && Needs(answers).AsksPassword;

    /// <summary>What's to be asked next, or null when setup has all it needs, or nothing to do (<see cref="SetupStart.Newer"/>).</summary>
    public SetupQuestion? Next(SetupAnswers answers)
    {
        if (Start == SetupStart.Newer)
        {
            return null;
        }

        if (Start == SetupStart.FirstInstall && answers.Role is null)
        {
            return SetupQuestion.Role;
        }

        if (Start == SetupStart.Change && answers.Change is null)
        {
            return SetupQuestion.Change;
        }

        if (AsksServer(answers) && !(answers.Server is { Answered: true } || (answers.Server is not null && answers.InstallAnyway)))
        {
            return SetupQuestion.Server;
        }

        if (AsksPostgresPassword(answers)
            && (answers.PostgresPassword is not { Length: > 0 } || (Needs(answers).Password == PasswordSource.Ask && !answers.PostgresPasswordChecked)))
        {
            return SetupQuestion.PostgresPassword;
        }

        return answers.Confirmed ? null : SetupQuestion.Confirm;
    }

    public string UpdateText => Machine.InstalledComparedWithSetup() == 0
        ? $"TinapayanMMS {Machine.SetupVersion} is installed on this computer. Setup restores it to this setup's version, keeping its settings."
        : $"TinapayanMMS {Machine.InstalledVersion} is installed on this computer. Setup updates it to {Machine.SetupVersion}, keeping its settings"
          + (Machine.InstalledRole == PcRole.Server ? ", MMS Server and the business's data." : " and the server it reaches.")
          + (MovesData(new SetupAnswers())
              ? $" The data moves into {identity.Database}, the one database the business's applications share, each in its own section; {identity.EarlierDatabase} is kept as it is, read-only."
              : "");

    public string NewerText =>
        $"TinapayanMMS {Machine.InstalledVersion} is installed on this computer, newer than this setup's {Machine.SetupVersion}. Run version {Machine.InstalledVersion}'s setup to change it, or uninstall it first from Settings > Apps.";

    public string RoleNowText => Machine.InstalledRole == PcRole.Server
        ? "This computer is the server's computer: it has MMS Server and the business's data."
        : $"This computer is a workstation. Its application reaches MMS Server at {Machine.ServerAddress ?? ServerAddressRules.OnThisPc}.";

    /// <summary>What a choice of setup run again is called, and what it does.</summary>
    public static (string Title, string Detail) Describe(SetupAction action) => action switch
    {
        SetupAction.AddServer => ("Make this computer the server's computer", "MMS Server, PostgreSQL 19 and pgAdmin are installed on this computer, and the business's data is kept here."),
        SetupAction.RemoveServer => ("Remove the server role from this computer", "MMS Server is removed from this computer; the business's data stays in PostgreSQL, and the application reaches the new server's computer."),
        SetupAction.ChangeAddress => ("Change the server's address", "The application on this computer reaches MMS Server on another computer."),
        SetupAction.Repair => ("Repair", "Every file of TinapayanMMS restored as installed, its settings kept."),
        SetupAction.Uninstall => ("Uninstall", "TinapayanMMS is removed. PostgreSQL, .NET and the business's data stay."),
        _ => (action.ToString(), ""),
    };

    /// <summary>The checked server's version isn't this setup's: the app and MMS Server work together on one version.</summary>
    public string? VersionNote(ServerCheck? server) =>
        server is { Answered: true, Version: { } version } && Version.TryParse(version, out var theirs)
        && Version.TryParse(Machine.SetupVersion, out var mine) && theirs != mine
            ? theirs < mine
                ? $"That MMS Server is version {version}, older than this setup's {Machine.SetupVersion}: update the server's computer to {Machine.SetupVersion} too."
                : $"That MMS Server is version {version}, newer than this setup's {Machine.SetupVersion}: install version {version}'s setup here instead."
            : null;

    /// <summary>Another PC answers as MMS Server already, and this one is to be the server's.</summary>
    public string? OtherServerNote(PcRole? role, IReadOnlyList<ServerCheck> found) =>
        role == PcRole.Server && found.FirstOrDefault(server => server.Answered && !IsThisPc(server.Name)) is { } other
            ? $"MMS Server already answers on {other.Name}. A business has one server's computer: choose this only to move the server here."
            : null;

    /// <summary>The one server found, other than this PC, which a workstation takes without asking twice.</summary>
    public ServerCheck? OnlyServer(IReadOnlyList<ServerCheck> found) =>
        found.Where(server => server.Answered && !IsThisPc(server.Name)).ToList() is [var only] ? only : null;

    /// <summary>
    /// What's answered already where the setup of all the business's apps runs this one (the repository's docs/adr/0012): on a first install
    /// the PC's role; an update, gone ahead with there.
    /// </summary>
    public SetupAnswers Told(UnattendedRequest request) => Start switch
    {
        SetupStart.FirstInstall => new SetupAnswers
        {
            Role = request.Role switch { "server" => PcRole.Server, "workstation" => PcRole.Workstation, _ => null },
        },
        _ => new SetupAnswers { Confirmed = Start == SetupStart.Update },
    };

    /// <summary>
    /// A run with nobody to ask (docs/adr/0029): what the questions would have asked comes from the command line, or from
    /// what's installed. Whatever it lacks stops it before anything changes, saying which (setup ends with 1603).
    /// </summary>
    public string? Unattended(UnattendedRequest request, out SetupAnswers answers)
    {
        answers = new SetupAnswers { Confirmed = true };
        PcRole? given = null;
        if (request.Role is { Length: > 0 } named)
        {
            given = string.Equals(named, "server", StringComparison.OrdinalIgnoreCase) ? PcRole.Server
                : string.Equals(named, "workstation", StringComparison.OrdinalIgnoreCase) ? PcRole.Workstation
                : null;
            if (given is null)
            {
                return $"\"{named}\" is not a role: give --server or --workstation <the server's computer>.";
            }
        }

        if (Start == SetupStart.Newer)
        {
            return NewerText;
        }

        // What to do: a repair, a change of role on a PC with this setup, an update, or a first install as the role given.
        if (Start == SetupStart.Change)
        {
            answers = answers with
            {
                Change = given is { } wanted && wanted != Machine.InstalledRole
                    ? wanted == PcRole.Server ? SetupAction.AddServer : SetupAction.RemoveServer
                    : request.ServerAddress is { Length: > 0 } && Machine.InstalledRole == PcRole.Workstation ? SetupAction.ChangeAddress
                    : SetupAction.Repair,
            };
        }
        else if (Start == SetupStart.FirstInstall)
        {
            answers = answers with { Role = given ?? PcRole.Workstation };
        }

        // The server's address: the one given, or, on a workstation, the one installed. A workstation's first one must be given.
        if (request.ServerAddress is { Length: > 0 } typed)
        {
            if (!ServerAddressRules.TryNormalize(typed, out var address, out var problem))
            {
                return $"--workstation {typed}: {problem}";
            }

            answers = answers with { Server = new ServerCheck(address, ServerCheck.NameIn(address), null, request.ServerFingerprint, null) };
        }
        else if (AsksServer(answers))
        {
            return "A workstation needs MMS Server's address: give --workstation <the server's computer>, such as --workstation office-pc.";
        }

        if (AsksPostgresPassword(answers))
        {
            if (request.PostgresPassword is not { Length: > 0 } password)
            {
                return "PostgreSQL 19 was installed on this computer by another person: give its postgres account's password, --postgres-password.";
            }

            if (PostgresInstallRules.PasswordProblem(password) is { } problem)
            {
                return problem;
            }

            answers = answers with { PostgresPassword = password };
        }

        return null;
    }

    /// <summary>
    /// What's chosen in the end, for the plan: the address the app reaches and the fingerprint it trusts, the postgres
    /// password (made here where setup installs PostgreSQL), whether PostgreSQL's port is taken where setup is to install
    /// it.
    /// </summary>
    public InstallChoices Choose(SetupAnswers answers, ISetupHost host)
    {
        var action = Action(answers);
        var role = RoleAfter(answers);
        var needs = Needs(answers);
        var database = SetupPlanRules.DatabaseAfter(Machine, identity);
        var installsPostgres = SetupPlanRules.InstallsPrerequisite(needs, action, SetupPackages.PostgreSql);
        var server = role == PcRole.Server;

        // The address the app on this PC reaches: its own on the server's PC, the one chosen, or the one it has.
        var chosen = answers.Server?.Address;
        var onThisPc = ServerAddressRules.ForPc("localhost", identity.Port);
        var address = server ? onThisPc : chosen ?? Machine.ServerAddress ?? onThisPc;
        var fingerprint = chosen is not null
            ? answers.Server is { Answered: true } && answers.TrustCertificate ? answers.Server.Fingerprint : null
            : ServerAddressRules.Same(address, Machine.ServerAddress ?? "") ? Machine.ServerFingerprint : null;

        return new InstallChoices
        {
            ServerAddress = address,
            ServerFingerprint = server ? null : fingerprint,
            Database = database,
            MoveFrom = identity.IsShared(database) ? identity.EarlierDatabase : null,
            MovesData = MovesData(answers),
            PasswordSource = needs.Password,
            PostgresPassword = needs.Password switch
            {
                PasswordSource.Generate when installsPostgres => PasswordGenerator.New(),
                PasswordSource.Ask or PasswordSource.AskUnchecked => answers.PostgresPassword,
                _ => null,
            },
            PostgresPortTaken = installsPostgres && !host.IsPortFree(PostgresPortRules.Default),
        };
    }

    private bool IsThisPc(string name) =>
        string.Equals(name, Machine.ComputerName, StringComparison.OrdinalIgnoreCase)
        || string.Equals(name, "localhost", StringComparison.OrdinalIgnoreCase);
}
