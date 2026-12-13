using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.ApplicationCore.Mms;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>The Material Requirements (SOP-PRD-001, steps 5–6): worked out for a schedule, then pre-weigh counted against them and the warehouse's stock read.</summary>
public interface IMaterialRequirementRepository
{
    /// <summary>Every requirement with its lines, newest first.</summary>
    Task<IReadOnlyList<MaterialRequirement>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Saves the requirement worked out for a schedule's current revision, numbered MRQ-YYYY-####, each line with the groups
    /// it's weighed in; refused for a plan that isn't a schedule, or whose revision has one already. Signed by a Production
    /// Planner.
    /// </summary>
    Task<MaterialRequirement> CreateAsync(int savedPlanId, IReadOnlyList<RequirementDraft> drafts, string computedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>
    /// Records a Storekeeper's count of pre-weigh (controls C4, C5): each line's grams counted, with the cards' balance of the
    /// lots in date on the production day beside it. A count can be recorded again. Checked against the requirement's version.
    /// </summary>
    Task<MaterialRequirement> RecordCountAsync(
        int id, uint version, IReadOnlyDictionary<int, decimal?> counts, string countedBy, DateTime at, CancellationToken cancellationToken);

    /// <summary>Keeps what the warehouse has of each line's material, as MMS has just said (MaterialRequirementRules.TakeWarehouse).</summary>
    Task TakeWarehouseAsync(int id, IReadOnlyList<MmsStock> stock, DateTime at, CancellationToken cancellationToken);
}
