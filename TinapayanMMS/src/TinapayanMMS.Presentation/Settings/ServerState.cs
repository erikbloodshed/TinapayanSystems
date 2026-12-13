using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.UseCases.Accounts;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>
/// Settings → Server, an administrator's alone (docs/plan/server.md): who is signed in where (ending a sign-in), how long a
/// sign-in lasts and when a window locks itself, the server's backups, and the master reset (docs/adr/0028).
/// </summary>
public sealed class ServerState : ScreenState
{
    private readonly IServerSettings _settings;
    private readonly IServerLink _server;
    private readonly IMasterReset _reset;
    private readonly ResetAnnouncer _announcer;

    public ServerState(IServerSettings settings, IServerLink server, IMasterReset reset, ResetAnnouncer announcer, ILogger logger)
        : base(logger)
    {
        _settings = settings;
        _server = server;
        _reset = reset;
        _announcer = announcer;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        SaveSecurityCommand = new ScreenCommand(() => RunSafelyAsync(SaveSecurityAsync));
        BackUpCommand = new ScreenCommand(() => RunSafelyAsync(BackUpAsync));
        SaveCopyFolderCommand = new ScreenCommand(() => RunSafelyAsync(() => SetCopyFolderAsync(CopyFolder)));
        StopCopyingCommand = new ScreenCommand(() => RunSafelyAsync(() => SetCopyFolderAsync(null)), () => BackupStatus?.CopyFolder is not null);
        ResetCommand = new ScreenCommand(() => RunSafelyAsync(ResetAsync));
    }

    /// <summary>The master reset; it runs once at a time, and the window loads afresh once it's done (ResetAnnouncer).</summary>
    public ScreenCommand ResetCommand { get; }

    private string _resetWord = string.Empty;

    /// <summary>The word typed to say a master reset is meant: RESET.</summary>
    public string ResetWord
    {
        get => _resetWord;
        set => RaiseAndSetIfChanged(ref _resetWord, value ?? string.Empty);
    }

    private string _resetPassword = string.Empty;

    /// <summary>The administrator's own password, asked again for a master reset; cleared after each try.</summary>
    public string ResetPassword
    {
        get => _resetPassword;
        set => RaiseAndSetIfChanged(ref _resetPassword, value ?? string.Empty);
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand SaveSecurityCommand { get; }

    public ScreenCommand BackUpCommand { get; }

    /// <summary>Sets the folder typed as the second one, and copies the newest automatic backup there now.</summary>
    public ScreenCommand SaveCopyFolderCommand { get; }

    /// <summary>Stops copying automatic backups anywhere else. What was copied stays.</summary>
    public ScreenCommand StopCopyingCommand { get; }

    public string ServerName => _server.ServerName;

    /// <summary>The server certificate's fingerprint this PC trusts, for the other PCs to compare theirs with.</summary>
    public string? Fingerprint => _server.TrustedFingerprint;

    private IReadOnlyList<SessionInfo> _sessions = [];

    public IReadOnlyList<SessionInfo> Sessions
    {
        get => _sessions;
        private set => RaiseAndSetIfChanged(ref _sessions, value);
    }

    private IReadOnlyList<BackupFile> _backups = [];

    public IReadOnlyList<BackupFile> Backups
    {
        get => _backups;
        private set => RaiseAndSetIfChanged(ref _backups, value);
    }

    private BackupStatus? _backupStatus;

    /// <summary>How the server's backups stand (docs/adr/0037); null until read.</summary>
    public BackupStatus? BackupStatus
    {
        get => _backupStatus;
        private set
        {
            if (RaiseAndSetIfChanged(ref _backupStatus, value))
            {
                StopCopyingCommand.Refresh();
            }
        }
    }

    private string _copyFolder = string.Empty;

    /// <summary>The second folder as typed: a path on the server's PC, which this one may not see.</summary>
    public string CopyFolder
    {
        get => _copyFolder;
        set => RaiseAndSetIfChanged(ref _copyFolder, value ?? string.Empty);
    }

    private int _sessionHours;

    public int SessionHours
    {
        get => _sessionHours;
        set => RaiseAndSetIfChanged(ref _sessionHours, value);
    }

    private int _autoLockMinutes;

    public int AutoLockMinutes
    {
        get => _autoLockMinutes;
        set => RaiseAndSetIfChanged(ref _autoLockMinutes, value);
    }

    public Task EndSessionAsync(SessionInfo session) => RunSafelyAsync(async () =>
    {
        await _settings.EndSessionAsync(session.Id, CancellationToken.None);
        Sessions = await _settings.ListSessionsAsync(CancellationToken.None);
        SuccessMessage = $"{session.FullName}'s sign-in on {session.PcName} is ended.";
    });

    private async Task LoadAsync()
    {
        Sessions = await _settings.ListSessionsAsync(CancellationToken.None);
        var security = await _settings.GetSecurityAsync(CancellationToken.None);
        (SessionHours, AutoLockMinutes) = (security.SessionHours, security.AutoLockMinutes);
        Show(await _settings.GetBackupStatusAsync(CancellationToken.None));
        Backups = await _settings.ListBackupsAsync(CancellationToken.None);
    }

    private async Task SaveSecurityAsync()
    {
        await _settings.SaveSecurityAsync(new SecuritySettingsDetail(SessionHours, AutoLockMinutes), CancellationToken.None);
        SuccessMessage = "Saved. A sign-in made from now on follows it.";
    }

    private async Task BackUpAsync()
    {
        var file = await _settings.BackUpNowAsync(CancellationToken.None);
        Backups = await _settings.ListBackupsAsync(CancellationToken.None);
        SuccessMessage = $"Backed up, as {file}.";
    }

    private async Task SetCopyFolderAsync(string? folder)
    {
        var status = await _settings.SetBackupCopyFolderAsync(folder, CancellationToken.None);
        Show(status, typed: true);
        SuccessMessage = status switch
        {
            { CopyFolder: null } => "Automatic backups aren't copied anywhere else now. What was copied is still there.",
            { CopyProblem: null } => $"Each automatic backup is copied to {status.CopyFolder} too, starting with the newest.",
            _ => null,
        };
    }

    // A folder being typed is left alone when the server's backups change meanwhile.
    private void Show(BackupStatus status, bool typed = false)
    {
        if (typed || CopyFolder == (BackupStatus?.CopyFolder ?? string.Empty))
        {
            CopyFolder = status.CopyFolder ?? string.Empty;
        }

        BackupStatus = status;
    }

    private async Task ResetAsync()
    {
        string file;
        try
        {
            file = await _reset.ResetAsync(new MasterResetRequest(ResetPassword, ResetWord), CancellationToken.None);
        }
        finally
        {
            ResetPassword = string.Empty;
        }

        ResetWord = string.Empty;
        _announcer.Announce($"MMS is reset: everything is as on the day it was installed, but your account. How it was before is backed up on the server's PC, as {file}.");
    }
}
