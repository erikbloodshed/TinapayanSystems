namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>
/// Brings the database up to this build (docs/plan/server.md): made when it isn't there, backed up then migrated when it's
/// behind, refused when a newer build has updated it. Setup runs it before it starts the service (--update-database,
/// docs/adr/0031), and MMS Server runs it again as it starts, finding nothing left to do.
/// </summary>
public interface IDatabaseUpdater
{
    Task<DatabaseUpdate> EnsureUpToDateAsync(CancellationToken cancellationToken);
}

/// <summary>
/// What bringing the database up to this build did: the updates applied, by name (none when it was up to date), and the
/// backup taken before them (none for a database made new, or one with nothing in it to lose).
/// </summary>
public sealed record DatabaseUpdate(IReadOnlyList<string> Applied, string? BackupPath);
