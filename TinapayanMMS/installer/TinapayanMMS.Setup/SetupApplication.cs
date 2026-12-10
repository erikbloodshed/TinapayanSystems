using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using TinapayanMMS.Setup.Core;
using WixToolset.BootstrapperApplicationApi;

namespace TinapayanMMS.Setup;

/// <summary>
/// Burn's bootstrapper application (docs/adr/0029): Burn's events, which come on its own thread, become
/// <see cref="SetupState"/>'s calls on the window's; the state's calls (<see cref="IBurn"/>) become the engine's. The plan's
/// choices, which Burn asks for on its thread, come from the run the state fixed when it started (<see cref="PlannedRun"/>).
/// With /quiet or /passive, the state runs with what the command line gave (<see cref="SetupState.RunUnattended"/>); with
/// /layout, Burn copies everything into a folder for an offline install.
/// </summary>
internal sealed class SetupApplication : BootstrapperApplication, IBurn, IDisposable
{
    private readonly Dictionary<string, PackageState> packages = new(StringComparer.Ordinal);
    private IBootstrapperCommand? command;
    private Dispatcher? dispatcher;
    private SetupState? state;
    private MainWindow? window;
    private HwndSource? handleWindow;
    private PlannedRun? planned;
    private string? relatedMsiVersion;
    private int exitCode;
    private bool unattended;
    private bool closing;

    private IBootstrapperCommand Command => command ?? throw new InvalidOperationException("Burn hasn't created setup yet.");

    private SetupState State => state ?? throw new InvalidOperationException("Setup's window isn't running yet.");

    protected override void OnCreate(CreateEventArgs args)
    {
        base.OnCreate(args);
        command = args.Command;
    }

    protected override void Run()
    {
        dispatcher = Dispatcher.CurrentDispatcher;
        dispatcher.UnhandledException += OnUnhandledException;
        var network = new NetworkServerLookup();
        state = new SetupState(this, new SetupHost(() => State.Machine), network, network);
        unattended = Command.Display is not Display.Full;
        if (Command.Display is Display.Full or Display.Passive)
        {
            window = new MainWindow(state, passive: unattended);
            window.Show();
        }
        else
        {
            // Burn's Apply wants a window even with none to show (/quiet, /layout): a hidden one.
            handleWindow = new HwndSource(new HwndSourceParameters("TinapayanMMS Setup") { Width = 0, Height = 0, WindowStyle = 0 });
        }

        if (unattended)
        {
            state.OpenAppNow = false;
            state.PropertyChanged += (_, _) => CloseWhenUnattendedEnds();
        }

        if (engine.ContainsVariable("WixBundleLog"))
        {
            state.LogFile = engine.GetVariableString("WixBundleLog");
        }

        engine.Detect();
        Dispatcher.Run();
        Dispose();
        engine.Quit(exitCode);
    }

    /// <summary>Stops what the window's pages still run (a search, a check), and lets the hidden window go.</summary>
    public void Dispose()
    {
        state?.Dispose();
        handleWindow?.Dispose();
    }

    void IBurn.SetVariable(string name, string value, bool secret) => engine.SetVariableString(name, value, formatted: false);

    void IBurn.Plan(BurnAction action)
    {
        planned = State.Planned;
        engine.Plan(action switch
        {
            BurnAction.Uninstall => LaunchAction.Uninstall,
            BurnAction.Repair => LaunchAction.Repair,
            BurnAction.Modify => LaunchAction.Modify,
            _ => LaunchAction.Install,
        });
    }

    void IBurn.Apply() => engine.Apply(WindowHandle);

    private IntPtr WindowHandle => window is not null ? new WindowInteropHelper(window).Handle : handleWindow?.Handle ?? IntPtr.Zero;

    void IBurn.Log(string message) => engine.Log(LogLevel.Standard, message);

    void IBurn.Close(int code)
    {
        exitCode = code;
        // Posted: a close from the window's own Closing can't close it there and then.
        dispatcher?.BeginInvoke(new Action(() =>
        {
            window?.CloseForGood();
            dispatcher.InvokeShutdown();
        }));
    }

    protected override void OnDetectRelatedMsiPackage(DetectRelatedMsiPackageEventArgs args)
    {
        base.OnDetectRelatedMsiPackage(args);
        if (args.PackageId == SetupPackages.TinapayanMMS && args.Operation is RelatedOperation.MajorUpgrade or RelatedOperation.Downgrade)
        {
            relatedMsiVersion = args.Version;
        }
    }

    protected override void OnDetectPackageComplete(DetectPackageCompleteEventArgs args)
    {
        base.OnDetectPackageComplete(args);
        packages[args.PackageId] = args.State;
    }

    protected override void OnDetectComplete(DetectCompleteEventArgs args)
    {
        base.OnDetectComplete(args);
        var status = args.Status;
        Post(() => Detected(status));
    }

    protected override void OnPlanPackageBegin(PlanPackageBeginEventArgs args)
    {
        base.OnPlanPackageBegin(args);
        if (planned?.Installs(args.PackageId) is { } installs)
        {
            args.State = installs ? RequestState.Present : RequestState.None;
        }
    }

    protected override void OnPlanMsiFeature(PlanMsiFeatureEventArgs args)
    {
        base.OnPlanMsiFeature(args);
        if (args.PackageId == SetupPackages.TinapayanMMS && args.FeatureId == SetupPackages.ServerFeature && planned?.ServerFeature is { } server)
        {
            args.State = server ? FeatureState.Local : FeatureState.Absent;
        }
    }

    protected override void OnPlanComplete(PlanCompleteEventArgs args)
    {
        base.OnPlanComplete(args);
        var status = args.Status;
        Post(() =>
        {
            if (Command.Action == LaunchAction.Layout)
            {
                engine.Apply(WindowHandle);
                return;
            }

            State.PlanFinished(status);
        });
    }

    protected override void OnCacheAcquireProgress(CacheAcquireProgressEventArgs args)
    {
        base.OnCacheAcquireProgress(args);
        var (id, done, total, overall) = (args.PackageOrContainerId, args.Progress, args.Total, args.OverallPercentage);
        Post(() => State.Caching(id, done, total, overall));
        args.Cancel = CancelRequested;
    }

    protected override void OnExecutePackageBegin(ExecutePackageBeginEventArgs args)
    {
        base.OnExecutePackageBegin(args);
        var (id, removing) = (args.PackageId, args.Action == ActionState.Uninstall);
        Post(() => State.Executing(id, removing));
        args.Cancel = CancelRequested;
    }

    protected override void OnExecuteMsiMessage(ExecuteMsiMessageEventArgs args)
    {
        base.OnExecuteMsiMessage(args);
        if (args.MessageType == InstallMessage.ActionStart && args.Data.Count > 0 && args.Data[0] is { Length: > 0 } action)
        {
            Post(() => State.MsiAction(action));
        }
    }

    protected override void OnExecuteProgress(ExecuteProgressEventArgs args)
    {
        base.OnExecuteProgress(args);
        var overall = args.OverallPercentage;
        Post(() => State.ExecuteProgress(overall));
        args.Cancel = CancelRequested;
    }

    protected override void OnError(ErrorEventArgs args)
    {
        base.OnError(args);
        var (id, message) = (args.PackageId, args.ErrorMessage);
        Post(() => State.ErrorReported(string.IsNullOrEmpty(id) ? null : id, message));
    }

    protected override void OnApplyComplete(ApplyCompleteEventArgs args)
    {
        base.OnApplyComplete(args);
        var (status, restart) = (args.Status, args.Restart == ApplyRestart.RestartRequired);
        Post(() =>
        {
            if (Command.Action == LaunchAction.Layout)
            {
                Laid(status);
                return;
            }

            State.Finished(status, restart);
        });
    }

    // A failure setup didn't see coming ends the run with ERROR_INSTALL_FAILURE, in the log, rather than with setup gone and
    // Burn saying all went well.
    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs args)
    {
        args.Handled = true;
        engine.Log(LogLevel.Error, $"TinapayanMMS setup stopped: {args.Exception}");
        if (!closing)
        {
            closing = true;
            Say($"Setup ran into a problem it can't get past: {args.Exception.Message} What it did is in {state?.LogFile}.");
            ((IBurn)this).Close(ExitCodes.Failed);
        }
    }

    // Read on Burn's thread: Cancel on the Progress page asks Burn's next event to stop.
    private bool CancelRequested => state?.CancelRequested == true;

    private void Detected(int status)
    {
        if (status < 0)
        {
            Say($"Setup couldn't look at this PC (error 0x{status:X8}). What it found is in {State.LogFile}.");
            ((IBurn)this).Close(status);
            return;
        }

        var machine = MachineReader.Read(engine, packages, relatedMsiVersion, Command.BootstrapperApplicationDataPath);
        switch (Command.Action)
        {
            case LaunchAction.Help:
                Say(Usage);
                ((IBurn)this).Close(ExitCodes.Success);
                break;
            case LaunchAction.Layout:
                engine.Plan(LaunchAction.Layout);
                break;
            case var _ when unattended:
                var action = Command.Action switch
                {
                    LaunchAction.Uninstall or LaunchAction.UnsafeUninstall => BurnAction.Uninstall,
                    LaunchAction.Repair => BurnAction.Repair,
                    LaunchAction.Modify => BurnAction.Modify,
                    _ => BurnAction.Install,
                };
                var given = Command.ParseCommandLine().Variables.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.OrdinalIgnoreCase);
                string? Given(string name) => given.TryGetValue(name, out var value) ? value : null;
                if (State.RunUnattended(machine, new UnattendedRequest(action, Given(SetupPlanRules.RoleVariable),
                        Given(SetupPlanRules.ServerAddressVariable), Given(SetupPlanRules.ServerFingerprintVariable),
                        Given(SetupPlanRules.PostgresPasswordVariable))) is { } refused)
                {
                    engine.Log(LogLevel.Error, $"TinapayanMMS setup: {refused}");
                }

                break;
            default:
                State.Detected(machine, Command.Action is LaunchAction.Uninstall or LaunchAction.UnsafeUninstall);
                break;
        }
    }

    private void Laid(int status)
    {
        var folder = engine.ContainsVariable("WixBundleLayoutDirectory") ? engine.GetVariableString("WixBundleLayoutDirectory") : "the folder given";
        if (!unattended)
        {
            Say(status < 0
                ? $"Setup couldn't copy everything into {folder} (error 0x{status:X8}). What it did is in {State.LogFile}."
                : $"Setup and everything it installs are in {folder}: run TinapayanMMS-Setup there, on a PC with no internet.");
        }

        ((IBurn)this).Close(status < 0 ? status : ExitCodes.Success);
    }

    // /quiet and /passive end with the run: Close on the Done or Failed page.
    private void CloseWhenUnattendedEnds()
    {
        if (!closing && State.Page is SetupPage.Done or SetupPage.Failed)
        {
            closing = true;
            Post(State.Close);
        }
    }

    private void Say(string text)
    {
        if (Command.Display == Display.Full)
        {
            MessageBox.Show(text, "TinapayanMMS Setup", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            engine.Log(LogLevel.Standard, text);
        }
    }

    private void Post(Action action) => dispatcher?.BeginInvoke(action);

    private const string Usage = """
        TinapayanMMS-Setup.exe [/quiet | /passive] [/log <file>] [Role=Server|Workstation] [ServerAddress=<pc or address>]
            [ServerFingerprint=<fingerprint>] [PostgresPassword=<password>]
        TinapayanMMS-Setup.exe /uninstall | /repair [/quiet | /passive]
        TinapayanMMS-Setup.exe /layout <folder>

        With nothing to ask (/quiet, /passive), a first install takes Role= (a workstation if not given) and, on a
        workstation, ServerAddress=. PostgresPassword= is needed only where someone else installed PostgreSQL 19 and the
        password isn't kept on the PC. /layout copies the setup and everything it installs into a folder, for a PC with
        no internet.
        """;
}
