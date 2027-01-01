using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;

namespace TinapayanRMS.UseCases.Database;

/// <summary>
/// The databases on this PC's server that hold the app's data, and which one the app opens for this Windows user
/// (Settings → Databases, Restore as New Database on the Backups page, and the sign-in panel's Open Another Database). A
/// new one is made empty or from a backup, under a name DatabaseNameRules takes; the database open is never touched. What
/// the user opens takes effect as the app starts again, which the screen asks the window for. A refusal is a
/// <see cref="BusinessRuleException"/>, in words for the business's staff.
/// </summary>
public interface IDatabaseLibrary
{
    /// <summary>The installed database, which the Recipe API reads.</summary>
    string InstalledName { get; }

    /// <summary>The database the app has open.</summary>
    string OpenName { get; }

    /// <summary>
    /// The app's databases on the server, by name, but the tests' and the benchmarks' (DatabaseNameRules.IsTests), which a
    /// developer's server holds a dozen of; unless one is the database open, as in a test.
    /// </summary>
    Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken);

    /// <summary>Those of <see cref="ListNamesAsync"/>, each with its size, which takes the server a while.</summary>
    Task<IReadOnlyList<AppDatabase>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Makes a new empty database under <paramref name="typedName"/>, as DatabaseNameRules takes it; returns its name.</summary>
    Task<string> CreateEmptyAsync(string? typedName, CancellationToken cancellationToken);

    /// <summary>Makes a new database from <paramref name="backup"/> under <paramref name="typedName"/>; returns its name.</summary>
    Task<string> CreateFromBackupAsync(DatabaseBackup backup, string? typedName, CancellationToken cancellationToken);

    /// <summary>Opens <paramref name="name"/> from the app's next start on.</summary>
    void Choose(string name);
}

/// <inheritdoc cref="IDatabaseLibrary"/>
public sealed class DatabaseLibrary(IAppDatabases backups, IDatabaseChoice choice) : IDatabaseLibrary
{
    public string InstalledName => choice.Installed;

    public string OpenName => choice.Open;

    public async Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken) =>
        [.. (await backups.ListAppDatabasesAsync(cancellationToken)).Where(name => !DatabaseNameRules.IsTests(name) || name == OpenName)];

    public async Task<IReadOnlyList<AppDatabase>> ListAsync(CancellationToken cancellationToken) =>
        await backups.SizeAsync(await ListNamesAsync(cancellationToken), cancellationToken);

    public async Task<string> CreateEmptyAsync(string? typedName, CancellationToken cancellationToken)
    {
        var name = await NewNameAsync(typedName, cancellationToken);
        await backups.CreateEmptyAsync(name, cancellationToken);
        return name;
    }

    public async Task<string> CreateFromBackupAsync(DatabaseBackup backup, string? typedName, CancellationToken cancellationToken)
    {
        var name = await NewNameAsync(typedName, cancellationToken);
        await backups.CreateFromBackupAsync(backup, name, cancellationToken);
        return name;
    }

    public void Choose(string name) => choice.Choose(name);

    /// <summary>
    /// The name checked against the app's databases. The server's others (another app's) are found by the server itself,
    /// which refuses a name that's taken.
    /// </summary>
    private async Task<string> NewNameAsync(string? typedName, CancellationToken cancellationToken) =>
        DatabaseNameRules.NewName(typedName, await backups.ListAppDatabasesAsync(cancellationToken));
}
