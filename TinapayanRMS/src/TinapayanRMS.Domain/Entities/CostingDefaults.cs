using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.Domain.Entities;

/// <summary>
/// The stage a new product is filed in, the labor, overhead, administrative and markup percentages its costing starts
/// with, the cost buffer a new raw material starts with, and the shop's VAT and wastage, which every product is priced
/// with, set in Settings. One row at most (Id 1); none until they're first saved, which reads as new products in
/// <see cref="DefaultNewProductStage"/>, the costing and VAT at zero, the buffer at <see cref="DefaultCostBufferPercent"/>
/// and the wastage at <see cref="DefaultWastagePercent"/>. A product keeps its own stage and CostingParameters and a
/// material its own buffer: changing those defaults never touches a saved one. A product category can set its own
/// costing percentages in place of these (ProductCategory.LaborPercent…, CostingRules.DefaultCostingFor). The VAT and the
/// wastage are different: they aren't starting values but the figures every product is priced with, so changing either
/// reprices them all. The row also holds which optional fields the Raw Materials form shows (<see cref="ShowAllergens"/>,
/// <see cref="ShowTolerance"/>, Settings → Optional Fields): the shop's one row of settings, which that screen reads anyway.
/// </summary>
public sealed class CostingDefaults
{
    /// <summary>The one row's id.</summary>
    public const int SingletonId = 1;

    /// <summary>The shop-wide wastage until Settings says otherwise.</summary>
    public const decimal DefaultWastagePercent = 3m;

    /// <summary>The cost buffer a new raw material starts with until Settings says otherwise.</summary>
    public const decimal DefaultCostBufferPercent = 10m;

    /// <summary>The stage a new product goes in until Settings says otherwise.</summary>
    public const ProductStage DefaultNewProductStage = ProductStage.Production;

    public int Id { get; set; } = SingletonId;

    public decimal LaborPercent { get; set; }

    public decimal OverheadPercent { get; set; }

    public decimal AdministrativePercent { get; set; }

    /// <summary>Markup on cost, as CostingParameters.MarkupPercent.</summary>
    public decimal MarkupPercent { get; set; }

    /// <summary>The shop's VAT, added on top of every product's marked-up price, as a percentage.</summary>
    public decimal VatPercent { get; set; }

    /// <summary>
    /// The shop-wide Wastage %, 0 to 100: a cost allowance for what's lost making a product, added to every product's
    /// costing as a percentage of its ingredient (sub-assembly) cost, packaging left out (CostingRules.CalculateSellingPrice).
    /// Added once, on the product's whole recipe cost, never again at each level of a composite.
    /// </summary>
    public decimal WastagePercent { get; set; } = DefaultWastagePercent;

    /// <summary>
    /// A new raw material's Cost Buffer %, as RawMaterial.CostBufferPercent: 0 to 100. Only a purchased one keeps it: a
    /// linked ingredient takes the buffer of the one it's linked to, and a made one has none of its own.
    /// </summary>
    public decimal CostBufferPercent { get; set; } = DefaultCostBufferPercent;

    /// <summary>
    /// Where the Products screen's New files a product (Production or Innovation). New Product Here keeps
    /// its folder's stage, and a clone or variant starts in Innovation whatever this is.
    /// </summary>
    public ProductStage NewProductStage { get; set; } = DefaultNewProductStage;

    /// <summary>
    /// What a suggested price is rounded up to a multiple of, such as 0.25 or 1: a price the shop would charge.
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

    /// <summary>
    /// Whether the Raw Materials form shows an ingredient's Allergens (RawMaterial.Allergens), set in Settings → Optional
    /// Fields: off until it's ticked. Hidden, what's saved is kept and saved again as it is, and the Recipe API still serves
    /// it to TinapayanBMS.
    /// </summary>
    public bool ShowAllergens { get; set; }

    /// <summary>Whether the Raw Materials form shows an ingredient's Tolerance % (RawMaterial.TolerancePercent), as <see cref="ShowAllergens"/>.</summary>
    public bool ShowTolerance { get; set; }
}
