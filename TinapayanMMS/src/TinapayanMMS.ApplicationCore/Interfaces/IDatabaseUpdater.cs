namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>
/// Brings the database up to this build as MMS Server starts (docs/plan/server.md): made when it isn't there, backed up
/// then migrated when it's behind, refused when a newer build has updated it.
/// </summary>
public interface IDatabaseUpdater
{
    /// <summary>The updates applied, by name; empty when there were none.</summary>
    Task<IReadOnlyList<string>> EnsureUpToDateAsync(CancellationToken cancellationToken);
}
