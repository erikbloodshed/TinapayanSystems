using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>The staff who sign for SOP-PRD-001's steps (Settings → Staff).</summary>
public interface IStaffRepository
{
    /// <summary>Every member of staff, active or not, by name.</summary>
    Task<IReadOnlyList<StaffMember>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Adds (Id 0) or updates a member of staff after StaffRules' checks, refused when another has their name or, for an
    /// update, with a SavedSinceException when they've been saved since their Version. Returns their id.
    /// </summary>
    Task<int> SaveAsync(StaffMember member, CancellationToken cancellationToken);

    /// <summary>Deletes a member of staff. What they signed keeps their name.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
