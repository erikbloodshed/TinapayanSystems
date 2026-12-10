using TinapayanMMS.Setup.Core;

namespace TinapayanMMS.Setup.Tests.Flows;

/// <summary>Burn, as a run of setup gives it: what SetupState asked of it.</summary>
internal sealed class FakeBurn : IBurn
{
    public Dictionary<string, (string Value, bool Secret)> Variables { get; } = [];

    public List<BurnAction> Plans { get; } = [];

    public int Applies { get; private set; }

    public int? ClosedWith { get; private set; }

    public List<string> Logged { get; } = [];

    public string this[string name] => Variables[name].Value;

    public void SetVariable(string name, string value, bool secret) => Variables[name] = (value, secret);

    public void Plan(BurnAction action) => Plans.Add(action);

    public void Apply() => Applies++;

    public void Log(string message) => Logged.Add(message);

    public void Close(int exitCode) => ClosedWith = exitCode;
}

/// <summary>The PC setup runs on, and the network it's on.</summary>
internal sealed class FakePc : ISetupHost, IServerLookup, IPostgresPasswordCheck
{
    public HashSet<int> TakenPorts { get; } = [];

    public bool PublicNetwork { get; set; }

    public string? RolePassword { get; set; }

    public string? ServerFingerprint { get; set; } = "AA:BB";

    public int AppsOpened { get; private set; }

    /// <summary>The servers answering on the network.</summary>
    public List<ServerCheck> Servers { get; } = [];

    public int Searches { get; private set; }

    /// <summary>The postgres password this PC's PostgreSQL takes, and the port it answers on.</summary>
    public (string Password, int Port) Postgres { get; set; } = ("right", 5432);

    public bool IsPortFree(int port) => !TakenPorts.Contains(port);

    public bool OnPublicNetwork() => PublicNetwork;

    public string? OwnRolePassword() => RolePassword;

    public string? InstalledServerFingerprint() => ServerFingerprint;

    public void OpenApp() => AppsOpened++;

    public Task<IReadOnlyList<ServerCheck>> FindAsync(CancellationToken ct)
    {
        Searches++;
        return Task.FromResult<IReadOnlyList<ServerCheck>>([.. Servers]);
    }

    public Task<ServerCheck> CheckAsync(string address, string? trusted, CancellationToken ct) =>
        Task.FromResult(Servers.FirstOrDefault(server => ServerAddressRules.Same(server.Address, address))
                        ?? ServerCheck.Failed(address, $"No MMS Server answered at {address}."));

    public Task<PostgresCheckResult> CheckAsync(Machine machine, string password, CancellationToken ct) =>
        Task.FromResult(password == Postgres.Password
            ? new PostgresCheckResult(Postgres.Port, null)
            : new PostgresCheckResult(null, "PostgreSQL refused that password."));

    public SetupState NewState(FakeBurn burn) => new(burn, this, this, this);

    public static ServerCheck Server(string pc, string version = "1.0.40", string fingerprint = "12:34") =>
        new(ServerAddressRules.ForPc(pc), pc, version, fingerprint, null);
}

/// <summary>PCs as setup finds them.</summary>
internal static class Machines
{
    public static readonly Machine Bare = new()
    {
        SetupVersion = "1.0.40",
        ComputerName = "OFFICE-PC",
        Packages = new Dictionary<string, PackageSize>
        {
            [SetupPackages.WebView2] = new(2_000_000, Included: true),
            [SetupPackages.DotNetRuntime] = new(33_044_152, Included: false),
            [SetupPackages.AspNetCoreRuntime] = new(11_424_704, Included: false),
            [SetupPackages.PostgreSql] = new(115_236_528, Included: false),
        },
    };

    public static readonly Machine Ready = Bare with { WebView2 = true, DotNetRuntime = true, AspNetCoreRuntime = true };

    public static readonly Machine WithPostgres = Ready with { PostgresFolder = @"C:\Program Files\PostgreSQL\19", PostgresRegisteredPort = 5433 };

    /// <summary>The server's PC, set up by MSI 1.0.33.</summary>
    public static readonly Machine ServerAt33 = WithPostgres with
    {
        InstalledVersion = "1.0.33",
        HasServer = true,
        ServerConfigured = true,
        ServerAddress = "https://localhost:5292",
    };

    /// <summary>A workstation with this very setup installed.</summary>
    public static readonly Machine WorkstationAt40 = Ready with
    {
        InstalledVersion = "1.0.40",
        SetupInstalled = true,
        ServerAddress = "https://office-pc:5292",
    };
}
