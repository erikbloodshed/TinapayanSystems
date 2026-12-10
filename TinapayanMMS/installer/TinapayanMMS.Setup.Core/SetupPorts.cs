namespace TinapayanMMS.Setup.Core;

/// <summary>The engine's action for a run (Burn's LaunchAction, as setup uses it).</summary>
public enum BurnAction
{
    Install,
    Modify,
    Repair,
    Uninstall,
}

/// <summary>
/// Burn's engine as <see cref="SetupState"/> sees it: TinapayanMMS.Setup's SetupApplication turns these into its calls,
/// and its events into SetupState's, on the window's thread. Setup.Tests has a fake.
/// </summary>
public interface IBurn
{
    void SetVariable(string name, string value, bool secret);

    /// <summary>Works out what to install: its packages' and features' states come from <see cref="SetupState"/>.</summary>
    void Plan(BurnAction action);

    /// <summary>Installs what was planned, asking for an administrator.</summary>
    void Apply();

    void Log(string message);

    /// <summary>Ends setup with an exit code: 0, 3010 for a restart needed, or the failure's.</summary>
    void Close(int exitCode);
}

/// <summary>What setup's window does on this PC for <see cref="SetupState"/>: Setup.Tests has a fake.</summary>
public interface ISetupHost
{
    /// <summary>Whether nothing on this PC listens on a TCP port.</summary>
    bool IsPortFree(int port);

    /// <summary>Whether a network this PC is on is a Public one in Windows, which keeps the other PCs out.</summary>
    bool OnPublicNetwork();

    /// <summary>The tinapayanmms role's password in the installing user's own pgpass.conf, if they have it (a developer's PC).</summary>
    string? OwnRolePassword();

    /// <summary>The fingerprint of MMS Server's certificate, once Setup-Server.ps1 has set it up here.</summary>
    string? InstalledServerFingerprint();

    /// <summary>Opens the app just installed, as the user who ran setup.</summary>
    void OpenApp();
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

/// <summary>The shop's network and this PC's PostgreSQL, as setup's window reaches them.</summary>
public sealed class NetworkServerLookup : IServerLookup, IPostgresPasswordCheck
{
    public Task<IReadOnlyList<ServerCheck>> FindAsync(CancellationToken ct) => ServerFinder.FindAsync(ct);

    public Task<ServerCheck> CheckAsync(string address, string? trusted, CancellationToken ct) => ServerProbe.CheckAsync(address, trusted, ct);

    public Task<PostgresCheckResult> CheckAsync(Machine machine, string password, CancellationToken ct) =>
        PostgresCheck.CheckAsync(machine.PostgresFolder ?? "", machine.PostgresRegisteredPort, password, ct);
}
