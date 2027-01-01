using Spectre.Console;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Terminal;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;
using TinapayanMMS.Setup.Servers;

namespace TinapayanMMS.Setup;

/// <summary>
/// TinapayanMMS's setup (docs/adr/0031), a run as every app's has (<see cref="SetupWork"/>): the PC read; the questions
/// asked (or IT's answers taken); the prerequisites installed, for good; then TinapayanMMS's own changes as one transaction.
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
        var postgres = new LocalPostgres();
        var machine = (Machine)await KeptPassword.TriedAsync(MachineReader.Read(Identity, version, Ports), Identity.App, postgres, CancellationToken.None);
        Describe(machine, machine.HasServer ? ("MMS Server", "this computer's") : null);
        var flow = new SetupFlow(machine, options.Uninstall, Identity);
        if (flow.Start == SetupStart.Newer)
        {
            Terminal.End(flow.NewerText, failed: true);
            return (null, machine, null, ExitCodes.Failed);
        }

        if (flow.Start != SetupStart.Uninstall && ServerSettings.Problem(Identity) is { } unreadable)
        {
            Terminal.End($"{unreadable} Nothing was changed.", failed: true);
            return (null, machine, null, ExitCodes.Failed);
        }

        if (flow.Start == SetupStart.Update)
        {
            Terminal.Note(flow.UpdateText);
        }

        var servers = new NetworkServerLookup(Identity.Port);
        var host = new Host();
        InstallPlan PlanFor(SetupAnswers answers) =>
            InstallPlanRules.For(machine, flow.Action(answers), flow.RoleAfter(answers), flow.Choose(answers, host), Identity);
        var answers = options.Unattended ? await UnattendedAsync(flow) : await new Questions(flow, servers, postgres, PlanFor, options.OneOfSeveral ? options.ServerAddress : null)
            .AskAsync(options.OneOfSeveral ? flow.Told(options.Request) : new SetupAnswers(), CancellationToken.None);
        if (answers is null)
        {
            Terminal.End("Nothing was changed.");
            return (null, machine, null, options.Unattended ? ExitCodes.Failed : ExitCodes.Cancelled);
        }

        var plan = PlanFor(answers);
        if (ServerPortRules.ProblemFor(machine, plan) is { } problem)
        {
            Terminal.End($"{problem} Nothing was changed.", failed: true);
            return (null, machine, null, ExitCodes.Failed);
        }

        return (plan, machine, answers, ExitCodes.Success);
    }

    // The app closed, the prerequisites installed for good, then TinapayanMMS's own changes as one transaction.
    private async Task<int> InstallAsync(TransactionRunner runner, PayloadReader payload, InstallPlan plan, Machine machine, SetupAnswers answers, string version)
    {
        if (!AppClosed())
        {
            Terminal.End("TinapayanMMS is open on this computer. Close it, then run setup again. Nothing was changed.", failed: true);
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

        var steps = StepFactory.Build(new StepInputs(plan, machine, Identity, payload, Environment.ProcessPath!));
        var outcome = await TransactionAsync(runner, steps, InstallPlanRules.Heading(plan.Action, machine), version);
        return await EndAsync(outcome, restart, () => DoneAsync(plan, version, answers, postgres));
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

    private async Task DoneAsync(InstallPlan plan, string version, SetupAnswers answers, PostgresPassword postgres)
    {
        Terminal.End(plan.Action switch
        {
            SetupAction.Uninstall => "TinapayanMMS was removed. PostgreSQL, .NET and the business's data are still here.",
            SetupAction.Update => $"TinapayanMMS was updated to {version}.",
            SetupAction.Repair => "TinapayanMMS was repaired.",
            SetupAction.ChangeAddress or SetupAction.RemoveServer => $"The application on this computer reaches MMS Server at {plan.Choices.ServerAddress}.",
            _ => plan.Role == PcRole.Server ? $"TinapayanMMS {version} and MMS Server are installed, and MMS Server is running." : $"TinapayanMMS {version} is installed.",
        });
        if (plan.Action == SetupAction.Uninstall)
        {
            return;
        }

        if (plan.Role == PcRole.Server)
        {
            Terminal.Note($"The business's other computers reach MMS Server at {ServerAddressRules.ForPc(Environment.MachineName, Identity.Port)}; their setup finds it.");
            if (RegistryPlaces.Values(RegistryRoot.LocalMachine, Identity.RegistryKey)?.FirstOrDefault(value => value.Name == "ServerCertificateFingerprint")?.Text is { } fingerprint)
            {
                Terminal.Note($"Its certificate's fingerprint, for them to compare: {fingerprint}");
            }

            SayPostgresPassword(postgres);
            if (await OnPublicNetworkAsync())
            {
                Terminal.Problem("Windows takes this computer's network for a Public one, which keeps the business's other computers out: set it to Private in Settings → Network & internet.");
            }
        }

        OfferToOpen(answers.Confirmed);
    }

    private async Task<bool> OnPublicNetworkAsync()
    {
        var result = await Ports.Programs.RunAsync(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-Command", "Get-NetConnectionProfile | ForEach-Object { $_.NetworkCategory }"], null, null, CancellationToken.None);
        return result.Output.Split('\n').Any(line => line.Trim() == "Public");
    }
}
