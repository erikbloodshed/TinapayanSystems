namespace TinapayanMMS.Setup.Core;

/// <summary>What setup asks of this PC as it decides what to do: Setup.Tests has a fake.</summary>
public interface ISetupHost
{
    /// <summary>Whether nothing on this PC listens on a TCP port.</summary>
    bool IsPortFree(int port);

    /// <summary>Whether a network this PC is on is a Public one in Windows, which keeps the other PCs out.</summary>
    bool OnPublicNetwork();

    /// <summary>The tinapayanmms role's password in the installing user's own pgpass.conf, if they have it (a developer's PC).</summary>
    string? OwnRolePassword();
}

/// <summary>Finds and checks MMS Servers (<see cref="ServerFinder"/>, <see cref="ServerProbe"/>).</summary>
public interface IServerLookup
{
    Task<IReadOnlyList<ServerCheck>> FindAsync(CancellationToken ct);

    Task<ServerCheck> CheckAsync(string address, string? trusted, CancellationToken ct);
}

/// <summary>Checks the postgres account's password against this PC's PostgreSQL 19 (<see cref="PostgresCheck"/>).</summary>
public interface IPostgresPasswordCheck
{
    Task<PostgresCheckResult> CheckAsync(Machine machine, string password, CancellationToken ct);
}

/// <summary>The shop's network and this PC's PostgreSQL, as setup reaches them.</summary>
public sealed class NetworkServerLookup : IServerLookup, IPostgresPasswordCheck
{
    public Task<IReadOnlyList<ServerCheck>> FindAsync(CancellationToken ct) => ServerFinder.FindAsync(ct);

    public Task<ServerCheck> CheckAsync(string address, string? trusted, CancellationToken ct) => ServerProbe.CheckAsync(address, trusted, ct);

    public Task<PostgresCheckResult> CheckAsync(Machine machine, string password, CancellationToken ct) =>
        PostgresCheck.CheckAsync(machine.PostgresFolder ?? "", machine.PostgresRegisteredPort, password, ct);
}
