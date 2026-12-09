using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Accounts;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>
/// Settings → Server, an administrator's alone (docs/plan/server.md): who is signed in where (ending a sign-in), how long a
/// sign-in lasts and when a window locks itself, and the server's backups.
/// </summary>
public sealed class ServerState : ScreenState
{
    private readonly IServerSettings _settings;
    private readonly IServerLink _server;

    public ServerState(IServerSettings settings, IServerLink server, ILogger logger)
        : base(logger)
    {
        _settings = settings;
        _server = server;
        LoadCommand = new ScreenCommand(() => LoadSafelyAsync(LoadAsync));
        SaveSecurityCommand = new ScreenCommand(() => RunSafelyAsync(SaveSecurityAsync));
        BackUpCommand = new ScreenCommand(() => RunSafelyAsync(BackUpAsync));
    }

    public ScreenCommand LoadCommand { get; }

    public ScreenCommand SaveSecurityCommand { get; }

    public ScreenCommand BackUpCommand { get; }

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
}
