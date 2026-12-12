using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.Accounts;

/// <summary>
/// Settings → Server, an administrator's alone (docs/plan/server.md): who is signed in where, ending a sign-in, the session
/// hours and auto-lock, and the backups.
/// </summary>
public interface IServerSettings
{
    Task<IReadOnlyList<SessionInfo>> ListSessionsAsync(CancellationToken cancellationToken);

    Task EndSessionAsync(long sessionId, CancellationToken cancellationToken);

    Task<SecuritySettingsDetail> GetSecurityAsync(CancellationToken cancellationToken);

    Task SaveSecurityAsync(SecuritySettingsDetail settings, CancellationToken cancellationToken);

    Task<IReadOnlyList<BackupFile>> ListBackupsAsync(CancellationToken cancellationToken);

    /// <summary>Backs the database up now; the backup's file name.</summary>
    Task<string> BackUpNowAsync(CancellationToken cancellationToken);
}

/// <inheritdoc cref="IServerSettings"/>
internal sealed class ServerSettings(
    ISessionRepository sessions,
    ISecuritySettingsRepository security,
    IServerBackups backups,
    ICurrentUser current,
    TimeProvider clock,
    IChangeFeed changes) : IServerSettings
{
    public const int MaxSessionHours = 168;

    public async Task<IReadOnlyList<SessionInfo>> ListSessionsAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        return [.. (await sessions.ListRunningAsync(clock.GetLocalNow().DateTime, cancellationToken))
            .Select(s => new SessionInfo(s.Id, s.User!.UserName, s.User.FullName, s.PcName, s.StartedAt, s.LastSeenAt, s.Id == current.SessionId))];
    }

    public async Task EndSessionAsync(long sessionId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        await sessions.EndAsync(sessionId, clock.GetLocalNow().DateTime, cancellationToken);
        changes.Published(ChangeArea.ServerSettings, sessionId);
    }

    public async Task<SecuritySettingsDetail> GetSecurityAsync(CancellationToken cancellationToken)
    {
        var settings = await security.GetAsync(cancellationToken);
        return new SecuritySettingsDetail(settings.SessionHours, settings.AutoLockMinutes);
    }

    public async Task SaveSecurityAsync(SecuritySettingsDetail settings, CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        if (settings.SessionHours is < 1 or > MaxSessionHours)
        {
            throw new BusinessRuleException($"A sign-in lasts from 1 to {MaxSessionHours} hours.");
        }

        PasswordRules.EnsureValidAutoLock(settings.AutoLockMinutes);
        await security.SaveAsync(
            new SecuritySettings { SessionHours = settings.SessionHours, AutoLockMinutes = settings.AutoLockMinutes },
            cancellationToken);
        changes.Published(ChangeArea.ServerSettings, SecuritySettings.SingletonId);
    }

    public Task<IReadOnlyList<BackupFile>> ListBackupsAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        return Task.FromResult(backups.List());
    }

    public async Task<string> BackUpNowAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        var file = Path.GetFileName(await backups.BackUpAsync(BackupKind.Manual, cancellationToken));
        changes.Published(ChangeArea.ServerSettings, 0);
        return file;
    }
}
