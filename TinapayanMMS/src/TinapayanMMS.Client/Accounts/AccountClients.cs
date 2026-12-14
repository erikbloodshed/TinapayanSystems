using TinapayanMMS.Client.Connection;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Status;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Client.Accounts;

/// <summary>ISignIn over the wire: <c>/api/v1/accounts</c>, with no session (docs/plan/server.md).</summary>
public sealed class SignInClient(ServerConnection server, SessionToken session) : ISignIn
{
    public Task<SignInStatus> GetStatusAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/accounts/sign-in-status", WireJson.Default.SignInStatus, cancellationToken);

    public async Task<SignedIn> CreateFirstAdministratorAsync(FirstAdministratorRequest request, CancellationToken cancellationToken) =>
        Kept(await server.PostAsync("/api/v1/accounts/first-administrator", request, WireJson.Default.FirstAdministratorRequest, WireJson.Default.SignedIn, cancellationToken));

    public async Task<SignedIn> SignInAsync(SignInRequest request, CancellationToken cancellationToken) =>
        Kept(await server.PostAsync("/api/v1/accounts/sign-in", request, WireJson.Default.SignInRequest, WireJson.Default.SignedIn, cancellationToken));

    // Every request after it carries the session's token.
    private SignedIn Kept(SignedIn signedIn)
    {
        session.Set(signedIn.Token);
        return signedIn;
    }
}

/// <summary>IMyAccount over the wire: <c>/api/v1/accounts/me</c>.</summary>
public sealed class MyAccountClient(ServerConnection server, SessionToken session) : IMyAccount
{
    public Task<SignedInUser> GetAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/accounts/me", WireJson.Default.SignedInUser, cancellationToken);

    public Task ChangePasswordAsync(PasswordChange change, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/accounts/me/password", change, WireJson.Default.PasswordChange, cancellationToken);

    public Task<SignedInUser> SetDefaultLocationAsync(DefaultLocationChange change, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/accounts/me/default-location", change, WireJson.Default.DefaultLocationChange, WireJson.Default.SignedInUser, cancellationToken);

    public async Task SignOutAsync(CancellationToken cancellationToken)
    {
        try
        {
            await server.PostAsync("/api/v1/accounts/me/sign-out", cancellationToken);
        }
        finally
        {
            session.End();
        }
    }
}

/// <summary>IUserEditor over the wire: <c>/api/v1/users</c>.</summary>
public sealed class UserEditorClient(ServerConnection server) : IUserEditor
{
    public Task<IReadOnlyList<UserDetail>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/users", WireJson.Default.IReadOnlyListUserDetail, cancellationToken);

    public async Task<int> SaveAsync(UserSaveRequest request, CancellationToken cancellationToken) =>
        (int)(await server.PostAsync("/api/v1/users", request, WireJson.Default.UserSaveRequest, WireJson.Default.IdResult, cancellationToken)).Id;
}

/// <summary>IServerSettings over the wire: <c>/api/v1/server</c>.</summary>
public sealed class ServerSettingsClient(ServerConnection server) : IServerSettings
{
    public Task<IReadOnlyList<SessionInfo>> ListSessionsAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/server/sessions", WireJson.Default.IReadOnlyListSessionInfo, cancellationToken);

    public Task EndSessionAsync(long sessionId, CancellationToken cancellationToken) =>
        server.PostAsync(FormattableString.Invariant($"/api/v1/server/sessions/{sessionId}/end"), cancellationToken);

    public Task<SecuritySettingsDetail> GetSecurityAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/server/security", WireJson.Default.SecuritySettingsDetail, cancellationToken);

    public Task SaveSecurityAsync(SecuritySettingsDetail settings, CancellationToken cancellationToken) =>
        server.PutAsync("/api/v1/server/security", settings, WireJson.Default.SecuritySettingsDetail, cancellationToken);

    public Task<IReadOnlyList<ApplicationCore.Interfaces.BackupFile>> ListBackupsAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/server/backups", WireJson.Default.IReadOnlyListBackupFile, cancellationToken);

    public async Task<string> BackUpNowAsync(CancellationToken cancellationToken) =>
        (await server.PostAsync("/api/v1/server/backups", new TextResult(string.Empty), WireJson.Default.TextResult, WireJson.Default.TextResult, cancellationToken)).Text;

    public Task<BackupStatus> GetBackupStatusAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/server/backups/status", WireJson.Default.BackupStatus, cancellationToken);

    public Task<BackupStatus> SetBackupCopyFolderAsync(string? folder, CancellationToken cancellationToken) =>
        server.PostAsync("/api/v1/server/backups/copy-folder", new BackupCopyFolder(folder), WireJson.Default.BackupCopyFolder, WireJson.Default.BackupStatus, cancellationToken);
}

/// <summary>IServerAbout over the wire: <c>/api/v1/server/about</c>.</summary>
public sealed class ServerAboutClient(ServerConnection server) : IServerAbout
{
    public Task<ServerAbout> GetAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/server/about", WireJson.Default.ServerAbout, cancellationToken);
}

/// <summary>IMasterReset over the wire: <c>/api/v1/server/reset</c>.</summary>
public sealed class MasterResetClient(ServerConnection server) : IMasterReset
{
    public async Task<string> ResetAsync(MasterResetRequest request, CancellationToken cancellationToken) =>
        (await server.PostAsync("/api/v1/server/reset", request, WireJson.Default.MasterResetRequest, WireJson.Default.TextResult, cancellationToken)).Text;
}

/// <summary>IAppKeys over the wire: <c>/api/v1/server/app-keys</c>.</summary>
public sealed class AppKeysClient(ServerConnection server) : IAppKeys
{
    public Task<IReadOnlyList<AppKeyDetail>> ListAsync(CancellationToken cancellationToken) =>
        server.GetAsync("/api/v1/server/app-keys", ProductionWireJson.Default.IReadOnlyListAppKeyDetail, cancellationToken);

    public async Task<string> CreateAsync(AppKeyRequest request, CancellationToken cancellationToken) =>
        (await server.PostAsync("/api/v1/server/app-keys", request, ProductionWireJson.Default.AppKeyRequest, WireJson.Default.TextResult, cancellationToken)).Text;

    public Task RemoveAsync(int id, CancellationToken cancellationToken) =>
        server.DeleteAsync($"/api/v1/server/app-keys/{id}", cancellationToken);
}
