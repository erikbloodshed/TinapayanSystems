using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Tinapayan.Shared.Setup;
using Tinapayan.Shared.Setup.Transactions;
using Tinapayan.Shared.Setup.Windows;

namespace TinapayanMMS.Setup.Servers;

/// <summary>
/// MMS Server set up in PostgreSQL (docs/plan/server.md), as Setup-Server.ps1 does it by hand: its role and database and
/// the role's password in the service's own pgpass.conf (Setup-Database.ps1, the postgres password read from where it's
/// kept), its settings (server.json), its data folder kept for itself and administrators, its certificate, and the values
/// in HKLM that say it's set up. Undone by dropping the database, or the section of it, and the role it made (or giving
/// the role back its old password), and putting the folder and registry back as they were.
/// </summary>
public sealed class SetUpServerStep(InstallIdentity identity, string database, string staged, string postgresBin, string title) : ITransactionStep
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

        // In the database the apps share, only MMS's section is this step's to take away again.
        UndoAction takeAway = identity.IsShared(database)
            ? await DropSectionUndo.OfMakingAsync(context, Superuser, database, identity.App.Section, Role, ct).ConfigureAwait(false)
            : new DropDatabaseUndo(Superuser, database, await Psql.DatabaseExistsAsync(context, Superuser, database, ct).ConfigureAwait(false));
        return StepChanges.UndoneBy(
            new RestoreRegistryKeyUndo(RegistryRoot.LocalMachine, identity.RegistryKey, RegistryPlaces.Key(RegistryRoot.LocalMachine, identity.RegistryKey)),
            FolderSnapshot.Take(context, identity.ServiceDataFolder),
            new RestoreRoleUndo(Superuser, Role, roleExisted, verifier),
            takeAway);
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var programs = context.Windows.Programs;
        Folders.Protect(identity.ServiceDataFolder, service: identity.ServiceName);
        var passFile = Path.Combine(identity.ServiceDataFolder, "pgpass.conf");
        var made = await programs.RunAsync(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
            ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", Path.Combine(staged, "Scripts", "Setup-Database.ps1"),
                "-Database", database, .. identity.IsShared(database) ? ["-Section", identity.App.Section] : Array.Empty<string>(), "-Role", Role,
                "-Port", PostgresPortRules.Default.ToString(CultureInfo.InvariantCulture), "-PgPassFile", passFile,
                "-PostgresBin", postgresBin, "-PostgresPassFile", KeptPassword.FileFor(identity.App), "-NonInteractive", "-ResetUnknownRolePassword"],
            null, detail, ct).ConfigureAwait(false);
        if (made.ExitCode != 0)
        {
            throw new InvalidOperationException($"MMS Server could not be given its database: {made.Said}");
        }

        context.Faults.At("server database");
        await File.WriteAllTextAsync(Path.Combine(identity.ServiceDataFolder, "server.json"), ServerSettings.Json(identity, database), new UTF8Encoding(false), ct).ConfigureAwait(false);
        var certificate = await programs.RunAsync(Path.Combine(staged, "Server", "TinapayanMMS.Server.exe"),
            ["--fingerprint", $"--Server:DataFolder={identity.ServiceDataFolder}"], null, null, ct).ConfigureAwait(false);
        if (certificate.ExitCode != 0)
        {
            throw new InvalidOperationException($"MMS Server could not make its certificate: {certificate.Said}");
        }

        using var machine = RegistryPlaces.Base(RegistryRoot.LocalMachine);
        using var key = machine.CreateSubKey(identity.RegistryKey, writable: true);
        key.SetValue("ServerCertificateFingerprint", certificate.Output.Trim());
        key.SetValue("ServerConfigured", 1, Microsoft.Win32.RegistryValueKind.DWord);
    }
}

/// <summary>
/// The folder MMS Server keeps its backups in, for its service, SYSTEM and Administrators alone: each is the whole database,
/// which no other Windows user of this PC may read, nor add one for an administrator to put back. Done by every install,
/// update and repair, as the folder an older one left may let them. Undone by giving it back the protection it had.
/// </summary>
public sealed class KeepBackupsStep(string folder, string service, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        Task.FromResult(StepChanges.UndoneBy(new RestoreFolderProtectionUndo(folder, Folders.Sddl(folder))));

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        Folders.Protect(folder, service: service);
        return Task.CompletedTask;
    }
}

/// <summary>
/// MMS Server's settings in its data folder, as Setup-Server.ps1 writes them: its database and role, reached on PostgreSQL's
/// own port, which the connection doesn't name; a test copy's own port too.
/// </summary>
public static class ServerSettings
{
    // As MMS Server itself reads them: a comment or a last comma left by a hand doesn't stop it.
    private static readonly JsonDocumentOptions AsTheServerReads = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>The settings file of the install's server.</summary>
    public static string PathOf(InstallIdentity identity) => Path.Combine(identity.ServiceDataFolder, "server.json");

    /// <summary>
    /// The database the server here is set up on, or null where there's none, or this Windows user can't read its settings.
    /// Settings that aren't JSON read as none, for an uninstall; anything else setup does stops at <see cref="Problem"/>.
    /// </summary>
    public static string? DatabaseIn(InstallIdentity identity)
    {
        try
        {
            return DatabaseIn(File.ReadAllText(PathOf(identity)));
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Why the server's settings here can't be used, or null: taken for none, its data would be moved again.</summary>
    public static string? Problem(InstallIdentity identity)
    {
        try
        {
            using var settings = File.Exists(PathOf(identity)) ? JsonDocument.Parse(File.ReadAllText(PathOf(identity)), AsTheServerReads) : null;
            return null;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or JsonException)
        {
            return $"MMS Server's settings, {PathOf(identity)}, cannot be read: {unread.Message} Correct them, then run setup again.";
        }
    }

    /// <summary>The database <paramref name="json"/>'s connection names, or null when it names none.</summary>
    public static string? DatabaseIn(string json) =>
        JsonNode.Parse(json, documentOptions: AsTheServerReads)?["ConnectionStrings"]?["Default"]?.GetValue<string>() is { } connection
            ? connection.Split(';').Select(part => part.Split('=', 2)).FirstOrDefault(IsDatabase)?[1].Trim()
            : null;

    /// <summary>
    /// <paramref name="current"/> with its connection on <paramref name="database"/>, which the data is moved into from
    /// <paramref name="moveFrom"/>; everything else in it kept (a port, the folder of PostgreSQL's tools).
    /// </summary>
    public static string On(string current, string database, string? moveFrom)
    {
        var settings = JsonNode.Parse(current, documentOptions: AsTheServerReads) as JsonObject ?? throw new InvalidOperationException("MMS Server's settings (server.json) are not settings.");
        var connection = settings["ConnectionStrings"]?["Default"]?.GetValue<string>()
            ?? throw new InvalidOperationException("MMS Server's settings (server.json) name no database.");
        settings["ConnectionStrings"]!["Default"] = string.Join(';',
            connection.Split(';').Select(part => IsDatabase(part.Split('=', 2)) ? $"Database={database}" : part));
        settings["Database"] = new JsonObject { ["MoveFrom"] = moveFrom };
        using var written = new MemoryStream();
        using (var json = new Utf8JsonWriter(written, new JsonWriterOptions { Indented = true }))
        {
            settings.WriteTo(json);
        }

        return Encoding.UTF8.GetString(written.ToArray());
    }

    private static bool IsDatabase(string[] part) => part.Length == 2 && part[0].Trim().Equals("Database", StringComparison.OrdinalIgnoreCase);

    public static string Json(InstallIdentity identity, string database)
    {
        var connection = $"Host=localhost;Database={database};Username={identity.ServerRole};Passfile={Path.Combine(identity.ServiceDataFolder, "pgpass.conf")}";
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteStartObject("ConnectionStrings");
            json.WriteString("Default", connection);
            json.WriteEndObject();
            if (identity.IsShared(database))
            {
                json.WriteStartObject("Database");
                json.WriteString("MoveFrom", identity.EarlierDatabase);
                json.WriteEndObject();
            }

            json.WriteStartObject("Server");
            json.WriteString("DataFolder", identity.ServiceDataFolder);
            if (!identity.IsLive)
            {
                json.WriteStartObject("Discovery");
                json.WriteNumber("Port", identity.Port);
                json.WriteEndObject();
            }

            json.WriteEndObject();
            if (!identity.IsLive)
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
/// The settings of a server already set up pointed at the database the business's apps share, the rest of them kept, so the
/// update moves the data into it (the repository's docs/adr/0004). Undone by putting the file back.
/// </summary>
public sealed class PointServerStep(InstallIdentity identity, string database, string title) : ITransactionStep
{
    private WriteFileStep? write;

    public string Title => title;

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        var path = ServerSettings.PathOf(identity);
        var json = await File.ReadAllTextAsync(path, ct).ConfigureAwait(false);
        write = new WriteFileStep(path, new UTF8Encoding(false).GetBytes(ServerSettings.On(json, database, identity.EarlierDatabase)), title);
        return await write.CaptureAsync(context, ct).ConfigureAwait(false);
    }

    public Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct) => write!.RunAsync(context, detail, ct);
}

/// <summary>
/// The business's data brought up to the new version by the new MMS Server (--update-database, docs/adr/0031), before its
/// service starts: a Before update backup, then the updates, said as they're done; moved in from <paramref name="moveFrom"/>
/// first, where MMS's section of the database holds none (the repository's docs/adr/0004). Undone by the copy taken before,
/// and by letting the database it was moved from be written to again.
/// </summary>
public sealed class UpdateServerDatabaseStep(InstallIdentity identity, string staged, PostgresTarget serverRole, string? moveFrom, string title) : ITransactionStep
{
    public string Title => title;

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) =>
        ReopenDatabaseUndo.OfMoveAsync(context, serverRole, moveFrom, ct);

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var update = await context.Windows.Programs.RunAsync(Path.Combine(staged, "Server", "TinapayanMMS.Server.exe"),
            ["--update-database", $"--Server:DataFolder={identity.ServiceDataFolder}"], null, detail, ct).ConfigureAwait(false);
        if (update.ExitCode != 0)
        {
            throw new InvalidOperationException($"MMS Server could not bring the business's data up to this version: {update.Said}");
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
                throw new InvalidOperationException(ServiceLog.Explain("MMS Server stopped as it started.", identity.ServiceDataFolder, context));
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
                    : ServiceLog.Explain($"MMS Server did not answer at {address} within {WaitFor.TotalMinutes:0} minutes: {check.Problem}", identity.ServiceDataFolder, context));
            }

            detail?.Report(check.Answered ? $"it answers as {check.Version}" : "waiting for it to answer");
            await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
        }
    }
}
