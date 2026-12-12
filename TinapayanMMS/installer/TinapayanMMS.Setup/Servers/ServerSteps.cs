using System.Globalization;
using System.Text;
using System.Text.Json;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;

namespace TinapayanMMS.Setup.Servers;

/// <summary>
/// MMS Server set up in PostgreSQL (docs/plan/server.md), as Setup-Server.ps1 does it by hand: its role and database and
/// the role's password in the service's own pgpass.conf (Setup-Database.ps1, the postgres password read from where it's
/// kept), its settings (server.json), its folders kept for itself and administrators, its certificate, and the values
/// in HKLM that say it's set up. Undone by dropping the database and role it made (or giving the role back its old
/// password), and putting the folders and registry back as they were.
/// </summary>
public sealed class SetUpServerStep(InstallIdentity identity, string staged, string postgresBin, string title) : ITransactionStep
{
    public string Title => title;

    private string Role => identity.ServerRole;

    private PostgresTarget Superuser => new(postgresBin, PostgresPortRules.Default, "postgres", KeptPassword.FileFor(identity.App));

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        var roleExisted = await Psql.RunAsync(context, Superuser, $"SELECT count(*) FROM pg_roles WHERE rolname = '{Role}'", ct).ConfigureAwait(false) == "1";
        string? verifier = null;
        if (roleExisted)
        {
            verifier = context.NewCopyPath("role-verifier");
            await File.WriteAllTextAsync(verifier, await Psql.RunAsync(context, Superuser, $"SELECT rolpassword FROM pg_authid WHERE rolname = '{Role}'", ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        }

        var databaseExisted = await Psql.DatabaseExistsAsync(context, Superuser, identity.Database, ct).ConfigureAwait(false);
        return StepChanges.UndoneBy(
            new RestoreRegistryKeyUndo(RegistryRoot.LocalMachine, identity.RegistryKey, RegistryPlaces.Key(RegistryRoot.LocalMachine, identity.RegistryKey)),
            FolderSnapshot.Take(context, identity.ServiceDataFolder),
            new RestoreFolderProtectionUndo(identity.BackupsFolder, Folders.Sddl(identity.BackupsFolder)),
            new RestoreRoleUndo(Superuser, Role, roleExisted, verifier),
            new DropDatabaseUndo(Superuser, identity.Database, databaseExisted));
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var programs = context.Windows.Programs;
        Folders.Protect(identity.ServiceDataFolder, service: identity.ServiceName);
        var passFile = Path.Combine(identity.ServiceDataFolder, "pgpass.conf");
        var database = await programs.RunAsync(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(staged, "Scripts", "Setup-Database.ps1"),
                "-Database", identity.Database, "-Role", Role, "-Port", PostgresPortRules.Default.ToString(CultureInfo.InvariantCulture), "-PgPassFile", passFile,
                "-PostgresBin", postgresBin, "-PostgresPassFile", KeptPassword.FileFor(identity.App), "-NonInteractive", "-ResetUnknownRolePassword"],
            null, detail, ct).ConfigureAwait(false);
        if (database.ExitCode != 0)
        {
            throw new InvalidOperationException($"MMS Server couldn't be given its database: {database.Said}");
        }

        context.Faults.At("server database");
        await File.WriteAllTextAsync(Path.Combine(identity.ServiceDataFolder, "server.json"), ServerSettings.Json(identity), new UTF8Encoding(false), ct).ConfigureAwait(false);
        Folders.Protect(identity.BackupsFolder, service: identity.ServiceName);
        var certificate = await programs.RunAsync(Path.Combine(staged, "Server", "TinapayanMMS.Server.exe"),
            ["--fingerprint", $"--Server:DataFolder={identity.ServiceDataFolder}"], null, null, ct).ConfigureAwait(false);
        if (certificate.ExitCode != 0)
        {
            throw new InvalidOperationException($"MMS Server couldn't make its certificate: {certificate.Said}");
        }

        using var machine = RegistryPlaces.Base(RegistryRoot.LocalMachine);
        using var key = machine.CreateSubKey(identity.RegistryKey, writable: true);
        key.SetValue("ServerCertificateFingerprint", certificate.Output.Trim());
        key.SetValue("ServerConfigured", 1, Microsoft.Win32.RegistryValueKind.DWord);
    }
}

/// <summary>
/// MMS Server's settings in its data folder, as Setup-Server.ps1 writes them: its database and role, reached on PostgreSQL's
/// own port, which the connection doesn't name; a test copy's own port too.
/// </summary>
public static class ServerSettings
{
    public static string Json(InstallIdentity identity)
    {
        var connection = $"Host=localhost;Database={identity.Database};Username={identity.ServerRole};Passfile={Path.Combine(identity.ServiceDataFolder, "pgpass.conf")}";
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteStartObject("ConnectionStrings");
            json.WriteString("Default", connection);
            json.WriteEndObject();
            json.WriteStartObject("Server");
            json.WriteString("DataFolder", identity.ServiceDataFolder);
            if (!identity.IsShop)
            {
                json.WriteStartObject("Discovery");
                json.WriteNumber("Port", identity.Port);
                json.WriteEndObject();
            }

            json.WriteEndObject();
            if (!identity.IsShop)
            {
                json.WriteStartObject("Kestrel");
                json.WriteStartObject("Endpoints");
                json.WriteStartObject("Https");
                json.WriteString("Url", $"https://*:{identity.Port.ToString(CultureInfo.InvariantCulture)}");
                json.WriteEndObject();
                json.WriteEndObject();
                json.WriteEndObject();
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }
}

/// <summary>
/// The shop's database brought up to the new version by the new MMS Server (--update-database, docs/adr/0031), before
/// its service starts: a Before update backup, then the updates, said as they're done. Undone by the database's copy.
/// </summary>
public sealed class UpdateServerDatabaseStep(InstallIdentity identity, string staged, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.None);

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var update = await context.Windows.Programs.RunAsync(Path.Combine(staged, "Server", "TinapayanMMS.Server.exe"),
            ["--update-database", $"--Server:DataFolder={identity.ServiceDataFolder}"], null, detail, ct).ConfigureAwait(false);
        if (update.ExitCode != 0)
        {
            throw new InvalidOperationException($"MMS Server couldn't bring the shop's data up to this version: {update.Said}");
        }
    }
}

/// <summary>
/// The last check before the install is kept: MMS Server answers /status with the new version, its service still running,
/// within two minutes. Nothing to undo: it changes nothing.
/// </summary>
public sealed class CheckServerStep(InstallIdentity identity, string version, string title) : ITransactionStep
{
    private static readonly TimeSpan WaitFor = TimeSpan.FromMinutes(2);

    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.None);

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var address = ServerAddressRules.ForPc("localhost", identity.Port);
        var giveUpAt = DateTime.UtcNow + WaitFor;
        while (true)
        {
            if (context.Windows.Services.State(identity.ServiceName) is ServiceState.Stopped or ServiceState.Missing)
            {
                throw new InvalidOperationException($"MMS Server stopped as it started: what it said is in its log, in {identity.ServiceDataFolder}.");
            }

            var check = await ServerProbe.CheckAsync(address, null, ct).ConfigureAwait(false);
            if (check.Answered && check.Version == version)
            {
                context.Faults.At("server answered");
                return;
            }

            if (DateTime.UtcNow > giveUpAt)
            {
                throw new TimeoutException(check.Answered
                    ? $"MMS Server answers as {check.Version}, not {version}."
                    : $"MMS Server didn't answer at {address} within {WaitFor.TotalMinutes:0} minutes: {check.Problem}");
            }

            detail?.Report(check.Answered ? $"it answers as {check.Version}" : "waiting for it to answer");
            await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
        }
    }
}
