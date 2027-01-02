namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// What a month cost the business, from its books: the ingredients it used, and its labor, overhead and administrative
/// costs. Settings → Monthly Costs works out from them what a product's costing percentages would be
/// (MonthlyCostRules.Measure). No product's costing reads it.
/// </summary>
public sealed class MonthlyCost
{
    public int Id { get; set; }

    /// <summary>The month, as its first day. Unique.</summary>
    public DateOnly Month { get; set; }

    /// <summary>
    /// Whether the month counts towards the measured percentages: not for one unlike the others (December), or one whose
    /// amounts aren't all known yet.
    /// </summary>
    public bool IsIncluded { get; set; } = true;

    /// <summary>
    /// The ingredients used, packaging left out: purchases, adjusted for the change in stock, so what was wasted is in it.
    /// Null while it isn't known, as each of the amounts.
    /// </summary>
    public decimal? IngredientsUsed { get; set; }

    public decimal? LaborCost { get; set; }

    public decimal? OverheadCost { get; set; }

    /// <summary>Office staff, permits, bookkeeping.</summary>
    public decimal? AdministrativeCost { get; set; }
}
