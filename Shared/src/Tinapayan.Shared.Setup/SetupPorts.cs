namespace Tinapayan.Shared.Setup;

/// <summary>What setup asks of this PC as it decides what to do: Setup.Tests has a fake.</summary>
public interface ISetupHost
{
    /// <summary>Whether nothing on this PC listens on a TCP port.</summary>
    bool IsPortFree(int port);
}

/// <summary>Checks the postgres account's password against this PC's PostgreSQL 19 (<see cref="PostgresCheck"/>).</summary>
public interface IPostgresPasswordCheck
{
    Task<PostgresCheckResult> CheckAsync(string? postgresFolder, string password, CancellationToken ct);
}

/// <summary>This PC's PostgreSQL, as setup reaches it.</summary>
public sealed class LocalPostgres : IPostgresPasswordCheck
{
    public Task<PostgresCheckResult> CheckAsync(string? postgresFolder, string password, CancellationToken ct) =>
        PostgresCheck.CheckAsync(postgresFolder ?? "", password, ct);
}
