using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Mms;

/// <summary>
/// The Material Requirements with the warehouse's stock beside pre-weigh's (SOP-PRD-001, steps 5–6): kept here, and read from
/// TinapayanMMS as one is worked out and whenever it's asked for again. A requirement is worked out whether MMS answers or not.
/// </summary>
public sealed class WarehouseRequirements(IMaterialRequirementRepository requirements, IRequisitionRepository requisitions, IMmsWarehouse warehouse, TimeProvider clock)
{
    private DateTime Now => clock.GetLocalNow().DateTime;

    public Task<IReadOnlyList<MaterialRequirement>> GetAllAsync(CancellationToken cancellationToken) => requirements.GetAllAsync(cancellationToken);

    /// <summary>Saves the requirement worked out for a schedule, and reads what the warehouse has of it.</summary>
    /// <returns>The requirement, and why the warehouse wasn't read; null when it was.</returns>
    public async Task<(MaterialRequirement Made, string? Unread)> WorkOutAsync(
        int savedPlanId, IReadOnlyList<RequirementDraft> drafts, string computedBy, CancellationToken cancellationToken)
    {
        var made = await requirements.CreateAsync(savedPlanId, drafts, computedBy, Now, cancellationToken);
        try
        {
            await ReadWarehouseAsync(made, cancellationToken);
            return (made, null);
        }
        catch (MmsUnavailableException ex)
        {
            return (made, ex.Message);
        }
    }

    public Task RecordCountAsync(MaterialRequirement requirement, IReadOnlyDictionary<int, decimal?> counts, string countedBy, CancellationToken cancellationToken) =>
        requirements.RecordCountAsync(requirement.Id, requirement.Version, counts, countedBy, Now, cancellationToken);

    /// <summary>
    /// Reads what the warehouse has in date on the requirement's production day and hasn't promised to others, and keeps it on its
    /// lines: what's promised to the schedule's own requisition is there for it.
    /// </summary>
    public async Task ReadWarehouseAsync(MaterialRequirement requirement, CancellationToken cancellationToken)
    {
        var own = (await requisitions.GetAllAsync(cancellationToken)).FirstOrDefault(r => r.SavedPlanId == requirement.SavedPlanId && r.ReplacedBy is null);
        var stock = await warehouse.GetStockAsync(requirement.ProductionDay, own?.SourceId, cancellationToken);
        await requirements.TakeWarehouseAsync(requirement.Id, stock, Now, cancellationToken);
    }
}
