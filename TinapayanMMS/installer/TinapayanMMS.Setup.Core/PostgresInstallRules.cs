using System.Globalization;

namespace TinapayanMMS.Setup.Core;

/// <summary>
/// Installing PostgreSQL 19 for MMS Server (docs/adr/0029): EDB's installer, unattended, on the port setup chose, with
/// pgAdmin and the command-line tools but not Stack Builder; and the postgres password kept, for this PC's administrators
/// alone, before it's installed with it.
/// </summary>
public static class PostgresInstallRules
{
    /// <summary>Where setup keeps the postgres password: %ProgramData%\TinapayanMMS\Postgres.</summary>
    public const string KeptFolder = @"TinapayanMMS\Postgres";

    public const string KeptFile = "pgpass.conf";

    /// <summary>The value in HKLM\Software\TinapayanMMS that says it's kept.</summary>
    public const string KeptValue = "PostgresPasswordKept";

    /// <summary>
    /// EDB's installer's command line, with nothing to ask and no window. A password's backslashes at its end are doubled,
    /// so the closing quote stays a quote (Windows' rule for a command line's arguments).
    /// </summary>
    public static string InstallerArguments(int port, string password) =>
        "--mode unattended --unattendedmodeui none --install_runtimes 1 --disable-components stackbuilder"
        + " --serverport " + port.ToString(CultureInfo.InvariantCulture)
        + " --superpassword \"" + password + new string('\\', password.Length - password.TrimEnd('\\').Length) + "\"";

    /// <summary>
    /// A password as setup's own --install-postgres step is given it on its command line, between = signs, so one that
    /// starts with - or ends with a backslash comes through whole; <see cref="Unwrapped"/> takes them off.
    /// </summary>
    public static string Wrapped(string password) => "=" + password + "=";

    public static string Unwrapped(string wrapped) =>
        wrapped.Length >= 2 && wrapped[0] == '=' && wrapped[wrapped.Length - 1] == '=' ? wrapped.Substring(1, wrapped.Length - 2) : wrapped;

    /// <summary>The kept file's line: any port, as this PC has one PostgreSQL 19, whatever port it's on.</summary>
    public static string KeptLine(string password) => PgPassRules.Line("localhost", "*", "*", "postgres", password);

    /// <summary>
    /// Why a typed password can't be taken, or null: one with a double quote can't reach PostgreSQL's installer, the MSI
    /// or Setup-Server.ps1 whole on a command line.
    /// </summary>
    public static string? PasswordProblem(string password) =>
        password.IndexOf('"') >= 0
            ? "A password here can't hold a double quote (\"). Change it in PostgreSQL first, or set MMS Server up with Setup-Server.ps1."
            : null;
}
