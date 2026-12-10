namespace TinapayanMMS.Setup.Core;

/// <summary>
/// The port PostgreSQL 19 gets when setup installs it: PostgreSQL's own, 5432, unless something on this PC listens there
/// already (another PostgreSQL, often), then the first free one after it. MMS Server's settings name the port when it isn't
/// 5432 (Setup-Server.ps1).
/// </summary>
public static class PostgresPortRules
{
    public const int Default = 5432;

    private const int Last = 5499;

    /// <summary>The port to install on, or null when every one up to 5499 is taken.</summary>
    public static int? Choose(Func<int, bool> isFree)
    {
        for (var port = Default; port <= Last; port++)
        {
            if (isFree(port))
            {
                return port;
            }
        }

        return null;
    }

    /// <summary>
    /// The ports to try reaching an installed PostgreSQL 19 on, in order: the one its installation says, then 5432. They
    /// can differ: postgresql.conf's port can be changed after the install without the registry knowing.
    /// </summary>
    public static IReadOnlyList<int> ToTry(int? registered) =>
        registered is { } port and > 0 and < 65536 && port != Default ? [port, Default] : [Default];
}
