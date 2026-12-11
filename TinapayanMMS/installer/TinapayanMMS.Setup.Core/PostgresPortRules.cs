namespace TinapayanMMS.Setup.Core;

/// <summary>
/// PostgreSQL 19's port on the server's PC: its own, 5432, which MMS Server's settings reach it on without naming it, as
/// TinapayanRMS's do (its ADR 0023), so the shop's apps share one PostgreSQL. Setup installs it there and checks it there.
/// An installed one listening on another port, or something else holding 5432 where setup would install it, stops setup
/// before it changes anything (docs/adr/0031).
/// </summary>
public static class PostgresPortRules
{
    public const int Default = 5432;

    /// <summary>Why an installed PostgreSQL 19 can't be used as it is, or null: it listens on another port.</summary>
    public static string? PortProblem(int? listening) =>
        listening is { } port && port != Default
            ? $"PostgreSQL 19 on this PC listens on port {port}, but MMS Server reaches it on {Default}. Set its port back to {Default} (postgresql.conf), then run setup again."
            : null;

    /// <summary>What stops setup installing PostgreSQL: something else listens on its port.</summary>
    public const string PortTakenText =
        "Something else on this PC listens on port 5432, PostgreSQL's own, where MMS Server reaches it: another PostgreSQL, often. Stop or uninstall it, then run setup again.";

    /// <summary>
    /// What stops this plan before it changes anything, or null: on a PC that is or becomes the server's, a PostgreSQL 19
    /// listening on another port, or 5432 taken where setup is to install it. A workstation, an uninstall and a server
    /// taken off the PC don't use it.
    /// </summary>
    public static string? ProblemFor(Machine machine, InstallPlan plan) =>
        plan.Role != PcRole.Server || plan.Action is SetupAction.Uninstall or SetupAction.RemoveServer ? null
        : machine.PostgresInstalled ? PortProblem(machine.PostgresPort)
        : plan.Choices.PostgresPortTaken ? PortTakenText
        : null;

    /// <summary>
    /// The port PostgreSQL 19 listens on, from its data folder: the running server's, on postmaster.pid's fourth line;
    /// else the one it starts on, postgresql.auto.conf's port over postgresql.conf's, the last line of each that sets it,
    /// and 5432, PostgreSQL's own, where neither does. Only where neither file could be read, the port its installation
    /// recorded (<paramref name="registered"/>), which goes stale: EDB's installer writes it once, and a move to a new
    /// major version (installed beside the old one on 5433, then moved to 5432) leaves the old one there.
    /// </summary>
    public static int? ListeningPort(string? postmasterPid, string? autoConf, string? conf, int? registered)
    {
        if (postmasterPid?.Split('\n') is { Length: >= 4 } pid && int.TryParse(pid[3].Trim(), out var running))
        {
            return running;
        }

        if (autoConf is null && conf is null)
        {
            return registered;
        }

        return PortSet(autoConf) ?? PortSet(conf) ?? Default;
    }

    // The port a configuration file sets, the last line that does (a later one overrides an earlier), or null.
    private static int? PortSet(string? file)
    {
        int? port = null;
        foreach (var line in (file ?? "").Split('\n'))
        {
            var setting = line.Split('#')[0].Trim();
            var equals = setting.IndexOf('=', StringComparison.Ordinal);
            var name = equals < 0 ? setting.Split(' ', '\t')[0] : setting[..equals].Trim();
            var value = equals < 0 ? setting[name.Length..].Trim() : setting[(equals + 1)..].Trim();
            if (string.Equals(name, "port", StringComparison.OrdinalIgnoreCase) && int.TryParse(value.Trim('\''), out var set))
            {
                port = set;
            }
        }

        return port;
    }
}
