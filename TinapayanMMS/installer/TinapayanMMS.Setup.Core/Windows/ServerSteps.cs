using System.Globalization;
using System.Text;
using System.Text.Json;
using TinapayanMMS.Setup.Core.Transactions;

namespace TinapayanMMS.Setup.Core.Windows;

/// <summary>
/// The postgres password kept on the PC for its administrators alone (docs/adr/0029): its own pgpass.conf in
/// %ProgramData%\TinapayanMMS\Postgres, and PostgresPasswordKept in HKLM, so no setup on the PC asks for it again.
/// </summary>
public static class KeptPassword
{
    public static string Folder => Path.GetDirectoryName(MachineReader.KeptPasswordFile)!;

    public static void Write(string password)
    {
        Folders.Protect(Folder);
        File.WriteAllText(MachineReader.KeptPasswordFile, PostgresInstallRules.KeptLine(password) + "\r\n", new UTF8Encoding(false));
        using var machine = RegistryPlaces.Base(RegistryRoot.LocalMachine);
        using var key = machine.CreateSubKey(InstallIdentity.Shop.RegistryKey, writable: true);
        key.SetValue(PostgresInstallRules.KeptValue, 1, Microsoft.Win32.RegistryValueKind.DWord);
    }
}

/// <summary>A postgres password typed (PostgreSQL installed by someone else) kept before MMS Server is set up with it.</summary>
public sealed class KeepPostgresPasswordStep(string password, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.UndoneBy(
        new RestoreRegistryKeyUndo(RegistryRoot.LocalMachine, InstallIdentity.Shop.RegistryKey, RegistryPlaces.Values(RegistryRoot.LocalMachine, InstallIdentity.Shop.RegistryKey)),
        FolderSnapshot.Take(context, KeptPassword.Folder)));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        KeptPassword.Write(password);
        return Task.CompletedTask;
    }
}

/// <summary>
/// MMS Server set up in PostgreSQL (docs/plan/server.md), as Setup-Server.ps1 does it by hand: its role and database and
/// the role's password in the service's own pgpass.conf (Setup-Database.ps1, the postgres password read from where it's
/// kept), its settings (server.json), its folders kept for itself and administrators, its certificate, and the values
/// in HKLM that say it's set up. Undone by dropping the database and role it made (or giving the role back its old
/// password), and putting the folders and registry back as they were.
/// </summary>
public sealed class SetUpServerStep(InstallIdentity identity, string staged, string postgresBin, int port, string title) : ITransactionStep
{
    public string Title => title;

    private string Role => identity.Role;

    private PostgresTarget Superuser => new(postgresBin, port, "postgres", MachineReader.KeptPasswordFile);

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
            new RestoreRegistryKeyUndo(RegistryRoot.LocalMachine, identity.RegistryKey, RegistryPlaces.Values(RegistryRoot.LocalMachine, identity.RegistryKey)),
            FolderSnapshot.Take(context, identity.ServerDataFolder),
            new RestoreFolderProtectionUndo(identity.BackupsFolder, Folders.Sddl(identity.BackupsFolder)),
            new RestoreRoleUndo(Superuser, Role, roleExisted, verifier),
            new DropDatabaseUndo(Superuser, identity.Database, databaseExisted));
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var programs = context.Windows.Programs;
        Folders.Protect(identity.ServerDataFolder, service: identity.ServiceName);
        var passFile = Path.Combine(identity.ServerDataFolder, "pgpass.conf");
        var database = await programs.RunAsync(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(staged, "Scripts", "Setup-Database.ps1"),
                "-Database", identity.Database, "-Role", Role, "-Port", port.ToString(CultureInfo.InvariantCulture), "-PgPassFile", passFile,
                "-PostgresBin", postgresBin, "-PostgresPassFile", MachineReader.KeptPasswordFile, "-NonInteractive", "-ResetUnknownRolePassword"],
            null, detail, ct).ConfigureAwait(false);
        if (database.ExitCode != 0)
        {
            throw new InvalidOperationException($"MMS Server couldn't be given its database: {database.Said}");
        }

        context.Faults.At("server database");
        await File.WriteAllTextAsync(Path.Combine(identity.ServerDataFolder, "server.json"), ServerSettings.Json(identity, port), new UTF8Encoding(false), ct).ConfigureAwait(false);
        Folders.Protect(identity.BackupsFolder, service: identity.ServiceName);
        var certificate = await programs.RunAsync(Path.Combine(staged, "Server", "TinapayanMMS.Server.exe"),
            ["--fingerprint", $"--Server:DataFolder={identity.ServerDataFolder}"], null, null, ct).ConfigureAwait(false);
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

/// <summary>MMS Server's settings in its data folder, as Setup-Server.ps1 writes them; a test copy's own port too.</summary>
public static class ServerSettings
{
    public static string Json(InstallIdentity identity, int postgresPort)
    {
        var connection = $"Host=localhost;{(postgresPort == PostgresPortRules.Default ? "" : $"Port={postgresPort.ToString(CultureInfo.InvariantCulture)};")}" +
                         $"Database={identity.Database};Username={identity.Role};Passfile={Path.Combine(identity.ServerDataFolder, "pgpass.conf")}";
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteStartObject("ConnectionStrings");
            json.WriteString("Default", connection);
            json.WriteEndObject();
            json.WriteStartObject("Server");
            json.WriteString("DataFolder", identity.ServerDataFolder);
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

    /// <summary>The port MMS Server reaches PostgreSQL on, from its settings; 5432 where they name none.</summary>
    public static int PostgresPortOf(InstallIdentity identity)
    {
        var settings = Path.Combine(identity.ServerDataFolder, "server.json");
        if (!File.Exists(settings))
        {
            return PostgresPortRules.Default;
        }

        using var document = JsonDocument.Parse(File.ReadAllText(settings));
        var connection = document.RootElement.TryGetProperty("ConnectionStrings", out var strings) && strings.TryGetProperty("Default", out var value) ? value.GetString() : null;
        var port = connection?.Split(';').Select(part => part.Split('=', 2)).FirstOrDefault(pair => pair.Length == 2 && pair[0].Trim().Equals("Port", StringComparison.OrdinalIgnoreCase));
        return port is not null && int.TryParse(port[1], out var number) ? number : PostgresPortRules.Default;
    }
}

/// <summary>A role setup made, dropped again; one whose password setup reset, given its old one back (kept in the rollback folder).</summary>
public sealed record RestoreRoleUndo(PostgresTarget Superuser, string Role, bool Existed, string? VerifierCopy) : UndoAction
{
    public override string Describe() => Existed ? $"Gave the role {Role} back its password" : $"Dropped the role {Role}";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (!Existed)
        {
            await Psql.RunAsync(context, Superuser, $"DROP ROLE IF EXISTS \"{Psql.Name(Role)}\"", ct).ConfigureAwait(false);
        }
        else if (VerifierCopy is not null && File.Exists(VerifierCopy) && (await File.ReadAllTextAsync(VerifierCopy, ct).ConfigureAwait(false)).Trim() is { Length: > 0 } verifier
                 && !verifier.Contains('\'', StringComparison.Ordinal))
        {
            await Psql.RunAsync(context, Superuser, $"ALTER ROLE \"{Psql.Name(Role)}\" PASSWORD '{verifier}'", ct).ConfigureAwait(false);
        }
    }
}

/// <summary>A database setup made, dropped again.</summary>
public sealed record DropDatabaseUndo(PostgresTarget Superuser, string Database, bool Existed) : UndoAction
{
    public override string Describe() => Existed ? $"Left the database {Database} as it was" : $"Dropped the database {Database}";

    public override async Task UndoAsync(TransactionContext context, CancellationToken ct)
    {
        if (!Existed)
        {
            await Psql.RunAsync(context, Superuser, $"DROP DATABASE IF EXISTS \"{Psql.Name(Database)}\" WITH (FORCE)", ct).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// The shop's database brought up to the new version by the new MMS Server (--update-database, docs/adr/0031), before
/// its service starts: a Before update backup, then the updates, said as they're done. Undone by the database's copy.
/// </summary>
public sealed class UpdateDatabaseStep(InstallIdentity identity, string staged, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.None);

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var update = await context.Windows.Programs.RunAsync(Path.Combine(staged, "Server", "TinapayanMMS.Server.exe"),
            ["--update-database", $"--Server:DataFolder={identity.ServerDataFolder}"], null, detail, ct).ConfigureAwait(false);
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
                throw new InvalidOperationException($"MMS Server stopped as it started: what it said is in its log, in {identity.ServerDataFolder}.");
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

/// <summary>
/// Setup's copy of itself, which Apps &amp; features runs to change or remove TinapayanMMS and which rolls back an install
/// a power cut stopped: in setup's own folder, for administrators to change and everyone to run. Once the install is
/// kept, the copies of older versions go.
/// </summary>
public sealed class CacheSetupStep(InstallIdentity identity, string version, string setupExe, string title) : ITransactionStep
{
    public string Title => title;

    public static string CachedExe(InstallIdentity identity, string version) => Path.Combine(identity.SetupFolder, version, "TinapayanMMS-Setup.exe");

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        var cached = CachedExe(identity, version);
        var folder = Path.GetDirectoryName(cached)!;
        return Task.FromResult(new StepChanges(
            [new DeleteEmptyFolderUndo(folder), FileBefore.Capture(context, cached)],
            [new DeleteOtherCachedSetupsCommit(identity.SetupFolder, version)]));
    }

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var cached = CachedExe(identity, version);
        if (!string.Equals(Path.GetFullPath(setupExe), Path.GetFullPath(cached), StringComparison.OrdinalIgnoreCase))
        {
            Folders.Protect(Path.GetDirectoryName(cached)!, usersMayRun: true);
            File.Copy(setupExe, cached, overwrite: true);
        }

        return Task.CompletedTask;
    }
}

/// <summary>
/// Setup's copy of itself taken away by an uninstall, once the uninstall is kept: until then it's what rolls it back. The
/// uninstall runs from a temp copy, and the copy Apps &amp; features ran waits for it, still running from this folder; so
/// the folder goes a moment after setup ends, where it can't go at once.
/// </summary>
public sealed class RemoveCachedSetupStep(string folder, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        Task.FromResult(new StepChanges([], [new DeleteFolderLaterCommit(folder)]));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct) => Task.CompletedTask;
}

/// <summary>A folder taken away now, or, where a running program holds it, by a command waiting a few seconds for it to end.</summary>
public sealed record DeleteFolderLaterCommit(string Path) : CommitAction
{
    public override string Describe() => $"Took away {Path}";

    public override Task CommitAsync(TransactionContext context, CancellationToken ct)
    {
        try
        {
            FileOperations.DeleteFolder(Path);
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException)
        {
            // cmd takes its command line as it's written (it knows no \" escapes), and a path can't hold a quote.
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "cmd.exe"))
            {
                Arguments = $"/c ping 127.0.0.1 -n 6 > nul & rmdir /s /q \"{Path}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
            })?.Dispose();
        }

        return Task.CompletedTask;
    }
}

/// <summary>Once the install is kept, the copies of setup's other versions go: only the one installed rolls it back.</summary>
public sealed record DeleteOtherCachedSetupsCommit(string SetupFolder, string Version) : CommitAction
{
    public override string Describe() => "Took away setup's copies of other versions";

    public override Task CommitAsync(TransactionContext context, CancellationToken ct)
    {
        if (Directory.Exists(SetupFolder))
        {
            foreach (var folder in Directory.EnumerateDirectories(SetupFolder).Where(folder => System.Version.TryParse(Path.GetFileName(folder), out _)
                         && !string.Equals(Path.GetFileName(folder), Version, StringComparison.Ordinal)))
            {
                FileOperations.DeleteFolder(folder);
            }
        }

        return Task.CompletedTask;
    }
}
