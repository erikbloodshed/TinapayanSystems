using System.Diagnostics;
using System.Globalization;

namespace TinapayanMMS.Setup.Core;

/// <summary>What checking a typed postgres password found.</summary>
/// <param name="Port">The port PostgreSQL 19 answered on, when the password was right.</param>
/// <param name="Problem">Why it wasn't taken, in words; null when it was.</param>
public sealed record PostgresCheckResult(int? Port, string? Problem)
{
    public bool Right => Problem is null;
}

/// <summary>
/// Checks the postgres account's password against the PostgreSQL 19 on this PC as it's typed (docs/adr/0029), with its
/// own psql: on the port its installation names, then on 5432, as the ports can differ. The password goes to psql in
/// its environment (PGPASSWORD), never on a command line.
/// </summary>
public static class PostgresCheck
{
    private const int Version19 = 190000;
    private const int Version20 = 200000;

    public static async Task<PostgresCheckResult> CheckAsync(string postgresFolder, int? registeredPort, string password, CancellationToken ct)
    {
        var psql = Path.Combine(postgresFolder, "bin", "psql.exe");
        if (!File.Exists(psql))
        {
            return new PostgresCheckResult(null, $"PostgreSQL 19's psql isn't at {psql}. Repair PostgreSQL 19, then run setup again.");
        }

        string? refused = null;
        foreach (var port in PostgresPortRules.ToTry(registeredPort))
        {
            var (exitCode, output, errors) = await RunAsync(psql, port, password, ct).ConfigureAwait(false);
            if (exitCode == 0 && int.TryParse(output.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var version))
            {
                if (version is >= Version19 and < Version20)
                {
                    return new PostgresCheckResult(port, null);
                }

                continue;
            }

            // PostgreSQL answered and refused: in English, or in the words of the language it was installed in.
            if (errors.Contains("password authentication failed", StringComparison.OrdinalIgnoreCase)
                || errors.Contains("FATAL", StringComparison.Ordinal))
            {
                refused = "PostgreSQL refused that password. It's the one chosen for the postgres account when PostgreSQL was installed.";
            }
        }

        return new PostgresCheckResult(null, refused
            ?? "PostgreSQL 19 didn't answer on this PC. Check its service, postgresql-x64-19, is running (Windows' Services), then try again.");
    }

    private static async Task<(int ExitCode, string Output, string Errors)> RunAsync(string psql, int port, string password, CancellationToken ct)
    {
        var start = new ProcessStartInfo(psql)
        {
            Arguments = $"-h localhost -p {port.ToString(CultureInfo.InvariantCulture)} -U postgres -d postgres --no-password -A -t -c \"SHOW server_version_num\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        start.EnvironmentVariables["PGPASSWORD"] = password;
        start.EnvironmentVariables["PGCONNECT_TIMEOUT"] = "5";
        // psql's own messages in English, so a refusal reads the same on any Windows.
        start.EnvironmentVariables["LC_MESSAGES"] = "C";
        start.EnvironmentVariables.Remove("PGPASSFILE");

        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };
        var exited = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        process.Exited += (_, _) => exited.TrySetResult(true);
        process.Start();
        // Read to psql's end whatever happens: a cancel ends the wait below, not the reads.
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var errors = process.StandardError.ReadToEndAsync(CancellationToken.None);
        using (ct.Register(() => exited.TrySetCanceled()))
        {
            await exited.Task.ConfigureAwait(false);
        }

        return (process.ExitCode, await output.ConfigureAwait(false), await errors.ConfigureAwait(false));
    }
}
