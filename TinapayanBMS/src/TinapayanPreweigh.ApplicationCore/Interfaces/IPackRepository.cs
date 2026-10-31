using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.ApplicationCore.Interfaces;

/// <summary>The weighed packs, and the sessions they were recorded in.</summary>
public interface IPackRepository
{
    /// <summary>Saves a session with its packs and their lines, all or nothing. Returns the session's id.</summary>
    Task<int> RecordAsync(PrepSession session, CancellationToken cancellationToken);

    /// <summary>
    /// The packs in <paramref name="status"/>, or every pack when null, without their lines: by mix, then when weighed, then
    /// batch, then group.
    /// </summary>
    Task<IReadOnlyList<Pack>> GetAsync(PackStatus? status, CancellationToken cancellationToken);

    /// <summary>What a pack was weighed with, in its order.</summary>
    Task<IReadOnlyList<PackLine>> GetLinesAsync(int packId, CancellationToken cancellationToken);

    /// <summary>
    /// Marks a pack used, discarded (with <paramref name="reason"/>), or on hand again, as the copy read at
    /// <paramref name="version"/>. Refused when another PC changed it since. Returns its new version.
    /// </summary>
    Task<uint> SetStatusAsync(int packId, uint version, PackStatus status, string? reason, CancellationToken cancellationToken);
}
