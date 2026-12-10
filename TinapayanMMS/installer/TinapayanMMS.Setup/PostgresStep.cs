using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;
using TinapayanMMS.Setup.Core;

namespace TinapayanMMS.Setup;

/// <summary>
/// The bundle's PostgreSql package (installer/Bundle/Bundle.wxs, docs/adr/0029): this program again, run by Burn as an
/// administrator with --install-postgres --port N [--password =secret=], beside EDB's installer. It keeps the postgres
/// password for this PC's administrators (%ProgramData%\TinapayanMMS\Postgres\pgpass.conf, and PostgresPasswordKept in
/// HKLM), then installs PostgreSQL 19 with pgAdmin and no window, and ends with the installer's exit code. A password made
/// for a new cluster is kept first, so a cancel or a failure after it never leaves PostgreSQL with one nobody has; one typed
/// for a data folder an uninstall left is kept once the install, which checks it, has taken it. Without a password, it's
/// the one kept. What it does is in %TEMP%\TinapayanMMS-PostgreSql.log, the password never.
/// </summary>
internal static class PostgresStep
{
    public const string Switch = "--install-postgres";
    private const int InvalidParameter = 87;

    public static int Run(string[] args)
    {
        using var log = new StreamWriter(Path.Combine(Path.GetTempPath(), "TinapayanMMS-PostgreSql.log"), append: true, Encoding.UTF8);
        try
        {
            return Install(args, log);
        }
        catch (Exception problem) when (problem is IOException or UnauthorizedAccessException or InvalidOperationException
                                            or System.ComponentModel.Win32Exception)
        {
            Write(log, $"Stopped: {problem.Message}");
            return ExitCodes.Failed;
        }
    }

    private static int Install(string[] args, StreamWriter log)
    {
        var port = PostgresPortRules.Default;
        string? given = null;
        for (var i = 1; i + 1 < args.Length; i += 2)
        {
            switch (args[i])
            {
                case "--port" when int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var number):
                    port = number;
                    break;
                case "--password":
                    given = PostgresInstallRules.Unwrapped(args[i + 1]);
                    break;
            }
        }

        var keptFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            PostgresInstallRules.KeptFolder, PostgresInstallRules.KeptFile);
        var dataLeft = Directory.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PostgreSQL", "19", "data"));
        var password = given is { Length: > 0 } ? given
            : File.Exists(keptFile) ? PgPassRules.PasswordOf(File.ReadAllLines(keptFile), "localhost", port, "postgres", "postgres")
            : null;
        if (password is null)
        {
            Write(log, $"No postgres password was given, and none is kept in {keptFile}.");
            return InvalidParameter;
        }

        if (given is { Length: > 0 } && !dataLeft)
        {
            Keep(keptFile, password, log);
        }

        var installer = Directory.GetFiles(AppDomain.CurrentDomain.BaseDirectory, "postgresql-*-windows-x64.exe").FirstOrDefault();
        if (installer is null)
        {
            Write(log, $"EDB's installer isn't beside {AppDomain.CurrentDomain.BaseDirectory}.");
            return InvalidParameter;
        }

        Write(log, $"Installing PostgreSQL 19 on port {port.ToString(CultureInfo.InvariantCulture)}{(dataLeft ? ", on the data folder left there" : "")}: {Path.GetFileName(installer)}.");
        using var run = Process.Start(new ProcessStartInfo(installer, PostgresInstallRules.InstallerArguments(port, password)) { UseShellExecute = false })
                        ?? throw new InvalidOperationException($"{installer} didn't start.");
        run.WaitForExit();
        Write(log, $"EDB's installer ended with {run.ExitCode.ToString(CultureInfo.InvariantCulture)}. Its own log is %TEMP%\\install-postgresql.log.");
        if (run.ExitCode == 0 && given is { Length: > 0 } && dataLeft)
        {
            Keep(keptFile, password, log);
        }

        return run.ExitCode;
    }

    // The folder for Administrators and SYSTEM alone, as Setup-Server.ps1 makes it, then its one line.
    private static void Keep(string keptFile, string password, StreamWriter log)
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (var account in new[] { WellKnownSidType.BuiltinAdministratorsSid, WellKnownSidType.LocalSystemSid })
        {
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(account, null), FileSystemRights.FullControl,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        }

        var folder = Directory.CreateDirectory(Path.GetDirectoryName(keptFile)!);
        folder.SetAccessControl(security);
        File.WriteAllText(keptFile, PostgresInstallRules.KeptLine(password) + "\r\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        using (var key = Registry.LocalMachine.CreateSubKey(@"Software\TinapayanMMS"))
        {
            key.SetValue(PostgresInstallRules.KeptValue, 1, RegistryValueKind.DWord);
        }

        Write(log, $"Kept the postgres password in {keptFile}, for this PC's administrators.");
    }

    private static void Write(StreamWriter log, string line) =>
        log.WriteLine($"{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)} {line}");
}
