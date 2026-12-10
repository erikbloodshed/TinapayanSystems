using Spectre.Console;
using TinapayanMMS.Setup.Core;

namespace TinapayanMMS.Setup;

/// <summary>
/// What setup asks, in the terminal (docs/adr/0029, 0031), in the order <see cref="SetupFlow.Next"/> says: the PC's role, what
/// to change, which MMS Server (found on the network or typed, checked, its fingerprint shown to compare), the postgres
/// password where someone else installed PostgreSQL (checked as it's typed), and what setup will do, to go ahead with.
/// </summary>
internal sealed class Questions(SetupFlow flow, IServerLookup servers, IPostgresPasswordCheck postgres, Func<SetupAnswers, InstallPlan> planFor)
{
    private const string Workstation = "A workstation: the app, reaching MMS Server on the server's PC";
    private const string ServersPc = "The server's PC: MMS Server, PostgreSQL 19 with pgAdmin, and the app (the shop's data is kept here)";
    private const string Another = "Another PC, by its name";

    private IReadOnlyList<ServerCheck>? found;

    /// <summary>The answers, or null when setup was told not to go ahead.</summary>
    public async Task<SetupAnswers?> AskAsync(CancellationToken ct)
    {
        var answers = new SetupAnswers();
        while (flow.Next(answers) is { } question)
        {
            answers = question switch
            {
                SetupQuestion.Role => await RoleAsync(answers, ct),
                SetupQuestion.Change => Change(answers),
                SetupQuestion.Server => await ServerAsync(answers, ct),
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

    private async Task<SetupAnswers> RoleAsync(SetupAnswers answers, CancellationToken ct)
    {
        Terminal.Part("What is this PC in the shop?");
        Terminal.Note("A shop has one server's PC, which keeps the shop's data, and any number of workstations.");
        var choice = AnsiConsole.Prompt(new SelectionPrompt<string>().AddChoices(Workstation, ServersPc));
        Terminal.Log($"   chose: {choice}");
        var role = choice == ServersPc ? PcRole.Server : PcRole.Workstation;
        if (role == PcRole.Server && flow.OtherServerNote(role, await FoundAsync(ct)) is { } note)
        {
            Terminal.Problem(note);
            if (!AnsiConsole.Confirm("   Make this PC the server's PC all the same?", defaultValue: false))
            {
                return answers;
            }
        }

        return answers with { Role = role };
    }

    private SetupAnswers Change(SetupAnswers answers)
    {
        Terminal.Part("TinapayanMMS is installed on this PC");
        Terminal.Note(flow.RoleNowText);
        var choices = flow.ChangeOptions.ToDictionary(action => $"{SetupFlow.Describe(action).Title}: {SetupFlow.Describe(action).Detail}");
        var choice = AnsiConsole.Prompt(new SelectionPrompt<string>().Title("   What's to change?").AddChoices(choices.Keys));
        Terminal.Log($"   chose: {choice}");
        return answers with { Change = choices[choice] };
    }

    private async Task<SetupAnswers> ServerAsync(SetupAnswers answers, CancellationToken ct)
    {
        Terminal.Part("Which MMS Server does this PC use?");
        var answered = (await FoundAsync(ct)).Where(server => server.Answered).ToList();
        ServerCheck check;
        if (flow.OnlyServer(answered) is { } only && AnsiConsole.Confirm($"   Use {only.Label}, at {only.Address}?"))
        {
            check = only;
        }
        else
        {
            var labels = answered.ToDictionary(server => $"{server.Label}, at {server.Address}");
            var choice = labels.Count == 0
                ? Another
                : AnsiConsole.Prompt(new SelectionPrompt<string>().Title("   These answered on the shop's network:").AddChoices([.. labels.Keys, Another]));
            if (choice != Another)
            {
                check = labels[choice];
            }
            else
            {
                if (labels.Count == 0)
                {
                    Terminal.Note("No MMS Server answered on the shop's network.");
                }

                var typed = AnsiConsole.Prompt(new TextPrompt<string>("   The server's PC's name (office-pc) or its address:")
                    .Validate(text => ServerAddressRules.TryNormalize(text, out _, out var problem) ? ValidationResult.Success() : ValidationResult.Error(problem!)));
                ServerAddressRules.TryNormalize(typed, out var address, out _);
                check = await AnsiConsole.Status().StartAsync($"Checking {address}…", _ => servers.CheckAsync(address!, null, ct));
            }
        }

        Terminal.Log($"   chose: {check.Address}");
        if (!check.Answered)
        {
            Terminal.Problem(check.Problem!);
            return AnsiConsole.Confirm("   Install anyway? The app will reach MMS Server at this address once it answers.", defaultValue: false)
                ? answers with { Server = check, InstallAnyway = true }
                : answers;
        }

        Terminal.Line($"{check.Label}", "answered");
        if (flow.VersionNote(check) is { } note)
        {
            Terminal.Problem(note);
        }

        Terminal.Note("Its certificate's fingerprint, as Settings → Server shows it on the server's PC:");
        Terminal.Note(check.Fingerprint ?? "");
        var trust = AnsiConsole.Confirm("   Trust this certificate? (Otherwise the app shows it at its first sign-in.)", defaultValue: true);
        return answers with { Server = check, TrustCertificate = trust };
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

        var result = await AnsiConsole.Status().StartAsync("Checking it with PostgreSQL…", _ => postgres.CheckAsync(flow.Machine, typed, ct));
        if (!result.Right)
        {
            Terminal.Problem(result.Problem ?? "PostgreSQL refused it.");
            return answers;
        }

        Terminal.Line("PostgreSQL took it", "right");
        return answers with { PostgresPassword = typed, PostgresPort = result.Port };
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

        if (plan.Choices.PostgresPort != PostgresPortRules.Default && plan.Prerequisites.Any(step => step.Package == SetupPackages.PostgreSql))
        {
            Terminal.Note($"PostgreSQL gets port {plan.Choices.PostgresPort}: something on this PC has 5432 already.");
        }

        Terminal.Note("If anything fails, setup puts TinapayanMMS and the shop's data back as they were.");
        return AnsiConsole.Confirm("\n   Go ahead?", defaultValue: true);
    }

    private async Task<IReadOnlyList<ServerCheck>> FoundAsync(CancellationToken ct) =>
        found ??= await AnsiConsole.Status().StartAsync("Looking for MMS Server on the shop's network…", _ => servers.FindAsync(ct));
}
