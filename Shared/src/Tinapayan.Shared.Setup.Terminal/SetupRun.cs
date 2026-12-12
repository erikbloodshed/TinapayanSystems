using System.Net.NetworkInformation;
using Spectre.Console;
using Tinapayan.Shared.Setup.Payloads;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;

namespace Tinapayan.Shared.Setup.Terminal;

/// <summary>
/// One run of setup (the repository's docs/adr/0003): what a setup before it left finished first; the PC read; the questions asked (or IT's
/// answers taken); the prerequisites installed, for good; then the app's own changes as one transaction, put back
/// whole if anything fails, is cancelled, or the window closes; and how it ended, with the log's path.
/// </summary>
internal sealed class SetupRun(SetupOptions options)
{
    private readonly InstallIdentity identity = options.Identity;
    private readonly WindowsPorts ports = WindowsPorts.Real;

    public async Task<int> RunAsync()
    {
        Folders.TakeOver(identity.SetupFolder);
        Folders.Protect(identity.SetupFolder);
        Terminal.Open(identity.App, identity.LogsFolder);
        Terminal.Log($"Started: {Scrubbed([.. Environment.GetCommandLineArgs().Skip(1)])}");
        using var turn = Lifeline.TakeTurn(identity, options.Recover ? TimeSpan.FromMinutes(5) : TimeSpan.FromSeconds(3));
        if (turn is null)
        {
            Terminal.End($"Another {identity.AppName} setup is running on this PC. Let it finish, then run this one again.", failed: true);
            return 1618;
        }

        var runner = Runner();
        if (runner.HasUnfinished || options.Recover)
        {
            var recovered = await RecoverAsync(runner);
            if (options.Recover || recovered != ExitCodes.Success)
            {
                return recovered;
            }
        }

        using var payload = OpenPayload();
        if (payload is null)
        {
            return ExitCodes.Failed;
        }

        var version = payload.Manifest.Version;
        Terminal.Title($"{identity.AppName} Setup {version}{(identity.IsShop ? "" : $", test copy \"{identity.Name}\"")}");
        if (options.Layout is { } layout)
        {
            return await LayoutAsync(payload, layout);
        }

        var (plan, machine, answers, code) = await DecideAsync(version);
        return plan is null ? code : await InstallAsync(runner, payload, plan, machine, answers!, version);
    }

    // The PC read, the questions asked (or IT's answers taken), and the plan made; or why there's nothing to do.
    private async Task<(InstallPlan? Plan, Machine Machine, SetupAnswers? Answers, int Code)> DecideAsync(string version)
    {
        var machine = await KeptPassword.TriedAsync(MachineReader.Read(identity, version, ports), identity.App, new LocalPostgres(), CancellationToken.None);
        Describe(machine);
        var flow = new SetupFlow(machine, options.Uninstall, identity);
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
        InstallPlan PlanFor(SetupAnswers answers) => InstallPlanRules.For(machine, flow.Action(answers), flow.Choose(answers, host), identity);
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
            Terminal.End($"{identity.AppName} is open on this PC. Close it, then run setup again. Nothing was changed.", failed: true);
            return ExitCodes.Cancelled;
        }

        var restart = false;
        if (plan.Prerequisites.Count > 0)
        {
            var installed = await InstallPrerequisitesAsync(plan, payload);
            if (installed is null)
            {
                return ExitCodes.Failed;
            }

            restart = installed.Value;
            machine = MachineReader.Read(identity, version, ports);

            // PostgreSQL installed again over the data an uninstall left keeps that data's password, whatever it was
            // given: the one typed is checked now, before anything of the app's changes or the password is kept.
            if (plan.Choices.PasswordSource == PasswordSource.AskUnchecked && plan.Choices.PostgresPassword is { } typed
                && await new LocalPostgres().CheckAsync(machine.PostgresFolder, typed, CancellationToken.None) is { Right: false } refused)
            {
                Terminal.Problem(refused.Problem ?? "PostgreSQL refused the postgres password typed.");
                Terminal.End($"PostgreSQL 19 is installed again, on the data it had, whose postgres password isn't the one typed. Run setup again, and type that one. Nothing of {identity.AppName}'s was changed.", failed: true);
                return ExitCodes.Failed;
            }
        }

        var steps = StepFactory.Build(new StepInputs(plan, machine, identity, payload, Environment.ProcessPath!, AppRole.UserPassFile));
        var outcome = await TransactionAsync(runner, steps, InstallPlanRules.Heading(plan.Action, machine, identity), version);
        return EndWith(outcome, plan, version, answers, steps, restart);
    }

    // The command line as the log keeps it: a password given on it left out.
    private static string Scrubbed(List<string> args) =>
        string.Join(' ', args.Select((arg, i) => i > 0 && args[i - 1].Equals("--postgres-password", StringComparison.OrdinalIgnoreCase) ? "*****" : arg));

    private TransactionRunner Runner()
    {
        IFaults? faults = options.FailAt is { } point ? options.Crash ? new FaultPlan().CrashAt(point) : new FaultPlan().FailAt(point) : null;
        return new TransactionRunner(new TransactionContext(identity.RollbackFolder, faults) { Windows = ports }, identity.JournalFile);
    }

    private async Task<int> RecoverAsync(TransactionRunner runner)
    {
        Terminal.Part("A setup before this one didn't finish");
        var progress = new Reporter();
        var (result, failure, warnings) = await runner.RecoverAsync(progress);
        foreach (var warning in warnings)
        {
            Terminal.Problem(warning);
        }

        switch (result)
        {
            case RecoveryResult.NothingToDo:
                // A recovery task left by a setup stopped before its journal began has nothing to do, now or at any boot.
                Terminal.Note("There was nothing left to finish.");
                await Lifeline.RemoveRecoveryAsync(identity, ports);
                return ExitCodes.Success;
            case RecoveryResult.RolledBack:
                Terminal.Line($"{identity.AppName} is as it was before it", "put back");
                await Lifeline.RemoveRecoveryAsync(identity, ports);
                return ExitCodes.Success;
            case RecoveryResult.Finished:
                Terminal.Line("Its install was done; its cleanup is now", "done");
                await Lifeline.RemoveRecoveryAsync(identity, ports);
                return ExitCodes.Success;
            default:
                Terminal.End($"Setup couldn't put everything back: {failure?.Message} Run setup again to finish it. What it did is in {Terminal.LogFile}.", failed: true);
                return ExitCodes.Failed;
        }
    }

    private static PayloadReader? OpenPayload()
    {
        try
        {
            return Payload.Open(Environment.ProcessPath!);
        }
        catch (DamagedSetupException damaged)
        {
            Terminal.End(damaged.Message, failed: true);
            return null;
        }
    }

    private void Describe(Machine machine)
    {
        Terminal.Part("Looking at this PC");
        Terminal.Line(identity.AppName, machine.InstalledVersion is { } version ? $"{version}{(machine.MsiProductCode is null ? "" : ", by its MSI")}" : "not installed");
        if (machine.HasApi)
        {
            Terminal.Line(identity.ApiTitle, machine.ApiConfigured ? "this PC's" : "this PC's, not set up yet");
        }

        Terminal.Line(".NET Runtime 11", machine.DotNetRuntime ? "installed" : "missing");
        Terminal.Line("ASP.NET Core Runtime 11", machine.AspNetCoreRuntime ? "installed" : "missing");
        Terminal.Line("Microsoft Edge WebView2 Runtime", machine.WebView2 ? "installed" : "missing");
        Terminal.Line("PostgreSQL 19", machine.PostgresInstalled ? "installed" : "missing");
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
            var result = await new LocalPostgres().CheckAsync(flow.Machine.PostgresFolder, password, CancellationToken.None);
            if (!result.Right)
            {
                Terminal.End(result.Problem ?? "PostgreSQL refused the postgres password given.", failed: true);
                return null;
            }

            answers = answers with { PostgresPasswordChecked = true };
        }

        return answers;
    }

    // The app holds its folder while it's open, on this PC, in any Windows user's session: closed first.
    private bool AppClosed()
    {
        if (!File.Exists(identity.AppExe))
        {
            return true;
        }

        while (FilesInUse.WhoHolds([identity.AppExe]) is { Count: > 0 } holders)
        {
            Terminal.Problem($"Open on this PC: {string.Join(", ", holders)}. Setup can't change {identity.AppName}'s files while it's open.");
            if (options.Unattended || !AnsiConsole.Confirm("   Close it, then go on?", defaultValue: true))
            {
                return false;
            }
        }

        return true;
    }

    // Phase A: each prerequisite fetched, checked and installed, kept whatever happens after; true when one wants a restart.
    private async Task<bool?> InstallPrerequisitesAsync(InstallPlan plan, PayloadReader payload)
    {
        Terminal.Part("Installing what this PC lacks");
        var work = Path.Combine(identity.SetupFolder, "Work");
        Folders.Protect(work);
        var restart = false;
        try
        {
            var list = await Prerequisites.ReadAsync(payload, work, CancellationToken.None);
            var postgres = new PostgresPassword(plan.Choices.PasswordSource, plan.Choices.PostgresPassword, KeptPassword.FileFor(identity.App));
            for (var i = 0; i < plan.Prerequisites.Count; i++)
            {
                var id = plan.Prerequisites[i].Package!;
                var name = SetupPackages.NameOf(id);
                var label = $"({i + 1}/{plan.Prerequisites.Count}) {name}";
                await AnsiConsole.Status().StartAsync($"{label}: getting it…", async status =>
                {
                    var file = await Prerequisites.FetchAsync(list, id, payload, work, Beside, new Inline<DownloadProgress>(got =>
                        status.Status($"{label}: downloading {Terminal.Megabytes(got.Done)}{(got.Total is { } total ? $" of {Terminal.Megabytes(total)}" : "")}")),
                        CancellationToken.None);
                    status.Status(id == SetupPackages.PostgreSql ? $"{label}: installing (a few minutes)…" : $"{label}: installing…");
                    restart |= await Prerequisites.InstallAsync(id, file, postgres, ports, CancellationToken.None);
                });
                Terminal.Line(label, "installed");
            }

            return restart;
        }
        catch (Exception failure) when (failure is InvalidOperationException or DamagedSetupException or IOException)
        {
            Terminal.Problem(failure.Message);
            Terminal.End($"{identity.AppName} was left as it was; what was installed before this stays. What setup did is in {Terminal.LogFile}.", failed: true);
            return null;
        }
        finally
        {
            try
            {
                Directory.Delete(work, recursive: true);
            }
            catch (IOException)
            {
                // A download left in setup's own folder does no harm; the next setup takes it away.
            }
        }
    }

    // Phase B: the app's own changes as one transaction, a recovery task and the window's closing watching over it,
    // and Ctrl+C asking it to stop at its next safe point and put everything back.
    private async Task<TransactionOutcome> TransactionAsync(TransactionRunner runner, IReadOnlyList<ITransactionStep> steps, string heading, string version)
    {
        Terminal.Part(heading);
        var cached = CacheSetupStep.CachedExe(identity, version);
        await Lifeline.RegisterRecoveryAsync(identity, cached, options.InstanceArguments, ports);
        using var cancel = new CancellationTokenSource();
        ConsoleCancelEventHandler stop = (_, press) =>
        {
            press.Cancel = true;
            cancel.Cancel();
            Terminal.Problem("Stopping at the next safe point, and putting everything back…");
        };
        Console.CancelKeyPress += stop;
        using var closing = Lifeline.OnWindowClosed(() =>
        {
            Terminal.Log("The window closed mid-install: the recovery starts on its own.");
            Lifeline.StartDetached(File.Exists(cached) ? cached : Environment.ProcessPath!, ["--recover", "--yes", .. options.InstanceArguments]);
        });
        try
        {
            var reporter = new Reporter();
            var outcome = await AnsiConsole.Status().StartAsync("Starting…", async status =>
            {
                reporter.Status = status;
                return await runner.RunAsync(steps, $"{identity.AppName}-Setup {version}, {cached}", reporter, cancel.Token);
            });
            if (!runner.HasUnfinished)
            {
                await Lifeline.RemoveRecoveryAsync(identity, ports);
            }

            return outcome;
        }
        finally
        {
            Console.CancelKeyPress -= stop;
        }
    }

    private int EndWith(TransactionOutcome outcome, InstallPlan plan, string version, SetupAnswers answers, IReadOnlyList<ITransactionStep> steps, bool restart)
    {
        foreach (var warning in outcome.Warnings)
        {
            Terminal.Problem(warning);
        }

        switch (outcome.Result)
        {
            case TransactionResult.Committed:
                Done(plan, version, answers, steps);
                return restart ? ExitCodes.RestartNeeded : ExitCodes.Success;
            case TransactionResult.Cancelled:
                Terminal.End($"Stopped, and {identity.AppName} put back as it was. What was installed before it (such as .NET) stays.");
                return ExitCodes.Cancelled;
            case TransactionResult.RolledBack:
                Terminal.Problem(outcome.Failure is FaultNotReachedException ? outcome.Failure.Message : $"{outcome.FailedStep}: {outcome.Failure?.Message}");
                Terminal.End($"Setup didn't finish, and put {identity.AppName} and the shop's data back as they were. What it did is in {Terminal.LogFile}.", failed: true);
                return outcome.Failure is FaultNotReachedException ? ExitCodes.FaultNotReached : ExitCodes.Failed;
            default:
                Terminal.Problem($"{outcome.FailedStep}: {outcome.Failure?.Message}");
                Terminal.Problem($"Putting it back failed too: {outcome.RollbackFailure?.Message}");
                Terminal.End($"Run setup again: it finishes putting {identity.AppName} back first. What it did is in {Terminal.LogFile}.", failed: true);
                return ExitCodes.Failed;
        }
    }

    private void Done(InstallPlan plan, string version, SetupAnswers answers, IReadOnlyList<ITransactionStep> steps)
    {
        Terminal.End(plan.Action switch
        {
            SetupAction.Uninstall => $"{identity.AppName} was removed. PostgreSQL, .NET, the database and its backups are still here.",
            SetupAction.Update => $"{identity.AppName} was updated to {version}.",
            SetupAction.Repair => $"{identity.AppName} was repaired.",
            SetupAction.AddApi => $"The {identity.ApiTitle} is installed, and running.",
            SetupAction.RemoveApi => $"The {identity.ApiTitle} was taken off this PC. The app and its data stay.",
            _ => plan.Choices.Api ? $"{identity.AppName} {version} and the {identity.ApiTitle} are installed, and the {identity.ApiTitle} is running." : $"{identity.AppName} {version} is installed.",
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
            if (!options.Unattended && AnsiConsole.Confirm($"   Show the {identity.ApiTitle}'s key now, for the shop's other apps ({identity.App.Api!.ReadBy}'s settings)?", defaultValue: true))
            {
                Terminal.Secret($"The {identity.ApiTitle}'s key:", key);
            }

            Terminal.Note($"It's kept in {ApiSettings.FileOf(identity.App.Api!, identity.ApiDataFolder)}, which only this PC's administrators can open.");
        }

        if (plan.Choices.PasswordSource == PasswordSource.Generate && plan.Choices.PostgresPassword is { } made && !options.Unattended
            && AnsiConsole.Confirm("   Show the postgres password setup made, for pgAdmin?", defaultValue: false))
        {
            Terminal.Secret("PostgreSQL's postgres password:", made);
        }

        if (plan.Choices.PasswordSource != PasswordSource.None)
        {
            Terminal.Note($"The postgres password is kept in {KeptPassword.FileFor(identity.App)}, which only this PC's administrators can open.");
        }

        if (!options.Unattended && answers.Confirmed && File.Exists(identity.AppExe) && identity.IsShop
            && AnsiConsole.Confirm($"\n   Open {identity.AppName} now?", defaultValue: true))
        {
            Lifeline.OpenApp(identity.AppExe);
        }
    }

    /// <summary>The prerequisites --layout put beside this setup, for a PC with no internet.</summary>
    private static string Beside => Path.Combine(Path.GetDirectoryName(Environment.ProcessPath!)!, "prerequisites");

    // --layout: setup and every prerequisite in a folder, for a PC with no internet: WebView2's whole installer, not the
    // bootstrapper, which downloads it. Setup run from there takes them from beside it.
    private static async Task<int> LayoutAsync(PayloadReader payload, string folder)
    {
        Terminal.Part($"Copying setup and its prerequisites into {folder}");
        var beside = Path.Combine(folder, "prerequisites");
        Directory.CreateDirectory(beside);
        File.Copy(Environment.ProcessPath!, Path.Combine(folder, Path.GetFileName(Environment.ProcessPath!)), overwrite: true);
        var list = await Prerequisites.ReadAsync(payload, beside, CancellationToken.None);
        foreach (var id in new[] { SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.AspNetCoreRuntime, SetupPackages.PostgreSql })
        {
            var fetched = id == SetupPackages.WebView2 ? Prerequisites.WebView2Offline : id;
            await AnsiConsole.Status().StartAsync($"{SetupPackages.NameOf(id)}…", _ => Prerequisites.FetchAsync(list, fetched, payload, beside, null, null, CancellationToken.None));
            Terminal.Line(SetupPackages.NameOf(id), "copied");
        }

        Terminal.End($"Run {Path.GetFileName(Environment.ProcessPath!)} from {folder} on a PC with no internet.");
        return ExitCodes.Success;
    }

    /// <summary>The transaction's steps on the screen: a line as each is done or put back, the one running on the status line.</summary>
    private sealed class Reporter : IProgress<TransactionProgress>
    {
        public StatusContext? Status { get; set; }

        public void Report(TransactionProgress value)
        {
            var label = $"({value.Index + 1}/{value.Count}) {value.Title}";
            switch (value.Phase)
            {
                case StepPhase.Running:
                    Status?.Status(value.Detail is null ? $"{label}…" : $"{label}: {value.Detail}");
                    if (value.Detail is not null)
                    {
                        Terminal.Log($"     {value.Detail}");
                    }

                    break;
                case StepPhase.Done:
                    Terminal.Line(label, "done");
                    break;
                case StepPhase.Undoing:
                    Status?.Status($"Putting back: {value.Title}…");
                    break;
                case StepPhase.Undone:
                    Terminal.Line($"put back: {value.Title}", "done");
                    break;
            }
        }
    }

    private sealed class Inline<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }

    /// <summary>This PC as setup asks it: whether a port is free.</summary>
    private sealed class Host : ISetupHost
    {
        public bool IsPortFree(int port) => IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().All(listener => listener.Port != port);
    }
}
