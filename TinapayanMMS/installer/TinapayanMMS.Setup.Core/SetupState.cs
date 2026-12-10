using System.ComponentModel;

namespace TinapayanMMS.Setup.Core;

/// <summary>The pages of setup's window.</summary>
public enum SetupPage
{
    /// <summary>Burn is looking at the PC.</summary>
    Detecting,
    Welcome,

    /// <summary>A workstation, or the server's PC.</summary>
    Role,

    /// <summary>Which MMS Server the app reaches, found on the network or typed.</summary>
    Server,

    /// <summary>The postgres account's password, when PostgreSQL was installed by someone else.</summary>
    Postgres,

    /// <summary>What's installed, and what's downloaded.</summary>
    Ready,

    /// <summary>A newer TinapayanMMS over the one installed.</summary>
    Update,

    /// <summary>Setup run again: add or remove MMS Server, another server's address, repair, uninstall.</summary>
    Change,
    Uninstall,
    Progress,
    Done,
    Failed,

    /// <summary>A newer TinapayanMMS is installed than this setup's.</summary>
    Newer,
}

/// <summary>A step in the window's list of them.</summary>
public sealed record SetupStep(string Name, bool Current, bool Passed);

/// <summary>A line of the Ready page: what's installed, and what it takes.</summary>
public sealed record ReadyItem(string Name, string Detail);

/// <summary>
/// The setup's window, without the window (docs/adr/0029): which page it's on and which come next, what's chosen on each,
/// the checks they run, and what's installed, as Presentation's states are the screens'. TinapayanMMS.Setup binds its
/// pages to it and calls it on the window's thread, from the buttons and from Burn's events; Setup.Tests drives it over
/// a fake Burn.
/// </summary>
public sealed partial class SetupState(IBurn burn, ISetupHost host, IServerLookup servers, IPostgresPasswordCheck postgres)
    : INotifyPropertyChanged, IDisposable
{
    private enum Start
    {
        FirstInstall,
        Update,
        Change,
        Uninstall,
        Newer,
    }

    private Start start;
    private PcRole? role;
    private SetupAction? change;
    private CancellationTokenSource pageWork = new();

    public event PropertyChangedEventHandler? PropertyChanged;

    public Machine Machine { get; private set; } = new();

    public SetupPage Page { get; private set; } = SetupPage.Detecting;

    /// <summary>The PC's role, chosen on the Role page.</summary>
    public PcRole? Role
    {
        get => role;
        set
        {
            role = value;
            Changed();
        }
    }

    public bool IsServerRole
    {
        get => Role == PcRole.Server;
        set => Role = value ? PcRole.Server : Role;
    }

    public bool IsWorkstationRole
    {
        get => Role == PcRole.Workstation;
        set => Role = value ? PcRole.Workstation : Role;
    }

    /// <summary>What the Change page's choice is.</summary>
    public SetupAction? ChangeChoice
    {
        get => change;
        set
        {
            change = value;
            Changed();
        }
    }

    /// <summary>What the Change page offers this PC.</summary>
    public IReadOnlyList<SetupAction> ChangeOptions =>
        Machine.InstalledRole == PcRole.Server
            ? [SetupAction.RemoveServer, SetupAction.Repair, SetupAction.Uninstall]
            : [SetupAction.AddServer, SetupAction.ChangeAddress, SetupAction.Repair, SetupAction.Uninstall];

    /// <summary>What setup will do, from how it was started and what's chosen.</summary>
    public SetupAction Action => start switch
    {
        Start.Update => SetupAction.Update,
        Start.Change => change ?? SetupAction.Repair,
        Start.Uninstall => SetupAction.Uninstall,
        _ => SetupAction.Install,
    };

    /// <summary>The role the PC has once setup is done.</summary>
    public PcRole RoleAfter => SetupPlanRules.RoleAfter(Machine, Action, Role ?? PcRole.Workstation);

    public SetupNeeds Needs => SetupPlanRules.Needs(Machine, RoleAfter);

    /// <summary>The pages this run goes through, in order, from what's chosen so far.</summary>
    public IReadOnlyList<SetupPage> Flow => [.. Pages()];

    public IReadOnlyList<SetupStep> Steps
    {
        get
        {
            var flow = Flow;
            var at = Page == SetupPage.Failed ? flow.Count - 1 : IndexOf(flow, Page);
            return [.. flow.Select((page, i) => new SetupStep(StepName(page), i == at, i < at))];
        }
    }

    public bool CanGoBack => IndexOf(Flow, Page) > 0 && Page is not (SetupPage.Progress or SetupPage.Done) && !Busy;

    public bool CanGoNext => !Busy && Page switch
    {
        SetupPage.Detecting or SetupPage.Progress => false,
        SetupPage.Role => Role is not null,
        SetupPage.Change => change is not null,
        SetupPage.Server => ServerPageReady,
        SetupPage.Postgres => PostgresPassword.Length > 0 && PostgresInstallRules.PasswordProblem(PostgresPassword) is null,
        _ => true,
    };

    /// <summary>The Next button's words: Install, Update and the like on the page that starts it.</summary>
    public string NextText => Page switch
    {
        SetupPage.Done or SetupPage.Failed or SetupPage.Newer => "Close",
        _ when StartsInstall => Action switch
        {
            SetupAction.Install => "Install",
            SetupAction.Update => "Update",
            SetupAction.Repair => "Repair",
            SetupAction.Uninstall => "Uninstall",
            _ => "Change",
        },
        _ => "Next",
    };

    /// <summary>The page's Next starts the install, which asks for an administrator (the button's shield).</summary>
    public bool StartsInstall => Flow is var flow && IndexOf(flow, Page) is var at and >= 0 && at + 1 < flow.Count && flow[at + 1] == SetupPage.Progress;

    public bool CanCancel => Page is not (SetupPage.Done or SetupPage.Failed or SetupPage.Newer) && !CancelRequested;

    /// <summary>A check or search on the page is running.</summary>
    public bool Busy => CheckingServer || CheckingPostgres;

    public string VersionText => Machine.SetupVersion;

    public string UpdateText => Machine.InstalledComparedWithSetup() == 0
        ? $"TinapayanMMS {Machine.SetupVersion} is installed on this PC. Setup puts it back as this setup has it, keeping its settings."
        : $"TinapayanMMS {Machine.InstalledVersion} is installed on this PC. Setup updates it to {Machine.SetupVersion}, keeping its settings"
          + (Machine.InstalledRole == PcRole.Server ? ", MMS Server and the shop's data." : " and the server it reaches.");

    public string NewerText =>
        $"TinapayanMMS {Machine.InstalledVersion} is installed on this PC, newer than this setup's {Machine.SetupVersion}. Run version {Machine.InstalledVersion}'s setup to change it, or uninstall it first from Settings > Apps.";

    public string RoleNowText => Machine.InstalledRole == PcRole.Server
        ? "This PC is the server's PC: it has MMS Server and the shop's data."
        : $"This PC is a workstation. Its app reaches MMS Server at {Machine.ServerAddress ?? ServerAddressRules.OnThisPc}.";

    /// <summary>Burn has looked at the PC: the first page, from what's installed and how setup was started.</summary>
    public void Detected(Machine machine, bool uninstall)
    {
        Machine = machine;
        start = uninstall ? Start.Uninstall
            : machine.InstalledVersion is not null && machine.InstalledComparedWithSetup() > 0 ? Start.Newer
            : machine.SetupInstalled ? Start.Change
            : machine.InstalledVersion is not null ? Start.Update
            : Start.FirstInstall;
        role = start == Start.FirstInstall ? null : machine.InstalledRole;
        GoTo(Flow[0]);
    }

    public async Task NextAsync()
    {
        if (!CanGoNext)
        {
            return;
        }

        switch (Page)
        {
            case SetupPage.Done or SetupPage.Failed or SetupPage.Newer:
                Close();
                return;
            case SetupPage.Server when CheckedServer is null:
                await CheckAddressAsync().ConfigureAwait(true);
                return;
            case SetupPage.Postgres when Needs.Password == PasswordSource.Ask && postgresPort is null:
                if (!await CheckPostgresAsync().ConfigureAwait(true))
                {
                    return;
                }

                break;
        }

        if (StartsInstall)
        {
            BeginInstall();
            return;
        }

        var flow = Flow;
        GoTo(flow[IndexOf(flow, Page) + 1]);
    }

    public void Back()
    {
        if (CanGoBack)
        {
            var flow = Flow;
            GoTo(flow[IndexOf(flow, Page) - 1]);
        }
    }

    /// <summary>Cancel: before installing, setup ends with nothing changed; while installing, Burn is told to stop.</summary>
    public void Cancel()
    {
        if (Page == SetupPage.Progress)
        {
            CancelRequested = true;
            ProgressText = "Stopping, and taking back what was installed…";
            Changed();
            return;
        }

        if (CanCancel)
        {
            burn.Close(ExitCodes.Cancelled);
        }
    }

    private IEnumerable<SetupPage> Pages()
    {
        switch (start)
        {
            case Start.Newer:
                yield return SetupPage.Newer;
                yield break;
            case Start.FirstInstall:
                yield return SetupPage.Welcome;
                yield return SetupPage.Role;
                break;
            case Start.Update:
                yield return SetupPage.Update;
                break;
            case Start.Change:
                yield return SetupPage.Change;
                break;
            case Start.Uninstall:
                yield return SetupPage.Uninstall;
                break;
        }

        switch (Action)
        {
            case SetupAction.Install when Role == PcRole.Workstation:
            case SetupAction.ChangeAddress or SetupAction.RemoveServer:
                yield return SetupPage.Server;
                break;
        }

        if (Action is SetupAction.Install or SetupAction.Update or SetupAction.AddServer && Needs.AsksPassword)
        {
            yield return SetupPage.Postgres;
        }

        if (Action is not (SetupAction.Update or SetupAction.Uninstall))
        {
            yield return SetupPage.Ready;
        }

        yield return SetupPage.Progress;
        yield return SetupPage.Done;
    }

    private static int IndexOf(IReadOnlyList<SetupPage> flow, SetupPage page)
    {
        for (var i = 0; i < flow.Count; i++)
        {
            if (flow[i] == page)
            {
                return i;
            }
        }

        return -1;
    }

    private string StepName(SetupPage page) => page switch
    {
        SetupPage.Role => "This PC",
        SetupPage.Server => "MMS Server",
        SetupPage.Postgres => "PostgreSQL",
        SetupPage.Progress => Action == SetupAction.Uninstall ? "Removing" : "Installing",
        SetupPage.Done when Page == SetupPage.Failed => "Not finished",
        _ => page.ToString(),
    };

    // The page, what it shows worked out before it's shown (the Ready page's port, the one server found picked), then
    // its search started.
    private void GoTo(SetupPage page)
    {
        pageWork.Cancel();
        pageWork.Dispose();
        pageWork = new CancellationTokenSource();
        Page = page;
        switch (page)
        {
            case SetupPage.Server when FoundServers.Count > 0:
                PickOnlyServer();
                break;
            case SetupPage.Ready:
                ChoosePostgresPort();
                break;
        }

        Changed();
        if (page == SetupPage.Role || (page == SetupPage.Server && FoundServers.Count == 0))
        {
            _ = SearchAsync();
        }
    }

    /// <summary>Stops a page's search or check that's still running.</summary>
    public void Dispose()
    {
        pageWork.Cancel();
        pageWork.Dispose();
    }

    private void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
}

/// <summary>The exit codes setup ends with, as Windows Installer's.</summary>
public static class ExitCodes
{
    public const int Success = 0;

    /// <summary>ERROR_INSTALL_USEREXIT.</summary>
    public const int Cancelled = 1602;

    /// <summary>ERROR_SUCCESS_REBOOT_REQUIRED.</summary>
    public const int RestartNeeded = 3010;

    /// <summary>ERROR_INSTALL_FAILURE.</summary>
    public const int Failed = 1603;
}
