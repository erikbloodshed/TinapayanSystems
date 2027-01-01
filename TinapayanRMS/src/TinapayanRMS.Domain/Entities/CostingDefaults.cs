namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// The labor, overhead, administrative and markup percentages its costing starts
/// with, the cost buffer a new raw material starts with, and the business's VAT and wastage, which every product is priced
/// with, set in Settings. One row at most (Id 1); none until they're first saved, which reads as the
/// costing and VAT at zero, the buffer at <see cref="DefaultCostBufferPercent"/>
/// and the wastage at <see cref="DefaultWastagePercent"/>. A product keeps its own CostingParameters and a
/// material its own buffer: changing those defaults never touches a saved one. A product category can set its own
/// costing percentages in place of these (ProductCategory.LaborPercent…, CostingRules.DefaultCostingFor). The VAT and the
/// wastage are different: they aren't starting values but the figures every product is priced with, so changing either
/// reprices them all.
/// </summary>
public sealed class CostingDefaults
{
    /// <summary>The one row's id.</summary>
    public const int SingletonId = 1;

    /// <summary>The business-wide wastage until Settings says otherwise.</summary>
    public const decimal DefaultWastagePercent = 3m;

    /// <summary>The cost buffer a new raw material starts with until Settings says otherwise.</summary>
    public const decimal DefaultCostBufferPercent = 10m;

    public int Id { get; set; } = SingletonId;

    public decimal LaborPercent { get; set; }

    public decimal OverheadPercent { get; set; }

    public decimal AdministrativePercent { get; set; }

    /// <summary>Markup on cost, as CostingParameters.MarkupPercent.</summary>
    public decimal MarkupPercent { get; set; }

    /// <summary>The business's VAT, added on top of every product's marked-up price, as a percentage.</summary>
    public decimal VatPercent { get; set; }

    /// <summary>
    /// The business-wide Wastage %, 0 to 100: a cost allowance for what's lost making a product, added to every product's
    /// costing as a percentage of its ingredient (sub-recipe) cost, packaging left out (CostingRules.CalculateSellingPrice).
    /// Added once, on the product's whole recipe cost, never again at each level of a composite.
    /// </summary>
    public decimal WastagePercent { get; set; } = DefaultWastagePercent;

    /// <summary>
    /// A new raw material's Cost Buffer %, as RawMaterial.CostBufferPercent: 0 to 100. Only a purchased one keeps it: a
    /// linked ingredient takes the buffer of the one it's linked to, and a made one has none of its own.
    /// </summary>
    public decimal CostBufferPercent { get; set; } = DefaultCostBufferPercent;

    /// <summary>
    /// What a suggested price is rounded up to a multiple of, such as 0.25 or 1: a price the business would charge.
    /// 0 for none. Only the rounded figures shown beside the costing's exact ones follow it (CostingRules.RoundPriceUp).
    /// </summary>
    public decimal PriceRoundingStep { get; set; }

    /// <summary>
    /// Settings' Warn Below %: a product's current price is flagged short of its target only when it earns under both
    /// its own Markup % and this (ProductCostSummary.IsBelowTargetMarkup), 0 or more; null flags any shortfall from its
    /// Markup %. At 28, a product aiming for 30% is flagged under 28%, and one aiming for 20% still under 20%. A product
    /// category can set its own (ProductCategory.MarkupFloorPercent). Only the warnings follow it; no figure does.
    /// </summary>
    public decimal? MarkupFloorPercent { get; set; }
}
