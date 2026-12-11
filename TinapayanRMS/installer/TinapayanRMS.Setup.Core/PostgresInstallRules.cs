using System.Globalization;

namespace TinapayanRMS.Setup.Core;

/// <summary>
/// Installing PostgreSQL 19 for TinapayanRMS (docs/adr/0023): EDB's installer, unattended, on its own port (5432), with
/// pgAdmin and the command-line tools but not Stack Builder; and the postgres password kept, for this PC's administrators
/// alone, before it's installed with it.
/// </summary>
public static class PostgresInstallRules
{
    /// <summary>Where setup keeps the postgres password: %ProgramData%\TinapayanRMS\Postgres.</summary>
    public const string KeptFolder = @"TinapayanRMS\Postgres";

    public const string KeptFile = "pgpass.conf";

    /// <summary>The value in HKLM\Software\TinapayanRMS that says it's kept.</summary>
    public const string KeptValue = "PostgresPasswordKept";

    /// <summary>
    /// EDB's installer's command line, with nothing to ask and no window. A password's backslashes at its end are doubled,
    /// so the closing quote stays a quote (Windows' rule for a command line's arguments).
    /// </summary>
    public static string InstallerArguments(int port, string password) =>
        "--mode unattended --unattendedmodeui none --install_runtimes 1 --disable-components stackbuilder"
        + " --serverport " + port.ToString(CultureInfo.InvariantCulture)
        + " --superpassword \"" + password + new string('\\', password.Length - password.TrimEnd('\\').Length) + "\"";

    /// <summary>The same, one argument each, for a program run with its arguments as a list (which quotes each itself).</summary>
    public static IReadOnlyList<string> InstallerArgumentList(int port, string password) =>
    [
        "--mode", "unattended", "--unattendedmodeui", "none", "--install_runtimes", "1", "--disable-components", "stackbuilder",
        "--serverport", port.ToString(CultureInfo.InvariantCulture), "--superpassword", password,
    ];

    /// <summary>The kept file's line: any port, as this PC has one PostgreSQL 19, whatever port it's on.</summary>
    public static string KeptLine(string password) => PgPassRules.Line("localhost", "*", "*", "postgres", password);

    /// <summary>
    /// Why a typed password can't be taken, or null: one with a double quote can't reach PostgreSQL's installer whole on a
    /// command line.
    /// </summary>
    public static string? PasswordProblem(string password) =>
        password.Contains('"', StringComparison.Ordinal)
            ? "A password here can't hold a double quote (\"). Change it in PostgreSQL first (pgAdmin), then run setup again."
            : null;
}
