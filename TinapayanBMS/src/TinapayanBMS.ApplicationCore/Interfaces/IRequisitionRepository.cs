using TinapayanBMS.ApplicationCore.Mms;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>
/// The Material Requisition &amp; Transfer slips (SOP-PRD-001, steps 11–13, controls C9 and C10), as they're kept here. What's
/// asked of the warehouse about them is WarehouseRequisitions'.
/// </summary>
public interface IRequisitionRepository
{
    /// <summary>Every slip with its lines and releases, newest first.</summary>
    Task<IReadOnlyList<MaterialRequisition>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Issues a slip for an approved schedule's revision, from its Material Requirement: what pre-weigh's stock in date on the
    /// day covers, and what's to come from the warehouse, with the Batch Sheets it covers. Signed by a Production Planner; one
    /// standing a schedule's revision. Not sent to the warehouse yet.
    /// </summary>
    Task<MaterialRequisition> IssueAsync(int savedPlanId, string? shift, string requestedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>Deletes a slip the warehouse refused, which it never had: the one it took the place of is the schedule's again.</summary>
    Task DeleteUnsentAsync(int id, CancellationToken cancellationToken);

    /// <summary>
    /// Keeps how a slip stands as MMS has just said (RequisitionRules.Take). When another PC has kept the same meanwhile, that
    /// one's stays.
    /// </summary>
    Task TakeAsync(int id, MmsRequisition said, DateTime at, CancellationToken cancellationToken);

    /// <summary>
    /// A Storekeeper counts in each lot released and not counted in yet (control C10): what's counted goes onto pre-weigh's
    /// card; what isn't is kept to be told to the warehouse.
    /// </summary>
    Task CountInAsync(int id, IReadOnlyDictionary<int, decimal?> counts, string countedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>Records that the warehouse has been told what one count-in found short.</summary>
    /// <summary>A slip the warehouse no longer knows of is over: cancelled here, or deleted when it never said it had it.</summary>
    Task MarkGoneAsync(int id, DateTime at, CancellationToken cancellationToken);

    Task MarkReturnSentAsync(Guid returnId, DateTime at, CancellationToken cancellationToken);
}
