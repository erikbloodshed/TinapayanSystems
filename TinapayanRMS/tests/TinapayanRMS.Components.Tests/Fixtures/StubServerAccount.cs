using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;

namespace TinapayanRMS.Components.Tests.Fixtures;

/// <summary>
/// PostgreSQL's account for the app, for the component tests, which have no server: as <see cref="Access"/> says, until
/// <see cref="SuperuserPassword"/> sets it up, which lets the app in (<see cref="StubDatabaseUpdater.Unreachable"/> cleared).
/// </summary>
public sealed class StubServerAccount(StubDatabaseUpdater database) : IServerAccount
{
    public const string SuperuserPassword = "postgres 18";

    public ServerAccess Access { get; set; } = ServerAccess.Ready;

    public string Role => "tinapayanrms";

    public string Server => "localhost, port 5432";

    public string? OtherPc { get; init; }

    public Task<ServerAccess> CheckAsync(CancellationToken cancellationToken) => Task.FromResult(Access);

    public Task<AccountSetUp> SetUpAsync(string superuserPassword, CancellationToken cancellationToken)
    {
        if (superuserPassword != SuperuserPassword)
        {
            throw new BusinessRuleException("That isn't the password of PostgreSQL's postgres account.");
        }

        Access = ServerAccess.Ready;
        database.Unreachable = false;
        return Task.FromResult(AccountSetUp.Created);
    }

    public Task KeepPasswordAsync(string rolePassword, CancellationToken cancellationToken) => throw new NotSupportedException();
}