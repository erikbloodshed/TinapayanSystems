using Spectre.Console;

namespace Tinapayan.Shared.Setup.Terminal;

/// <summary>
/// What setup asks, in the terminal (the repository's docs/adr/0003), in the order <see cref="SetupFlow.Next"/> says: on a first install
/// the database's name and whether this PC runs the app's API; run again, what to change; the postgres password where
/// someone else installed PostgreSQL (checked as it's typed); and what setup will do, to go ahead with.
/// </summary>
internal sealed class Questions(SetupFlow flow, IPostgresPasswordCheck postgres, Func<SetupAnswers, InstallPlan> planFor)
{
    /// <summary>The answers, or null when setup was told not to go ahead.</summary>
    public async Task<SetupAnswers?> AskAsync(CancellationToken ct)
    {
        var answers = new SetupAnswers();
        while (flow.Next(answers) is { } question)
        {
            answers = question switch
            {
                SetupQuestion.Database => Database(answers),
                SetupQuestion.Api => Api(answers),
                SetupQuestion.Change => Change(answers),
                SetupQuestion.PostgresPassword => await PostgresPasswordAsync(answers, ct),
                _ => Confirm(answers) ? answers with { Confirmed = true } : null!,
            };
            if (answers is null)
            {
                return null;
            }
        }

        return answers;
    }

    private SetupAnswers Database(SetupAnswers answers)
    {
        Terminal.Part("The database");
        Terminal.Note($"The app{(flow.Identity.OffersApi ? $" and the {flow.Identity.ApiTitle}" : "")} keep{(flow.Identity.OffersApi ? "" : "s")} the shop's {flow.Identity.App.Keeps} in a PostgreSQL database of this name.");
        var typed = AnsiConsole.Prompt(new TextPrompt<string>("   Its name:").DefaultValue(flow.DefaultDatabase)
            .Validate(text => flow.DatabaseProblem(new SetupAnswers { Database = text }) is { } problem ? ValidationResult.Error(problem) : ValidationResult.Success()));
        Terminal.Log($"   chose: {SetupPlanRules.CleanDatabaseName(typed)}");
        return answers with { Database = typed };
    }

    private SetupAnswers Api(SetupAnswers answers)
    {
        Terminal.Part($"The {flow.Identity.ApiTitle}");
        Terminal.Note($"Only on the PC that holds the database: it serves the {flow.Identity.App.Api!.Serves} to the shop's other apps,");
        Terminal.Note("on its other PCs, as a Windows service.");
        var chosen = AnsiConsole.Confirm($"   Does this PC run the {flow.Identity.ApiTitle}?", defaultValue: false);
        Terminal.Log($"   chose: {(chosen ? "the Recipe API" : "no Recipe API")}");
        return answers with { Api = chosen };
    }

    private SetupAnswers Change(SetupAnswers answers)
    {
        Terminal.Part($"{flow.Identity.AppName} is installed on this PC");
        Terminal.Note(flow.NowText);
        var choices = flow.ChangeOptions.ToDictionary(action => $"{flow.Describe(action).Title}: {flow.Describe(action).Detail}");
        var choice = AnsiConsole.Prompt(new SelectionPrompt<string>().Title("   What's to change?").AddChoices(choices.Keys));
        Terminal.Log($"   chose: {choice}");
        return answers with { Change = choices[choice] };
    }

    private async Task<SetupAnswers> PostgresPasswordAsync(SetupAnswers answers, CancellationToken ct)
    {
        Terminal.Part("PostgreSQL's postgres password");
        Terminal.Note("PostgreSQL 19 was installed on this PC before. Setup needs its postgres account's password, chosen when it was");
        Terminal.Note("installed, once: it's kept for this PC's administrators alone, so no setup asks for it again.");
        var typed = AnsiConsole.Prompt(new TextPrompt<string>("   The postgres account's password:").Secret()
            .Validate(text => PostgresInstallRules.PasswordProblem(text) is { } problem ? ValidationResult.Error(problem) : ValidationResult.Success()));
        if (flow.Needs(answers).Password == PasswordSource.AskUnchecked)
        {
            return answers with { PostgresPassword = typed };
        }

        var result = await AnsiConsole.Status().StartAsync("Checking it with PostgreSQL…", _ => postgres.CheckAsync(flow.Machine.PostgresFolder, typed, ct));
        if (!result.Right)
        {
            Terminal.Problem(result.Problem ?? "PostgreSQL refused it.");
            return answers;
        }

        Terminal.Line("PostgreSQL took it", "right");
        return answers with { PostgresPassword = typed, PostgresPasswordChecked = true };
    }

    private bool Confirm(SetupAnswers answers)
    {
        var plan = planFor(answers);
        Terminal.Part("Setup will");
        foreach (var prerequisite in plan.Prerequisites)
        {
            Terminal.Line(prerequisite.Title);
        }

        foreach (var step in plan.Steps)
        {
            Terminal.Line(step.Title);
        }

        if (plan.Choices.PasswordSource == PasswordSource.Generate && plan.Prerequisites.Any(step => step.Package == SetupPackages.PostgreSql))
        {
            Terminal.Note("Setup makes PostgreSQL's postgres password, keeps it for this PC's administrators, and shows it at the end.");
        }

        Terminal.Note($"If anything fails, setup puts {flow.Identity.AppName} and the shop's data back as they were.");
        return AnsiConsole.Confirm("\n   Go ahead?", defaultValue: true);
    }
}
