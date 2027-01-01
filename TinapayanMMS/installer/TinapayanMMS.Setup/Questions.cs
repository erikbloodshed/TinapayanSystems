using Spectre.Console;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Terminal;
using TinapayanMMS.Setup.Servers;

namespace TinapayanMMS.Setup;

/// <summary>
/// What setup asks, in the terminal (docs/adr/0029, 0031), in the order <see cref="SetupFlow.Next"/> says: the PC's role, what
/// to change, which MMS Server (found on the network or typed, checked, its fingerprint shown to compare), the postgres
/// password where someone else installed PostgreSQL (checked as it's typed), and what setup will do, to go ahead with.
/// </summary>
internal sealed class Questions(SetupFlow flow, IServerLookup servers, IPostgresPasswordCheck postgres, Func<SetupAnswers, InstallPlan> planFor,
    string? toldServer = null)
{
    private const string Workstation = "A workstation: the application, reaching MMS Server on the server's computer";
    private const string ServersPc = "The server's computer: MMS Server, PostgreSQL 19 with pgAdmin, and the application (the business's data is kept here)";
    private const string Another = "Another computer, by its name";

    private IReadOnlyList<ServerCheck>? found;

    // The server's PC as the setup of all the business's apps was told it: tried first, once.
    private string? told = toldServer;

    /// <summary>The answers, from those there are already (<paramref name="answers"/>), or null when setup was told not to go ahead.</summary>
    public async Task<SetupAnswers?> AskAsync(SetupAnswers answers, CancellationToken ct)
    {
        if (answers.Role is { } role && !await TakesRoleAsync(role, ct))
        {
            answers = answers with { Role = null };
        }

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
        Terminal.Part("What is this computer in the business?");
        Terminal.Note("A business has one server's computer, which keeps the business's data, and any number of workstations.");
        var choice = AnsiConsole.Prompt(new SelectionPrompt<string>().AddChoices(Workstation, ServersPc));
        Terminal.Log($"   chose: {choice}");
        var role = choice == ServersPc ? PcRole.Server : PcRole.Workstation;
        return await TakesRoleAsync(role, ct) ? answers with { Role = role } : answers;
    }

    // A second server's PC is one too many, unless the server is moving: said before it's taken.
    private async Task<bool> TakesRoleAsync(PcRole role, CancellationToken ct)
    {
        if (role != PcRole.Server || flow.OtherServerNote(role, await FoundAsync(ct)) is not { } note)
        {
            return true;
        }

        Terminal.Problem(note);
        return AnsiConsole.Confirm("   Make this computer the server's computer all the same?", defaultValue: false);
    }

    private SetupAnswers Change(SetupAnswers answers)
    {
        Terminal.Part("TinapayanMMS is installed on this computer");
        Terminal.Note(flow.RoleNowText);
        var choices = flow.ChangeOptions.ToDictionary(action => $"{SetupFlow.Describe(action).Title}: {SetupFlow.Describe(action).Detail}");
        var choice = AnsiConsole.Prompt(new SelectionPrompt<string>().Title("   What is to change?").AddChoices(choices.Keys));
        Terminal.Log($"   chose: {choice}");
        return answers with { Change = choices[choice] };
    }

    private async Task<SetupAnswers> ServerAsync(SetupAnswers answers, CancellationToken ct)
    {
        Terminal.Part("Which MMS Server does this computer use?");
        var toldFirst = ServerAddressRules.TryNormalize(told, out var toldAddress, out _) ? toldAddress : null;
        told = null;
        var answered = toldFirst is null ? (await FoundAsync(ct)).Where(server => server.Answered).ToList() : [];
        ServerCheck check;
        if (toldFirst is not null)
        {
            check = await AnsiConsole.Status().StartAsync(Markup.Escape($"Checking {toldFirst}…"), _ => servers.CheckAsync(toldFirst, null, ct));
        }
        else if (flow.OnlyServer(answered) is { } only && AnsiConsole.Confirm($"   Use {only.Label}, at {only.Address}?"))
        {
            check = only;
        }
        else
        {
            var labels = answered.ToDictionary(server => $"{server.Label}, at {server.Address}");
            var choice = labels.Count == 0
                ? Another
                : AnsiConsole.Prompt(new SelectionPrompt<string>().Title("   These answered on the business's network:").AddChoices([.. labels.Keys, Another]));
            if (choice != Another)
            {
                check = labels[choice];
            }
            else
            {
                if (labels.Count == 0)
                {
                    Terminal.Note("No MMS Server answered on the business's network.");
                }

                var typed = AnsiConsole.Prompt(new TextPrompt<string>("   The server's computer's name (office-pc) or its address:")
                    .Validate(text => ServerAddressRules.TryNormalize(text, out _, out var problem) ? ValidationResult.Success() : ValidationResult.Error(Markup.Escape(problem!))));
                ServerAddressRules.TryNormalize(typed, out var address, out _);
                check = await AnsiConsole.Status().StartAsync(Markup.Escape($"Checking {address}…"), _ => servers.CheckAsync(address!, null, ct));
            }
        }

        Terminal.Log($"   chose: {check.Address}");
        if (!check.Answered)
        {
            Terminal.Problem(check.Problem!);
            return AnsiConsole.Confirm("   Install anyway? The application will reach MMS Server at this address once it answers.", defaultValue: false)
                ? answers with { Server = check, InstallAnyway = true }
                : answers;
        }

        Terminal.Line($"{check.Label}", "answered");
        if (flow.VersionNote(check) is { } note)
        {
            Terminal.Problem(note);
        }

        Terminal.Note("Its certificate's fingerprint, as Settings → Server Certificate shows it on the server's computer:");
        Terminal.Note(check.Fingerprint ?? "");
        var trust = AnsiConsole.Confirm("   Trust this certificate? (Otherwise the application shows it at its first sign-in.)", defaultValue: true);
        return answers with { Server = check, TrustCertificate = trust };
    }

    private async Task<SetupAnswers> PostgresPasswordAsync(SetupAnswers answers, CancellationToken ct)
    {
        Terminal.Part("PostgreSQL's postgres password");
        Terminal.Note("PostgreSQL 19 was installed on this computer before. Setup needs its postgres account's password, chosen when it was");
        Terminal.Note("installed, once: it is kept for this computer's administrators alone, so no setup asks for it again.");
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

        Terminal.Line("Password accepted", "right");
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
            Terminal.Note("Setup makes PostgreSQL's postgres password, keeps it for this computer's administrators, and shows it at the end.");
        }

        Terminal.Note("If anything fails, setup restores TinapayanMMS and the business's data to their previous state.");
        return AnsiConsole.Confirm("\n   Go ahead?", defaultValue: true);
    }

    private async Task<IReadOnlyList<ServerCheck>> FoundAsync(CancellationToken ct) =>
        found ??= await AnsiConsole.Status().StartAsync("Looking for MMS Server on the business's network…", _ => servers.FindAsync(ct));
}
