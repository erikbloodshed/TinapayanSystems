using Spectre.Console;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup.Terminal;

/// <summary>
/// The setup of an app that opens its database itself, and may have an API: the PC read; the questions asked (or IT's
/// answers taken); the prerequisites installed, for good; then the app's own changes as one transaction.
/// </summary>
internal sealed class SetupRun(SetupOptions options) : SetupWork(options)
{
    private readonly SetupOptions options = options;

    protected override async Task<int> ChangeAsync(TransactionRunner runner, PayloadReader payload, string version)
    {
        var (plan, machine, answers, code) = await DecideAsync(version);
        return plan is null ? code : await InstallAsync(runner, payload, plan, machine, answers!, version);
    }

    // The PC read, the questions asked (or IT's answers taken), and the plan made; or why there's nothing to do.
    private async Task<(InstallPlan? Plan, Machine Machine, SetupAnswers? Answers, int Code)> DecideAsync(string version)
    {
        var machine = await KeptPassword.TriedAsync(MachineReader.Read(Identity, version, Ports), Identity.App, new LocalPostgres(), CancellationToken.None);
        Describe(machine);
        var flow = new SetupFlow(machine, options.Uninstall, Identity);
        if (flow.Start == SetupStart.Newer)
        {
            Terminal.End(flow.NewerText, failed: true);
            return (null, machine, null, ExitCodes.Failed);
        }

        if (flow.Start == SetupStart.Update)
        {
            Terminal.Note(flow.UpdateText);
        }

        var host = new Host();
        InstallPlan PlanFor(SetupAnswers answers) => InstallPlanRules.For(machine, flow.Action(answers), flow.Choose(answers, host), Identity);
        var answers = options.Unattended ? await UnattendedAsync(flow) : await new Questions(flow, new LocalPostgres(), PlanFor).AskAsync(CancellationToken.None);
        if (answers is null)
        {
            Terminal.End("Nothing was changed.");
            return (null, machine, null, options.Unattended ? ExitCodes.Failed : ExitCodes.Cancelled);
        }

        var plan = PlanFor(answers);
        if (plan.Action != SetupAction.Uninstall && (PortProblem(machine, plan) is { } problem))
        {
            Terminal.End($"{problem} Nothing was changed.", failed: true);
            return (null, machine, null, ExitCodes.Failed);
        }

        return (plan, machine, answers, ExitCodes.Success);
    }

    // PostgreSQL on 5432 alone (the repository's docs/adr/0003): one installed on another port, or something else on 5432 where setup
    // would install it, stops setup before anything changes.
    private static string? PortProblem(Machine machine, InstallPlan plan) =>
        machine.PostgresInstalled ? PostgresPortRules.PortProblem(machine.PostgresPort)
        : plan.Choices.PostgresPortTaken ? PostgresPortRules.PortTakenText
        : null;

    // The app closed, the prerequisites installed for good, then the app's own changes as one transaction.
    private async Task<int> InstallAsync(TransactionRunner runner, PayloadReader payload, InstallPlan plan, Machine machine, SetupAnswers answers, string version)
    {
        if (!AppClosed())
        {
            Terminal.End($"{Identity.AppName} is open on this PC. Close it, then run setup again. Nothing was changed.", failed: true);
            return ExitCodes.Cancelled;
        }

        var postgres = new PostgresPassword(plan.Choices.PasswordSource, plan.Choices.PostgresPassword, KeptPassword.FileFor(Identity.App));
        if (await InstallPrerequisitesAsync([.. plan.Prerequisites.Select(step => step.Package!)], payload, postgres) is not { } restart)
        {
            return ExitCodes.Failed;
        }

        if (plan.Prerequisites.Count > 0)
        {
            machine = MachineReader.Read(Identity, version, Ports);
            if (!await PasswordOfItsDataAsync(machine, postgres))
            {
                return ExitCodes.Failed;
            }
        }

        var steps = StepFactory.Build(new StepInputs(plan, machine, Identity, payload, Environment.ProcessPath!, AppRole.UserPassFile));
        var outcome = await TransactionAsync(runner, steps, InstallPlanRules.Heading(plan.Action, machine, Identity), version);
        return await EndAsync(outcome, restart, () =>
        {
            Done(plan, version, answers, steps, postgres);
            return Task.CompletedTask;
        });
    }

    private void Describe(Machine machine)
    {
        Describe(machine, machine.HasApi ? (Identity.ApiTitle, machine.ApiConfigured ? "this PC's" : "this PC's, not set up yet") : null);
        if (SignedInUser.OtherThanSetups is { } signedIn)
        {
            Terminal.Note($"Setup runs as the administrator whose password Windows took, but {signedIn} is signed in: PostgreSQL is set up for them, who'll open the app.");
        }
    }

    // IT's run: its answers from the command line; a typed postgres password checked before anything changes.
    private async Task<SetupAnswers?> UnattendedAsync(SetupFlow flow)
    {
        if (flow.Unattended(options.Request, out var answers) is { } refused)
        {
            Terminal.End(refused, failed: true);
            return null;
        }

        if (answers.PostgresPassword is { } password && flow.Needs(answers).Password == PasswordSource.Ask)
        {
            if (!await PasswordRightAsync(flow.Machine, password))
            {
                return null;
            }

            answers = answers with { PostgresPasswordChecked = true };
        }

        return answers;
    }

    private void Done(InstallPlan plan, string version, SetupAnswers answers, IReadOnlyList<ITransactionStep> steps, PostgresPassword postgres)
    {
        Terminal.End(plan.Action switch
        {
            SetupAction.Uninstall => $"{Identity.AppName} was removed. PostgreSQL, .NET, the database and its backups are still here.",
            SetupAction.Update => $"{Identity.AppName} was updated to {version}.",
            SetupAction.Repair => $"{Identity.AppName} was repaired.",
            SetupAction.AddApi => $"The {Identity.ApiTitle} is installed, and running.",
            SetupAction.RemoveApi => $"The {Identity.ApiTitle} was taken off this PC. The app and its data stay.",
            _ => plan.Choices.Api ? $"{Identity.AppName} {version} and the {Identity.ApiTitle} are installed, and the {Identity.ApiTitle} is running." : $"{Identity.AppName} {version} is installed.",
        });
        if (plan.Action == SetupAction.Uninstall)
        {
            return;
        }

        var asAppRole = steps.OfType<AsAppRoleStep>().ToList();
        if (asAppRole.Any(step => step.Skipped) || asAppRole.Select(step => step.Step).OfType<UpdateDatabaseStep>().Any(update => update.LeftToApp))
        {
            Terminal.Note($"The app brings {plan.Choices.Database} up to this version itself, after a backup, as it next opens for the Windows user");
            Terminal.Note("whose PostgreSQL password and backups folder it is: this Windows user's setup doesn't take them over.");
        }

        if (steps.OfType<SetUpApiStep>().FirstOrDefault()?.NewKey is { } key)
        {
            if (!options.Unattended && AnsiConsole.Confirm($"   Show the {Identity.ApiTitle}'s key now, for the shop's other apps ({Identity.App.Api!.ReadBy}'s settings)?", defaultValue: true))
            {
                Terminal.Secret($"The {Identity.ApiTitle}'s key:", key);
            }

            Terminal.Note($"It's kept in {ApiSettings.FileOf(Identity.App.Api!, Identity.ServiceDataFolder)}, which only this PC's administrators can open.");
        }

        SayPostgresPassword(postgres);
        OfferToOpen(answers.Confirmed);
    }
}
