namespace TinapayanRMS.Setup.Core;

/// <summary>How setup starts on a PC, from what's installed there.</summary>
public enum SetupStart
{
    FirstInstall,

    /// <summary>An older TinapayanRMS is installed (by an older setup, or the MSI): it's updated, asking nothing.</summary>
    Update,

    /// <summary>This setup's version is installed by setup: run again, it offers what it can change.</summary>
    Change,
    Uninstall,

    /// <summary>A newer TinapayanRMS is installed: left alone.</summary>
    Newer,
}

/// <summary>What setup asks next.</summary>
public enum SetupQuestion
{
    /// <summary>The database the app and the Recipe API open, on a first install.</summary>
    Database,

    /// <summary>Whether this PC runs the Recipe API, on a first install.</summary>
    RecipeApi,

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

    public bool? RecipeApi { get; init; }

    public SetupAction? Change { get; init; }

    public string? PostgresPassword { get; init; }

    /// <summary>The typed postgres password was checked against this PC's PostgreSQL 19, and it let setup in.</summary>
    public bool PostgresPasswordChecked { get; init; }

    public bool Confirmed { get; init; }
}

/// <summary>What a run with nobody to ask was given on its command line, for IT.</summary>
/// <param name="RecipeApi">--recipe-api (true), --no-recipe-api (false), or neither (null).</param>
public sealed record UnattendedRequest(bool Uninstall, bool Repair, string? Database, bool? RecipeApi, string? PostgresPassword);

/// <summary>
/// What setup asks and decides on a PC (docs/adr/0023), without the terminal: how it starts from what's installed, what it
/// asks next, what it says, and what's chosen in the end, which <see cref="InstallPlanRules"/> makes a plan of.
/// TinapayanRMS.Setup asks the questions; a run for IT takes them from its command line.
/// </summary>
public sealed class SetupFlow(Machine machine, bool uninstall, InstallIdentity identity)
{
    public Machine Machine { get; } = machine;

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

    /// <summary>Whether the PC runs the Recipe API once setup is done.</summary>
    public bool RecipeApiAfter(SetupAnswers answers) =>
        SetupPlanRules.RecipeApiAfter(Machine, Action(answers), answers.RecipeApi ?? false);

    /// <summary>The database the app and the Recipe API open once setup is done: the one chosen on a first install, else the one installed.</summary>
    public string DatabaseAfter(SetupAnswers answers) =>
        Start != SetupStart.FirstInstall ? InstalledDatabase
        : answers.Database is { } typed ? SetupPlanRules.CleanDatabaseName(typed)
        : DefaultDatabase;

    /// <summary>Why the database's name typed can't be taken, or null (none typed yet included): it's asked again.</summary>
    public static string? DatabaseProblem(SetupAnswers answers) =>
        answers.Database is { } typed ? SetupPlanRules.DatabaseNameProblem(SetupPlanRules.CleanDatabaseName(typed)) : null;

    /// <summary>Why the postgres password typed can't be taken, or null (none typed yet included): it's asked again.</summary>
    public static string? PostgresPasswordProblem(SetupAnswers answers) =>
        answers.PostgresPassword is { } typed ? PostgresInstallRules.PasswordProblem(typed) : null;

    /// <summary>The database a first install offers: the one installed here before, if any, or the app's own.</summary>
    public string DefaultDatabase => Machine.DatabaseName is { Length: > 0 } before ? before : identity.Database;

    private string InstalledDatabase => Machine.DatabaseName is { Length: > 0 } installed ? installed : identity.Database;

    public SetupNeeds Needs(SetupAnswers answers) => SetupPlanRules.Needs(Machine, Action(answers), RecipeApiAfter(answers));

    /// <summary>What setup run again offers this PC.</summary>
    public IReadOnlyList<SetupAction> ChangeOptions =>
        Machine.HasRecipeApi
            ? [SetupAction.RemoveRecipeApi, SetupAction.Repair, SetupAction.Uninstall]
            : [SetupAction.AddRecipeApi, SetupAction.Repair, SetupAction.Uninstall];

    /// <summary>Setup asks for the postgres password: someone else installed PostgreSQL here, and there's a role to make (docs/adr/0023).</summary>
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

        if (Start == SetupStart.FirstInstall && answers.RecipeApi is null)
        {
            return SetupQuestion.RecipeApi;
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
        ? $"TinapayanRMS {Machine.SetupVersion} is installed on this PC. Setup puts it back as this setup has it, keeping its settings."
        : $"TinapayanRMS {Machine.InstalledVersion} is installed on this PC. Setup updates it to {Machine.SetupVersion}, keeping its settings, "
          + $"its database ({InstalledDatabase})" + (Machine.HasRecipeApi ? " and the Recipe API." : ".");

    public string NewerText =>
        $"TinapayanRMS {Machine.InstalledVersion} is installed on this PC, newer than this setup's {Machine.SetupVersion}. Run version {Machine.InstalledVersion}'s setup to change it, or uninstall it first from Settings > Apps.";

    public string NowText => Machine.HasRecipeApi
        ? $"This PC runs the app on the database {InstalledDatabase}, and the Recipe API for the shop's other apps."
        : $"This PC runs the app on the database {InstalledDatabase}.";

    /// <summary>What a choice of setup run again is called, and what it does.</summary>
    public static (string Title, string Detail) Describe(SetupAction action) => action switch
    {
        SetupAction.AddRecipeApi => ("Add the Recipe API", "The shop's other apps on its other PCs read the recipes, prices and costs from this PC."),
        SetupAction.RemoveRecipeApi => ("Remove the Recipe API", "The shop's other apps stop reading the recipes from this PC; the app and its data stay."),
        SetupAction.Repair => ("Repair", "Every file of TinapayanRMS put back as installed, its settings kept."),
        SetupAction.Uninstall => ("Uninstall", "TinapayanRMS goes. PostgreSQL, .NET, the database and the backups stay."),
        _ => (action.ToString(), ""),
    };

    /// <summary>
    /// A run with nobody to ask (docs/adr/0023): what the questions would have asked comes from the command line, or from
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
            if (SetupPlanRules.DatabaseNameProblem(database) is { } problem)
            {
                return $"--database {named}: {problem}";
            }

            if (Start != SetupStart.FirstInstall && !string.Equals(database, InstalledDatabase, StringComparison.Ordinal))
            {
                return $"TinapayanRMS is installed on the database {InstalledDatabase}, which setup keeps: leave out --database, or give that one.";
            }

            answers = answers with { Database = database };
        }

        // What to do: a repair, the Recipe API added or taken off on a PC with this setup, an update, or a first install.
        if (Start == SetupStart.Change)
        {
            answers = answers with
            {
                Change = request.RecipeApi is { } wanted && wanted != Machine.HasRecipeApi
                    ? wanted ? SetupAction.AddRecipeApi : SetupAction.RemoveRecipeApi
                    : SetupAction.Repair,
            };
        }
        else if (Start == SetupStart.FirstInstall)
        {
            answers = answers with { Database = answers.Database ?? DefaultDatabase, RecipeApi = request.RecipeApi ?? false };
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
    // something else. --repair is for this setup's version installed; an update keeps the Recipe API as it is.
    private string? Problem(UnattendedRequest request)
    {
        var switchText = request.RecipeApi == true ? "--recipe-api" : "--no-recipe-api";
        var changesApi = request.RecipeApi is { } wanted && wanted != Machine.HasRecipeApi;
        return Start switch
        {
            SetupStart.Uninstall when request.Repair => "--repair and --uninstall: give one of them.",
            SetupStart.Update when request.Repair =>
                $"TinapayanRMS {Machine.InstalledVersion} is installed on this PC, older than this setup's {Machine.SetupVersion}: setup updates it. Leave out --repair.",
            SetupStart.FirstInstall when request.Repair => "TinapayanRMS isn't installed on this PC, so there's nothing to repair: leave out --repair.",
            SetupStart.Change when request.Repair && changesApi =>
                $"--repair puts TinapayanRMS back as it is, {(Machine.HasRecipeApi ? "with" : "without")} the Recipe API: give --repair or {switchText}, not both.",
            SetupStart.Update when changesApi =>
                $"An update keeps the Recipe API as it is on this PC ({(Machine.HasRecipeApi ? "there" : "not there")}): leave out {switchText}, and run setup again with it once the update is done.",
            _ => null,
        };
    }

    /// <summary>
    /// What's chosen in the end, for the plan: the database, the Recipe API or not, the postgres password (made here where
    /// setup installs PostgreSQL), and whether PostgreSQL's port is free for it.
    /// </summary>
    public InstallChoices Choose(SetupAnswers answers, ISetupHost host)
    {
        var action = Action(answers);
        var needs = Needs(answers);
        var installsPostgres = SetupPlanRules.InstallsPrerequisite(needs, action, SetupPackages.PostgreSql);
        return new InstallChoices
        {
            Database = DatabaseAfter(answers),
            RecipeApi = RecipeApiAfter(answers),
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
