using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TinapayanRMS.Setup.Core.Transactions;

namespace TinapayanRMS.Setup.Core.Windows;

/// <summary>
/// The Recipe API's settings in its data folder (docs/adr/0021, 0023), as Setup-RecipeApi.ps1 writes them: recipeapi.json
/// with its key and the role it reads the database as (a test copy's own port too), and pgpass.conf with that role's
/// password, both read by the service alone (and administrators).
/// </summary>
public static class RecipeApiSettings
{
    public const string SettingsFile = "recipeapi.json";

    public const string PassFile = "pgpass.conf";

    /// <summary>The key the Recipe API wants in X-Api-Key, or null when none is set.</summary>
    public static string? KeyOf(string dataFolder) => Read(dataFolder)?["RecipeApi"]?["Key"]?.GetValue<string>() is { Length: > 0 } key ? key : null;

    /// <summary>
    /// Whether it's set up: its settings hold a key and the role it reads as, and its pgpass.conf a password for that role
    /// (Setup-RecipeApi.ps1's, or an earlier setup's).
    /// </summary>
    public static bool IsConfigured(string dataFolder)
    {
        var settings = Read(dataFolder);
        var reader = settings?["Database"]?["ReadOnlyUser"]?.GetValue<string>();
        var passFile = Path.Combine(dataFolder, PassFile);
        return KeyOf(dataFolder) is not null && reader is { Length: > 0 } && File.Exists(passFile)
               && PgPassRules.PasswordOf(File.ReadAllLines(passFile), "localhost", PostgresPortRules.Default, "postgres", reader) is not null;
    }

    /// <summary>
    /// The settings with the key (the one there, or <paramref name="newKey"/>) and the install's reader role set,
    /// everything else in them kept; a test copy's own port (the shop's is the one beside the Recipe API, 5290).
    /// </summary>
    public static byte[] Json(string dataFolder, InstallIdentity identity, string newKey, out bool keyMade)
    {
        var settings = Read(dataFolder) ?? new JsonObject();
        keyMade = KeyOf(dataFolder) is null;
        Section(settings, "RecipeApi")["Key"] = keyMade ? newKey : KeyOf(dataFolder);
        Section(settings, "Database")["ReadOnlyUser"] = identity.ReaderRole;
        if (!identity.IsShop)
        {
            var endpoints = Section(Section(settings, "Kestrel"), "Endpoints");
            Section(endpoints, "Http")["Url"] = $"http://*:{identity.Port.ToString(CultureInfo.InvariantCulture)}";
        }

        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            settings.WriteTo(json);
        }

        return buffer.ToArray();
    }

    private static JsonObject Section(JsonObject parent, string name)
    {
        if (parent[name] is JsonObject section)
        {
            return section;
        }

        section = new JsonObject();
        parent[name] = section;
        return section;
    }

    private static JsonObject? Read(string dataFolder)
    {
        var file = Path.Combine(dataFolder, SettingsFile);
        if (!File.Exists(file))
        {
            return null;
        }

        try
        {
            return JsonNode.Parse(File.ReadAllText(file)) as JsonObject;
        }
        catch (JsonException)
        {
            throw new InvalidOperationException($"{file} isn't JSON setup can read: put it right or delete it, then run setup again.");
        }
    }
}

/// <summary>
/// The Recipe API set up (docs/adr/0021, 0023), as New-DatabaseReader.ps1 and Setup-RecipeApi.ps1 do it by hand: its
/// reader role (the install's own, made as postgres where it isn't there, given a new password, the right to read every
/// table and none to write), its data folder kept for administrators and its service (the logs its service writes, everyone may read),
/// its settings with its key (a new one where it had none, shown once at the end, for the shop's other apps) and the
/// role's password in its own pgpass.conf. Undone by dropping the role it made (or giving it back its old password) and
/// putting the folder back as it was.
/// </summary>
public sealed class SetUpRecipeApiStep(InstallIdentity identity, PostgresTarget superuser, string title) : ITransactionStep
{
    public string Title => title;

    /// <summary>The key made, where the Recipe API had none: shown once, for the shop's other apps.</summary>
    public string? NewKey { get; private set; }

    public async Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct)
    {
        var role = Psql.Name(identity.ReaderRole);
        var existed = await Psql.RunAsync(context, superuser, $"SELECT count(*) FROM pg_roles WHERE rolname = '{role}'", ct).ConfigureAwait(false) == "1";
        string? verifier = null;
        if (existed)
        {
            verifier = context.NewCopyPath("role-verifier");
            await File.WriteAllTextAsync(verifier, await Psql.RunAsync(context, superuser, $"SELECT rolpassword FROM pg_authid WHERE rolname = '{role}'", ct).ConfigureAwait(false), ct)
                .ConfigureAwait(false);
        }

        return StepChanges.UndoneBy(FolderSnapshot.Take(context, identity.RecipeApiDataFolder), new RestoreRoleUndo(superuser, role, existed, verifier));
    }

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var role = Psql.Name(identity.ReaderRole);
        var password = RandomNumberGenerator.GetHexString(48, lowercase: true);
        await Psql.RunSecretAsync(context, superuser,
            $"""
            DO $$ BEGIN IF NOT EXISTS (SELECT FROM pg_roles WHERE rolname = '{role}') THEN CREATE ROLE "{role}"; END IF; END $$;
            ALTER ROLE "{role}" WITH LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD '{password}';
            GRANT pg_read_all_data TO "{role}";
            """, ct).ConfigureAwait(false);
        context.Faults.At("reader role");

        var folder = identity.RecipeApiDataFolder;
        Folders.Protect(folder, service: identity.ServiceName, serviceReadsOnly: true, usersMayOpen: true);
        Folders.Protect(Path.Combine(folder, "logs"), usersMayRun: true, service: identity.ServiceName);
        var settings = RecipeApiSettings.Json(folder, identity, RandomNumberGenerator.GetHexString(64, lowercase: true), out var keyMade);

        // Written afresh, so each takes the folder's protection rather than keeping what an older file had.
        Rewrite(Path.Combine(folder, RecipeApiSettings.SettingsFile), settings);
        context.Faults.At("settings written");
        Rewrite(Path.Combine(folder, RecipeApiSettings.PassFile),
            new UTF8Encoding(false).GetBytes(PgPassRules.Line("localhost", PostgresPortRules.Default.ToString(CultureInfo.InvariantCulture), "*", role, password) + "\n"));
        NewKey = keyMade ? RecipeApiSettings.KeyOf(folder) : null;
    }

    private static void Rewrite(string path, byte[] bytes)
    {
        File.Delete(path);
        File.WriteAllBytes(path, bytes);
    }
}

/// <summary>
/// The last check before the install is kept: the Recipe API answers /status as the new version, with its key, its
/// service still running, within two minutes. Where the database was left to the app (<paramref name="databaseLeftToApp"/>:
/// the user installing has no password for the app's role, or the backups folder is another Windows user's), /status
/// can't read it until the app has brought it up to date, and answers 503 saying so: the service answering at all, with
/// its key, is the check then. Nothing to undo: it changes nothing.
/// </summary>
public sealed class CheckRecipeApiStep(InstallIdentity identity, string version, Func<bool> databaseLeftToApp, string title) : ITransactionStep
{
    public string Title => title;

    /// <summary>How long it waits for the answer it wants: two minutes, less in the tests.</summary>
    internal TimeSpan WaitFor { get; init; } = TimeSpan.FromMinutes(2);

    public Task<StepChanges> CaptureAsync(TransactionContext context, CancellationToken ct) => Task.FromResult(StepChanges.None);

    public async Task RunAsync(TransactionContext context, IProgress<string>? detail, CancellationToken ct)
    {
        var address = new Uri($"http://localhost:{identity.Port.ToString(CultureInfo.InvariantCulture)}/api/v1/status");
        var logs = Path.Combine(identity.RecipeApiDataFolder, "logs");
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        if (RecipeApiSettings.KeyOf(identity.RecipeApiDataFolder) is { } key)
        {
            client.DefaultRequestHeaders.Add("X-Api-Key", key);
        }

        var giveUpAt = DateTime.UtcNow + WaitFor;
        while (true)
        {
            if (context.Windows.Services.State(identity.ServiceName) is ServiceState.Stopped or ServiceState.Missing)
            {
                throw new InvalidOperationException($"The Recipe API stopped as it started: what it said is in its log, in {logs}.");
            }

            var (status, answered, said) = await AskAsync(client, address, ct).ConfigureAwait(false);
            if (answered == version || (status == 503 && databaseLeftToApp()))
            {
                context.Faults.At("recipe api answered");
                return;
            }

            if (DateTime.UtcNow > giveUpAt)
            {
                throw new TimeoutException(answered is not null
                    ? $"The Recipe API answers as {answered}, not {version}."
                    : $"The Recipe API didn't answer at {address} within {WaitFor.TotalMinutes:0} minutes: {said} Its log is in {logs}.");
            }

            detail?.Report(answered is null ? "waiting for it to answer" : $"it answers as {answered}");
            await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
        }
    }

    // What /status answered: its status code (0 for none) and the version it says, or null and why not.
    private static async Task<(int Status, string? Version, string Said)> AskAsync(HttpClient client, Uri address, CancellationToken ct)
    {
        try
        {
            using var response = await client.GetAsync(address, ct).ConfigureAwait(false);
            var status = (int)response.StatusCode;
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using var json = JsonDocument.Parse(body.Length > 0 ? body : "{}");
            if (!response.IsSuccessStatusCode)
            {
                return (status, null, json.RootElement.TryGetProperty("error", out var error) ? $"{status}, {error.GetString()}" : $"it answered {status}.");
            }

            return json.RootElement.TryGetProperty("version", out var version) && version.ValueKind == JsonValueKind.String
                ? (status, version.GetString(), "")
                : (status, "an earlier version (it doesn't say which)", "");
        }
        catch (Exception failed) when (failed is HttpRequestException or TaskCanceledException or JsonException && !ct.IsCancellationRequested)
        {
            return (0, null, failed.Message);
        }
    }
}
