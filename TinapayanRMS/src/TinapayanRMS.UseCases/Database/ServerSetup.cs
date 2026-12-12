using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;

namespace TinapayanRMS.UseCases.Database;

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

    /// <inheritdoc cref="IServerAccount.CheckAsync"/>
    Task<ServerAccess> CheckAsync(CancellationToken cancellationToken);

    /// <inheritdoc cref="IServerAccount.SetUpAsync"/>
    Task<AccountSetUp> SetUpAsync(string superuserPassword, CancellationToken cancellationToken);

    /// <inheritdoc cref="IServerAccount.KeepPasswordAsync"/>
    Task KeepPasswordAsync(string rolePassword, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IServerSetup"/>
public sealed class ServerSetup(IServerAccount account) : IServerSetup
{
    public string Role => account.Role;

    public string Server => account.Server;

    public string? OtherPc => account.OtherPc;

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
