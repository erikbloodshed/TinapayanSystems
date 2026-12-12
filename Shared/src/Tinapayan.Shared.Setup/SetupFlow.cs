namespace Tinapayan.Shared.Setup;

/// <summary>How setup starts on a PC, from what's installed there.</summary>
public enum SetupStart
{
    FirstInstall,

    /// <summary>An older the app is installed (by an older setup, or the MSI): it's updated, asking nothing.</summary>
    Update,

    /// <summary>This setup's version is installed by setup: run again, it offers what it can change.</summary>
    Change,
    Uninstall,

    /// <summary>A newer the app is installed: left alone.</summary>
    Newer,
}

/// <summary>What setup asks next.</summary>
public enum SetupQuestion
{
    /// <summary>The database the app and the app's API open, on a first install.</summary>
    Database,

    /// <summary>Whether this PC runs the app's API, on a first install.</summary>
    Api,

    /// <summary>What to change, on a PC with this setup installed.</summary>
    Change,

    /// <summary>The postgres account's password, where someone else installed PostgreSQL.</summary>
    PostgresPassword,

    /// <summary>The summary of what setup will do, to go ahead with.</summary>
    Confirm,
}

/// <summary>What was answered so far.</summary>
public sealed record SetupAnswers
{
    public string? Database { get; init; }

    public bool? Api { get; init; }

    public SetupAction? Change { get; init; }

    public string? PostgresPassword { get; init; }

    /// <summary>The typed postgres password was checked against this PC's PostgreSQL 19, and it let setup in.</summary>
    public bool PostgresPasswordChecked { get; init; }

    public bool Confirmed { get; init; }
}

/// <summary>What a run with nobody to ask was given on its command line, for IT.</summary>
/// <param name="Api">The API's switch (true), its --no- one (false), or neither (null).</param>
public sealed record UnattendedRequest(bool Uninstall, bool Repair, string? Database, bool? Api, string? PostgresPassword);

/// <summary>
/// What setup asks and decides on a PC (the repository's docs/adr/0003), without the terminal: how it starts from what's installed, what it
/// asks next, what it says, and what's chosen in the end, which <see cref="InstallPlanRules"/> makes a plan of.
/// Tinapayan.Shared.Setup.Terminal asks the questions; a run for IT takes them from its command line.
/// </summary>
public sealed class SetupFlow(Machine machine, bool uninstall, InstallIdentity identity)
{
    public Machine Machine { get; } = machine;

    /// <summary>The install it's about: the app's names on this PC.</summary>
    public InstallIdentity Identity { get; } = identity;

    public SetupStart Start { get; } = uninstall ? SetupStart.Uninstall
        : machine.InstalledVersion is not null && machine.InstalledComparedWithSetup() > 0 ? SetupStart.Newer
        : machine.SetupInstalled && machine.InstalledComparedWithSetup() == 0 ? SetupStart.Change
        : machine.InstalledVersion is not null ? SetupStart.Update
        : SetupStart.FirstInstall;

    public SetupAction Action(SetupAnswers answers) => Start switch
    {
        SetupStart.Update => SetupAction.Update,
        SetupStart.Change => answers.Change ?? SetupAction.Repair,
        SetupStart.Uninstall => SetupAction.Uninstall,
        _ => SetupAction.Install,
    };

    /// <summary>Whether the PC runs the app's API once setup is done.</summary>
    public bool ApiAfter(SetupAnswers answers) =>
        SetupPlanRules.ApiAfter(Machine, Action(answers), answers.Api ?? false);

    /// <summary>The database the app and the app's API open once setup is done: the one chosen on a first install, else the one installed.</summary>
    public string DatabaseAfter(SetupAnswers answers) =>
        Start != SetupStart.FirstInstall ? SharedInPlaceOfEarlier(InstalledDatabase)
        : answers.Database is { } typed ? SetupPlanRules.CleanDatabaseName(typed)
        : DefaultDatabase;

    // The database the app had to itself is left for the one the shop's apps share, its data moved in; any other name is
    // one the shop chose, and stays.
    private string SharedInPlaceOfEarlier(string database) => database == Identity.EarlierDatabase ? Identity.Database : database;

    // Whether the database, or the app's section in it, is to be made.
    private bool MakesSection(SetupAnswers answers) => SetupPlanRules.MakesSection(Machine, Action(answers), Identity, DatabaseAfter(answers));

    /// <summary>Why the database's name typed can't be taken, or null (none typed yet included): it's asked again.</summary>
    public string? DatabaseProblem(SetupAnswers answers) =>
        answers.Database is { } typed ? DatabaseProblem(SetupPlanRules.CleanDatabaseName(typed)) : null;

    private string? DatabaseProblem(string database) =>
        database == Identity.EarlierDatabase
            ? $"{database} is the database {Identity.AppName} had to itself: setup moves what's in it into {Identity.Database}, which the shop's apps share. Choose {Identity.Database}, or another name."
            : SetupPlanRules.DatabaseNameProblem(Identity.App, database);

    /// <summary>Why the postgres password typed can't be taken, or null (none typed yet included): it's asked again.</summary>
    public static string? PostgresPasswordProblem(SetupAnswers answers) =>
        answers.PostgresPassword is { } typed ? PostgresInstallRules.PasswordProblem(typed) : null;

    /// <summary>The database a first install offers: the one installed here before, if any, or the app's own.</summary>
    public string DefaultDatabase => Machine.DatabaseName is { Length: > 0 } before ? SharedInPlaceOfEarlier(before) : Identity.Database;

    // An install whose database's name nothing recorded had the app's own.
    private string InstalledDatabase => Machine.DatabaseName is { Length: > 0 } installed ? installed : Identity.EarlierDatabase ?? Identity.Database;

    public SetupNeeds Needs(SetupAnswers answers) => SetupPlanRules.Needs(Machine, Action(answers), ApiAfter(answers), MakesSection(answers));

    /// <summary>What setup run again offers this PC.</summary>
    public IReadOnlyList<SetupAction> ChangeOptions =>
        !Identity.OffersApi ? [SetupAction.Repair, SetupAction.Uninstall]
            : Machine.HasApi ? [SetupAction.RemoveApi, SetupAction.Repair, SetupAction.Uninstall]
            : [SetupAction.AddApi, SetupAction.Repair, SetupAction.Uninstall];

    /// <summary>Setup asks for the postgres password: someone else installed PostgreSQL here, and there's a role to make (the repository's docs/adr/0003).</summary>
    public bool AsksPostgresPassword(SetupAnswers answers) => Needs(answers).AsksPassword;

    /// <summary>What's to be asked next, or null when setup has all it needs, or nothing to do (<see cref="SetupStart.Newer"/>).</summary>
    public SetupQuestion? Next(SetupAnswers answers)
    {
        if (Start == SetupStart.Newer)
        {
            return null;
        }

        if (Start == SetupStart.FirstInstall && (answers.Database is null || DatabaseProblem(answers) is not null))
        {
            return SetupQuestion.Database;
        }

        if (Start == SetupStart.FirstInstall && Identity.OffersApi && answers.Api is null)
        {
            return SetupQuestion.Api;
        }

        if (Start == SetupStart.Change && answers.Change is null)
        {
            return SetupQuestion.Change;
        }

        if (AsksPostgresPassword(answers)
            && (answers.PostgresPassword is not { Length: > 0 } || PostgresPasswordProblem(answers) is not null
                || (Needs(answers).Password == PasswordSource.Ask && !answers.PostgresPasswordChecked)))
        {
            return SetupQuestion.PostgresPassword;
        }

        return answers.Confirmed ? null : SetupQuestion.Confirm;
    }

    public string UpdateText => Machine.InstalledComparedWithSetup() == 0
        ? $"{Identity.AppName} {Machine.SetupVersion} is installed on this PC. Setup puts it back as this setup has it, keeping its settings." + MoveText
        : $"{Identity.AppName} {Machine.InstalledVersion} is installed on this PC. Setup updates it to {Machine.SetupVersion}, keeping its settings, "
          + $"its database ({InstalledDatabase})" + (Machine.HasApi ? $" and the {Identity.ApiTitle}." : ".") + MoveText;

    // Said only where an update moves the data.
    private string MoveText => InstalledDatabase == Identity.EarlierDatabase
        ? $" The data moves into {Identity.Database}, the one database the shop's apps share, each in its own section; {InstalledDatabase} is kept as it is, read-only."
        : "";

    public string NewerText =>
        $"{Identity.AppName} {Machine.InstalledVersion} is installed on this PC, newer than this setup's {Machine.SetupVersion}. Run version {Machine.InstalledVersion}'s setup to change it, or uninstall it first from Settings > Apps.";

    public string NowText => Machine.HasApi
        ? $"This PC runs the app on the database {InstalledDatabase}, and the {Identity.ApiTitle} for the shop's other apps."
        : $"This PC runs the app on the database {InstalledDatabase}.";

    /// <summary>What a choice of setup run again is called, and what it does.</summary>
    public (string Title, string Detail) Describe(SetupAction action) => action switch
    {
        SetupAction.AddApi => ($"Add the {Identity.ApiTitle}", $"The shop's other apps on its other PCs read the {Identity.App.Api?.Serves} from this PC."),
        SetupAction.RemoveApi => ($"Remove the {Identity.ApiTitle}", $"The shop's other apps stop reading the {Identity.App.Api?.Serves} from this PC; the app and its data stay."),
        SetupAction.Repair => ("Repair", $"Every file of {Identity.AppName} put back as installed, its settings kept."),
        SetupAction.Uninstall => ("Uninstall", $"{Identity.AppName} goes. PostgreSQL, .NET, the database and the backups stay."),
        _ => (action.ToString(), ""),
    };

    /// <summary>
    /// A run with nobody to ask (the repository's docs/adr/0003): what the questions would have asked comes from the command line, or from
    /// what's installed. Whatever it lacks stops it before anything changes, saying which (setup ends with 1603).
    /// </summary>
    public string? Unattended(UnattendedRequest request, out SetupAnswers answers)
    {
        answers = new SetupAnswers { Confirmed = true };
        if (Start == SetupStart.Newer)
        {
            return NewerText;
        }

        if (Problem(request) is { } refused)
        {
            return refused;
        }

        // The database: a first install's own, or the one installed, which only the app's Settings → Databases changes.
        if (request.Database is { Length: > 0 } named)
        {
            var database = SetupPlanRules.CleanDatabaseName(named);
            var isInstalled = Start != SetupStart.FirstInstall && (database == InstalledDatabase || database == SharedInPlaceOfEarlier(InstalledDatabase));
            if (!isInstalled && DatabaseProblem(database) is { } problem)
            {
                return $"--database {named}: {problem}";
            }

            if (Start != SetupStart.FirstInstall && !isInstalled)
            {
                return $"{Identity.AppName} is installed on the database {InstalledDatabase}, which setup keeps: leave out --database, or give that one.";
            }

            answers = answers with { Database = database };
        }

        // What to do: a repair, the app's API added or taken off on a PC with this setup, an update, or a first install.
        if (Start == SetupStart.Change)
        {
            answers = answers with
            {
                Change = request.Api is { } wanted && wanted != Machine.HasApi
                    ? wanted ? SetupAction.AddApi : SetupAction.RemoveApi
                    : SetupAction.Repair,
            };
        }
        else if (Start == SetupStart.FirstInstall)
        {
            answers = answers with { Database = answers.Database ?? DefaultDatabase, Api = request.Api ?? false };
        }

        if (AsksPostgresPassword(answers))
        {
            if (request.PostgresPassword is not { Length: > 0 } password)
            {
                return "PostgreSQL 19 was installed on this PC by someone else: give its postgres account's password, --postgres-password.";
            }

            if (PostgresInstallRules.PasswordProblem(password) is { } problem)
            {
                return problem;
            }

            answers = answers with { PostgresPassword = password };
        }

        return null;
    }

    // A switch this PC's setup can't do, refused rather than left out: IT's run would otherwise end well, having done
    // something else. --repair is for this setup's version installed; an update keeps the app's API as it is.
    private string? Problem(UnattendedRequest request)
    {
        var switchText = $"--{(request.Api == true ? "" : "no-")}{Identity.App.Api?.Switch}";
        var changesApi = request.Api is { } wanted && wanted != Machine.HasApi;
        return Start switch
        {
            SetupStart.Uninstall when request.Repair => "--repair and --uninstall: give one of them.",
            SetupStart.Update when request.Repair =>
                $"{Identity.AppName} {Machine.InstalledVersion} is installed on this PC, older than this setup's {Machine.SetupVersion}: setup updates it. Leave out --repair.",
            SetupStart.FirstInstall when request.Repair => $"{Identity.AppName} isn't installed on this PC, so there's nothing to repair: leave out --repair.",
            SetupStart.Change when request.Repair && changesApi =>
                $"--repair puts {Identity.AppName} back as it is, {(Machine.HasApi ? "with" : "without")} the {Identity.ApiTitle}: give --repair or {switchText}, not both.",
            SetupStart.Update when changesApi =>
                $"An update keeps the {Identity.ApiTitle} as it is on this PC ({(Machine.HasApi ? "there" : "not there")}): leave out {switchText}, and run setup again with it once the update is done.",
            _ => null,
        };
    }

    /// <summary>
    /// What's chosen in the end, for the plan: the database, the app's API or not, the postgres password (made here where
    /// setup installs PostgreSQL), and whether PostgreSQL's port is free for it.
    /// </summary>
    public InstallChoices Choose(SetupAnswers answers, ISetupHost host)
    {
        var action = Action(answers);
        var needs = Needs(answers);
        var installsPostgres = SetupPlanRules.InstallsPrerequisite(needs, action, SetupPackages.PostgreSql);
        var database = DatabaseAfter(answers);
        return new InstallChoices
        {
            Database = database,
            MoveFrom = Identity.IsShared(database) ? Identity.EarlierDatabase : null,
            MakesSection = MakesSection(answers),
            Api = ApiAfter(answers),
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
}
