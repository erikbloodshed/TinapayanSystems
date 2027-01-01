using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;

namespace Tinapayan.Shared.Core.Services;

/// <summary>
/// Setting up the app's account on this PC's PostgreSQL, the first time the app opens there (the sign-in panel): whether
/// it's needed, then the account made with the password of PostgreSQL's postgres account, or, when another Windows user
/// of the PC made it or the server is another PC's, its own password kept for this user too. A refusal is a <see cref="BusinessRuleException"/>.
/// </summary>
public interface IServerSetup
{
    /// <summary>The app's account on the server.</summary>
    string Role { get; }

    /// <summary>The server, as a message names it.</summary>
    string Server { get; }

    /// <inheritdoc cref="IServerAccount.OtherPc"/>
    string? OtherPc { get; }

    /// <summary>What to do about a server that doesn't let the app in for good (<paramref name="access"/>), or null where the app's password would help, or it isn't the server.</summary>
    string? WhatToDo(ServerAccess? access);

    /// <summary>What's asked for where a password would help, and where it is: postgres's, or the app's account's own.</summary>
    string WhatIsAsked(bool needsRolePassword);

    /// <inheritdoc cref="IServerAccount.CheckAsync"/>
    Task<ServerAccess> CheckAsync(CancellationToken cancellationToken);

    /// <inheritdoc cref="IServerAccount.SetUpAsync"/>
    Task<AccountSetUp> SetUpAsync(string superuserPassword, CancellationToken cancellationToken);

    /// <inheritdoc cref="IServerAccount.KeepPasswordAsync"/>
    Task KeepPasswordAsync(string rolePassword, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IServerSetup"/>
/// <param name="app">The app's name.</param>
public sealed class ServerSetup(IServerAccount account, string app) : IServerSetup
{
    public string Role => account.Role;

    public string Server => account.Server;

    public string? OtherPc => account.OtherPc;

    public string? WhatToDo(ServerAccess? access) => access switch
    {
        ServerAccess.NotAnswering when OtherPc is { } off =>
            $"The database is on {off}, which is not answering ({Server}). Check that {off} is on and on the "
            + "business's network, and that its PostgreSQL service (postgresql-x64-19) is running. Then press Try Again.",
        ServerAccess.NotAnswering =>
            $"PostgreSQL is not answering on this computer ({Server}). If it is not installed yet, install "
            + "PostgreSQL 19. If it is, start its service (postgresql-x64-19) in Windows' Services. Then press Try Again.",
        ServerAccess.NotLetIn =>
            $"The database is on {OtherPc}, which does not give the business's other computers access. On {OtherPc}, run "
            + $"{app}'s setup and choose to allow the other computers to use its database. Then press Try Again here.",
        _ => null,
    };

    public string WhatIsAsked(bool needsRolePassword) => (OtherPc, needsRolePassword) switch
    {
        ({ } pc, _) => $"{app}'s database is on {pc}. Type the password of the application's account there, {Role}, to keep it for this Windows user: "
            + $"it is in the pgpass.conf (in %APPDATA%\\postgresql) of the Windows user who set {app} up on {pc}.",
        (_, true) => $"{app}'s account on PostgreSQL, {Role}, is there already: another Windows user of this computer set it up. "
            + "Type its password, which is in that user's pgpass.conf (in %APPDATA%\\postgresql), to keep it for you too.",
        _ => $"{app} cannot sign in to PostgreSQL on this computer yet. Type the password of PostgreSQL's postgres account, chosen when PostgreSQL was installed: "
            + $"the application then makes its own account there ({Role}) and keeps its password for this Windows user.",
    };

    public Task<ServerAccess> CheckAsync(CancellationToken cancellationToken) => account.CheckAsync(cancellationToken);

    public Task<AccountSetUp> SetUpAsync(string superuserPassword, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(superuserPassword))
        {
            throw new BusinessRuleException("Type the password of PostgreSQL's postgres account.");
        }

        return account.SetUpAsync(superuserPassword, cancellationToken);
    }

    public Task KeepPasswordAsync(string rolePassword, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(rolePassword))
        {
            throw new BusinessRuleException($"Type the password of {account.Role}.");
        }

        return account.KeepPasswordAsync(rolePassword, cancellationToken);
    }
}
