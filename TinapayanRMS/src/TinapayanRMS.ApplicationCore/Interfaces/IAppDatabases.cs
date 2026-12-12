using Tinapayan.Shared.Core.Interfaces;

namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>
/// The app's databases: the backups of the one it uses (<see cref="IDatabaseBackups"/>), starting it over, and the others on
/// its server that hold the app's data (Settings → Databases).
/// </summary>
public interface IAppDatabases : IDatabaseBackups
{
    /// <summary>The database the app uses, as its connection string names it.</summary>
    Task<string> DatabaseNameAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Empties the database: after a safety backup of it as it is (<see cref="BackupKind.BeforeStartOver"/>), an empty one
    /// with every update of the app takes its place, as a restored copy does, holding only what a new database starts with.
    /// Nothing is kept, the password included, so the app asks for a new one. Whatever goes wrong before the swap, the
    /// database is left as it was. Returns the safety backup.
    /// </summary>
    Task<DatabaseBackup> StartOverAsync(CancellationToken cancellationToken);

    /// <summary>
    /// The databases on the app's server that hold the app's data (any of its updates recorded), by name: the ones Settings →
    /// Databases can open. The backups' scratch databases and other apps' aren't among them.
    /// </summary>
    Task<IReadOnlyList<string>> ListAppDatabasesAsync(CancellationToken cancellationToken);

    /// <summary>
    /// How big each of <paramref name="names"/> is on the disk, by name; one dropped since it was listed is left out. The
    /// server walks every file of a database for it, a quarter of a second or so each on the developer's PC, so only the
    /// databases shown are sized.
    /// </summary>
    Task<IReadOnlyList<AppDatabase>> SizeAsync(IReadOnlyCollection<string> names, CancellationToken cancellationToken);

    /// <summary>
    /// Makes a new database named <paramref name="name"/> on the app's server, with every update of the app and only what a
    /// new database starts with. Refused when a database has that name; nothing is left of one that fails part-way.
    /// </summary>
    Task CreateEmptyAsync(string name, CancellationToken cancellationToken);

    /// <summary>
    /// Makes a new database named <paramref name="name"/> from <paramref name="backup"/>, brought up to this version of the
    /// app as a restore's is, refused as a restore refuses one; the database the app has open is never touched. Refused
    /// when a database has that name; nothing is left of one that fails part-way.
    /// </summary>
    Task CreateFromBackupAsync(DatabaseBackup backup, string name, CancellationToken cancellationToken);
}

/// <summary>A database on the app's server that holds the app's data, and how big it is on the disk.</summary>
public sealed record AppDatabase(string Name, long SizeBytes);
