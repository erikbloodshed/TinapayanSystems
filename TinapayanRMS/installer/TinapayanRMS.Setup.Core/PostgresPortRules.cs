namespace TinapayanRMS.Setup.Core;

/// <summary>
/// PostgreSQL 19's port on a TinapayanRMS PC: its own, 5432, which the app's settings (appsettings.json, built into it) and
/// the Recipe API's reach it on, so setup installs it there and checks it there. Something else listening there already
/// stops setup before it installs anything (docs/adr/0023).
/// </summary>
public static class PostgresPortRules
{
    public const int Default = 5432;

    /// <summary>Why an installed PostgreSQL 19 can't be used as it is, or null: its installation says it's on another port.</summary>
    public static string? RegisteredPortProblem(int? registered) =>
        registered is { } port && port != Default
            ? $"PostgreSQL 19 on this PC listens on port {port}, but TinapayanRMS reaches it on {Default}. Set its port back to {Default} (postgresql.conf), then run setup again."
            : null;

    /// <summary>What stops setup installing PostgreSQL: something else listens on its port.</summary>
    public const string PortTakenText =
        "Something else on this PC listens on port 5432, PostgreSQL's own, where TinapayanRMS reaches it: another PostgreSQL, often. Stop or uninstall it, then run setup again.";
}
