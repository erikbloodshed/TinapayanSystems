using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>The Material Requisition &amp; Transfer slips (SOP-PRD-001, steps 11–13, controls C9 and C10).</summary>
public interface IRequisitionRepository
{
    /// <summary>Every slip with its lines and releases, newest first.</summary>
    Task<IReadOnlyList<MaterialRequisition>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Issues a slip (MRS-YYYY-####) for an approved schedule's revision, from its Material Requirement: what pre-weigh's
    /// stock in date on the day covers, and what's to transfer, with the Batch Sheets it covers. Signed by a Production
    /// Planner; one a schedule's revision.
    /// </summary>
    Task<MaterialRequisition> IssueAsync(int savedPlanId, string? shift, string requestedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>
    /// The P&amp;W Officer releases what's to transfer (control C9): primary storage's lots in date on the day, earliest
    /// expiry first, taken off their cards and onto the slip, under the stock's lock. Refused when primary storage is short.
    /// </summary>
    Task ReleaseAsync(int id, uint version, string releasedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>
    /// A Storekeeper counts in each lot released (control C10): what's counted goes onto pre-weigh's card; what isn't goes
    /// back onto the card it left, so both show what actually moved.
    /// </summary>
    Task CountInAsync(int id, uint version, IReadOnlyDictionary<int, decimal?> counts, string countedBy, DateTime at, CancellationToken cancellationToken);
}
