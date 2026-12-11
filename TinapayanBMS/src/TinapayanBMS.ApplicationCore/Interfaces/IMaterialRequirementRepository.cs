using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>The Material Requirements (SOP-PRD-001, steps 5–6): worked out for a schedule, then both stores counted against them.</summary>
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
    /// Records one store's count (controls C4, C5): each line's grams counted, with the store's cards' balance of the lots in
    /// date on the production day beside it, and who counted (a Storekeeper for pre-weigh, the P&amp;W Officer for primary
    /// storage). A count can be recorded again. Checked against the requirement's version.
    /// </summary>
    Task<MaterialRequirement> RecordCountAsync(
        int id, uint version, StockStore store, IReadOnlyDictionary<int, decimal?> counts, string countedBy, DateTime at, CancellationToken cancellationToken);
}
