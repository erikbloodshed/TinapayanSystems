using System.Globalization;

namespace TinapayanMMS.Setup.Core;

/// <summary>
/// What a run installs, for Burn's plan to read on its own thread: which prerequisites, and whether MMS Server's feature
/// is installed. Fixed once the run starts.
/// </summary>
public sealed record PlannedRun(SetupAction Action, PcRole Role, SetupNeeds Needs)
{
    /// <summary>Whether a prerequisite is installed; null for the MSI, whose state is Burn's for the action.</summary>
    public bool? Installs(string packageId) =>
        packageId == SetupPackages.TinapayanMMS ? null : SetupPlanRules.InstallsPrerequisite(Needs, Action, packageId);

    /// <summary>Whether the MSI's Server feature is to be there; null on an uninstall, which takes everything.</summary>
    public bool? ServerFeature => Action == SetupAction.Uninstall ? null : Role == PcRole.Server;
}

/// <summary>The Ready page, the install itself as Burn reports it, and the Done and Failed pages.</summary>
public sealed partial class SetupState
{
    private const int UserExit = unchecked((int)0x80070642);
    private int cachePercent;
    private int executePercent;
    private bool anythingToCache;
    private string? lastError;
    private int exitCode;

    /// <summary>What the run installs, once it's started.</summary>
    public PlannedRun? Planned { get; private set; }

    public int Percent { get; private set; }

    /// <summary>The Progress page's title.</summary>
    public string ProgressHeading => Action switch
    {
        SetupAction.Uninstall => "Removing TinapayanMMS",
        SetupAction.Update => "Updating TinapayanMMS",
        _ => "Installing TinapayanMMS",
    };

    public string ProgressText { get; private set; } = "";

    /// <summary>Cancel was pressed while installing: Burn's next event is told to stop.</summary>
    public bool CancelRequested { get; private set; }

    public bool RestartNeeded { get; private set; }

    public string? FailureText { get; private set; }

    /// <summary>Burn's log of this run.</summary>
    public string? LogFile { get; set; }

    private bool openAppNow = true;

    public bool OpenAppNow
    {
        get => openAppNow;
        set
        {
            openAppNow = value;
            Changed();
        }
    }

    public bool CanOpenApp => Action is not (SetupAction.Uninstall) && Page == SetupPage.Done && !RestartNeeded;

    /// <summary>On the server's PC: the address the other PCs' setups and apps reach MMS Server at.</summary>
    public string? AddressForOthers { get; private set; }

    /// <summary>On the server's PC: its certificate's fingerprint, for the other PCs to compare.</summary>
    public string? FingerprintForOthers { get; private set; }

    /// <summary>The postgres password setup made, shown once on the Done page for pgAdmin.</summary>
    public string? GeneratedPostgresPassword { get; private set; }

    /// <summary>Where the postgres password is kept, said on the Done page of the server's PC.</summary>
    public string? KeptPasswordNote { get; private set; }

    /// <summary>The server's PC is on a Public network, which keeps the other PCs from reaching it.</summary>
    public bool PublicNetwork { get; private set; }

    public string DoneText => Action switch
    {
        SetupAction.Uninstall => "TinapayanMMS was removed from this PC. PostgreSQL, .NET and the shop's data are still here.",
        SetupAction.Repair => "TinapayanMMS was repaired.",
        SetupAction.RemoveServer => $"MMS Server was taken off this PC. The shop's data is still in PostgreSQL; the app reaches MMS Server at {ChosenServer().Address}.",
        SetupAction.ChangeAddress => $"The app on this PC now reaches MMS Server at {ChosenServer().Address}.",
        SetupAction.Update => $"TinapayanMMS was updated to {Machine.SetupVersion}.",
        _ => RoleAfter == PcRole.Server
            ? "TinapayanMMS and MMS Server are installed, and MMS Server is running."
            : "TinapayanMMS is installed.",
    } + (RestartNeeded ? " Restart this PC to finish." : "");

    /// <summary>The Ready page: what's installed, what's downloaded, and what's there already.</summary>
    public IReadOnlyList<ReadyItem> ReadyItems => [.. Ready()];

    private IEnumerable<ReadyItem> Ready()
    {
        var needs = Needs;
        var installing = Action is SetupAction.Install or SetupAction.Update or SetupAction.AddServer;
        string[] used = RoleAfter == PcRole.Server
            ? [SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.AspNetCoreRuntime, SetupPackages.PostgreSql]
            : [SetupPackages.WebView2, SetupPackages.DotNetRuntime];
        if (installing)
        {
            foreach (var id in used)
            {
                yield return new ReadyItem(SetupPackages.NameOf(id), needs.Prerequisites.Contains(id) ? SizeOf(id) : "Already on this PC");
            }
        }

        var address = ChosenServer().Address ?? Machine.ServerAddress;
        yield return new ReadyItem($"TinapayanMMS {Machine.SetupVersion}", Action switch
        {
            SetupAction.RemoveServer => $"MMS Server is taken off this PC; the shop's data stays in PostgreSQL. The app reaches MMS Server at {address}.",
            SetupAction.ChangeAddress => $"The app reaches MMS Server at {address}.",
            SetupAction.Repair => "Every file of it put back as installed, its settings kept.",
            _ when RoleAfter == PcRole.Server => "The app, and MMS Server as a Windows service, for every Windows user of this PC.",
            _ => $"The app, for every Windows user of this PC, reaching MMS Server at {address}.",
        });

        if (installing && needs.Password == PasswordSource.Generate)
        {
            yield return new ReadyItem("The postgres password",
                "Setup makes PostgreSQL's postgres password, keeps it for this PC's administrators, and shows it at the end.");
        }

        if (installPort is { } port && port != PostgresPortRules.Default)
        {
            yield return new ReadyItem("PostgreSQL's port", $"PostgreSQL gets port {port}: something on this PC has 5432 already.");
        }
    }

    private string SizeOf(string packageId) =>
        Machine.Packages.TryGetValue(packageId, out var size)
            ? (size.Included ? "In this setup, " : "Downloads ") + Megabytes(size.Bytes)
            : "Installed by setup";

    private static string Megabytes(long bytes) =>
        string.Format(CultureInfo.InvariantCulture, "{0:0} MB", Math.Max(1, bytes / (1024.0 * 1024.0)));

    /// <summary>The install starts: the bundle's variables set, and Burn asked to plan.</summary>
    private void BeginInstall()
    {
        var needs = Needs;
        var server = ChosenServer();
        GeneratedPostgresPassword = null;
        if (SetupPlanRules.InstallsPrerequisite(needs, Action, SetupPackages.PostgreSql))
        {
            ChoosePostgresPort();
            if (installPort is null)
            {
                Fail("PostgreSQL needs a port, and every one from 5432 to 5499 is taken on this PC.", ExitCodes.Failed);
                return;
            }

            if (needs.Password == PasswordSource.Generate)
            {
                GeneratedPostgresPassword = PasswordGenerator.New();
            }
        }

        var choices = new SetupChoices
        {
            Action = Action,
            Role = RoleAfter,
            ServerAddress = server.Address,
            ServerFingerprint = server.Fingerprint,
            PostgresPassword = GeneratedPostgresPassword ?? (needs.AsksPassword ? postgresPassword : null),
            PostgresPort = installPort ?? postgresPort,
            RolePassword = RoleAfter == PcRole.Server ? host.OwnRolePassword() : null,
        };
        Run(choices);
    }

    private void Run(SetupChoices choices)
    {
        foreach (var variable in SetupPlanRules.Variables(Machine, choices))
        {
            burn.SetVariable(variable.Name, variable.Value, variable.Secret);
        }

        Planned = new PlannedRun(Action, RoleAfter, Needs);
        burn.Log($"TinapayanMMS setup: {Action}, {RoleAfter}, installing [{string.Join(", ", Planned.Needs.Prerequisites)}], postgres password {Planned.Needs.Password}.");
        GoTo(SetupPage.Progress);
        ProgressText = Action == SetupAction.Uninstall ? "Getting ready to remove TinapayanMMS…" : "Getting ready…";
        Changed();
        // A change of role or of server is a repair with the Server feature added or taken away: the repair writes the
        // app's installation.ini again, with the server's address, which a plain change of features leaves as it was.
        burn.Plan(Action switch
        {
            SetupAction.Install or SetupAction.Update => BurnAction.Install,
            SetupAction.Uninstall => BurnAction.Uninstall,
            _ => BurnAction.Repair,
        });
    }

    /// <summary>Burn has planned: it installs, or says why it can't.</summary>
    public void PlanFinished(int status)
    {
        if (status < 0)
        {
            Fail(lastError ?? "Setup couldn't work out what to install.", status);
            return;
        }

        burn.Apply();
    }

    /// <summary>Part of a package downloaded (or copied out of setup).</summary>
    public void Caching(string packageId, long done, long total, int overallPercent)
    {
        anythingToCache = true;
        cachePercent = overallPercent;
        if (total > 0 && !(Machine.Packages.TryGetValue(packageId, out var size) && size.Included))
        {
            ProgressText = $"Downloading {SetupPackages.NameOf(packageId)}… {Megabytes(done)} of {Megabytes(total)}";
        }

        UpdatePercent();
    }

    /// <summary>A package starts installing (or being removed).</summary>
    public void Executing(string packageId, bool removing)
    {
        ProgressText = packageId switch
        {
            SetupPackages.PostgreSql => "Installing PostgreSQL 19 and pgAdmin (a few minutes)…",
            SetupPackages.TinapayanMMS when removing => "Removing TinapayanMMS…",
            SetupPackages.TinapayanMMS => $"Installing TinapayanMMS {Machine.SetupVersion}…",
            _ => $"Installing the {SetupPackages.NameOf(packageId)}…",
        };
        Changed();
    }

    /// <summary>The MSI starts one of its actions: the ones worth saying get their words.</summary>
    public void MsiAction(string action)
    {
        var text = action switch
        {
            SetupPackages.SetupServerAction => "Setting MMS Server up in PostgreSQL…",
            "StartServices" when RoleAfter == PcRole.Server => "Starting MMS Server…",
            "StopServices" when Machine.HasServer => "Stopping MMS Server…",
            _ => null,
        };
        if (text is not null)
        {
            ProgressText = text;
            Changed();
        }
    }

    public void ExecuteProgress(int overallPercent)
    {
        executePercent = overallPercent;
        UpdatePercent();
    }

    /// <summary>Burn reports a failure: kept for the Failed page.</summary>
    public void ErrorReported(string? packageId, string? message)
    {
        lastError = packageId switch
        {
            SetupPackages.TinapayanMMS when RoleAfter == PcRole.Server && Action != SetupAction.Uninstall =>
                $"{message?.Trim()} If it happened setting MMS Server up, what it did is in %ProgramData%\\TinapayanMMS\\Server\\setup.log.",
            SetupPackages.PostgreSql => $"PostgreSQL 19 couldn't be installed. {message?.Trim()} Its installer's log is in %TEMP% (install-postgresql.log).",
            null => message?.Trim(),
            _ => $"{SetupPackages.NameOf(packageId)} couldn't be installed. {message?.Trim()}",
        };
    }

    /// <summary>Burn has finished: Done, or Failed with what went wrong.</summary>
    public void Finished(int status, bool restartNeeded)
    {
        if (status == UserExit || (CancelRequested && status < 0))
        {
            Fail("Setup was stopped. TinapayanMMS was left as it was; what was installed before it (such as .NET) stays.", ExitCodes.Cancelled);
            return;
        }

        if (status < 0)
        {
            Fail(lastError ?? $"Setup couldn't finish (error 0x{status:X8}).", status);
            return;
        }

        RestartNeeded = restartNeeded;
        exitCode = restartNeeded ? ExitCodes.RestartNeeded : ExitCodes.Success;
        Percent = 100;
        if (RoleAfter == PcRole.Server && Action != SetupAction.Uninstall)
        {
            AddressForOthers = ServerAddressRules.ForPc(Machine.ComputerName);
            FingerprintForOthers = host.InstalledServerFingerprint();
            PublicNetwork = host.OnPublicNetwork();
            KeptPasswordNote = Planned?.Needs.Password is PasswordSource.None
                ? null
                : "The postgres password is kept in %ProgramData%\\TinapayanMMS\\Postgres\\pgpass.conf, which only this PC's administrators can open.";
        }

        GoTo(SetupPage.Done);
    }

    /// <summary>Close on the last page: the app opened if ticked, and setup ends with its exit code.</summary>
    public void Close()
    {
        if (CanOpenApp && OpenAppNow)
        {
            host.OpenApp();
        }

        burn.Close(Page is SetupPage.Done or SetupPage.Failed ? exitCode : ExitCodes.Cancelled);
    }

    private void Fail(string text, int code)
    {
        FailureText = text;
        exitCode = code < 0 ? code : code == 0 ? ExitCodes.Failed : code;
        burn.Log($"TinapayanMMS setup failed: {text}");
        GoTo(SetupPage.Failed);
    }

    // Setup's own folder holds what it carries, so that part is quick: the bar is the install's alone when nothing's
    // downloaded, half and half when something is (as WiX's own setup window counts it).
    private void UpdatePercent()
    {
        var percent = anythingToCache ? (cachePercent + executePercent) / 2 : executePercent;
        if (percent != Percent)
        {
            Percent = Math.Min(100, Math.Max(0, percent));
        }

        Changed();
    }
}
