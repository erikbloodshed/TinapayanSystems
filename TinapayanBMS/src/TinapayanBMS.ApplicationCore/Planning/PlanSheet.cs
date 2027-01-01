namespace TinapayanBMS.ApplicationCore.Planning;

/// <summary>
/// A production plan as the Plan screen shows it, as RMS's Production Plan did: the mixes to make in their batches (its
/// Mixing Sheet), the made ingredients to prepare for them, the purchase requisition, what it couldn't work out, and the
/// products the spare can go to.
/// </summary>
/// <param name="Notes">What the plan couldn't work out, in sentences: a section with no piece size, a made ingredient with no BOM.</param>
/// <param name="SpareUses">The Use the spare buttons ("30 Ube Roll"), in the plan's order.</param>
/// <param name="TotalCost">What the materials needed cost, at buffered costs.</param>
/// <param name="TotalBuyCost">What the whole purchase units to purchase cost, at their brands' prices: the money to take to the market.</param>
public sealed record PlanSheet(
    IReadOnlyList<SheetMix> Mixes,
    IReadOnlyList<SheetPrepared> Prepared,
    IReadOnlyList<string> Notes,
    IReadOnlyList<SpareUse> SpareUses,
    IReadOnlyList<RequisitionRow> Requisition,
    decimal TotalCost,
    decimal TotalBuyCost)
{
    public static PlanSheet Empty { get; } = new([], [], [], [], [], 0m, 0m);
}

/// <summary>
/// One mix to make, named as RMS's Mixing Sheet names it. A product's own add-ins make a mix of their own, so a
/// sub-assembly can come more than once, under different names ("Sweet Dough + Ube Flavour").
/// </summary>
/// <param name="Role">Its section's role in RMS (Dough, Filling, …).</param>
/// <param name="For">The products it's for and the pieces each takes ("Ube Roll 40 pcs").</param>
/// <param name="Batches">Whole batches, or half ones when the plan allows them.</param>
/// <param name="BatchWeight">What a batch weighs: its lines and add-ins.</param>
/// <param name="Spare">The pieces the batches make on top of what's planned: "30 pcs", or "Ube Roll 30 pcs or Cheese Roll 25 pcs"; blank with none.</param>
/// <param name="LinesPerBatch">The sub-assembly's lines, then the add-ins, grams per batch.</param>
/// <param name="ProductIds">The products it's for, by RMS's id: what a Batch Sheet serves.</param>
public sealed record SheetMix(
    int SubAssemblyId,
    string Name,
    string Role,
    string For,
    decimal Batches,
    decimal BatchWeight,
    string Spare,
    IReadOnlyList<SheetLine> LinesPerBatch,
    IReadOnlyList<int>? ProductIds = null);

/// <summary>A made ingredient the mixes take, and what to make the grams they need from.</summary>
/// <param name="SubAssemblyId">The RMS sub-assembly it's made from; null when the copy doesn't say.</param>
/// <param name="Lines">Its BOM, scaled to <paramref name="Grams"/>: grams in all, not per batch.</param>
public sealed record SheetPrepared(int IngredientId, int? SubAssemblyId, string Name, decimal Grams, IReadOnlyList<SheetLine> Lines);

public sealed record SheetLine(int IngredientId, string Ingredient, decimal Grams);

/// <summary>Units of a product the plan can take from its mixes' spare with no more mixing, and the button's text, "30 Ube Roll".</summary>
public sealed record SpareUse(int ProductId, int Units, string Text);

/// <summary>
/// A row of the purchase requisition: a purchased material's total, in its base unit, the purchase units to purchase for it,
/// and what the total costs (RMS's PurchaseRequisitionRow).
/// </summary>
/// <param name="Type">Ingredient or Packaging.</param>
/// <param name="Needed">In the material's base unit: grams of an ingredient, pieces or metres of packaging.</param>
/// <param name="Buy">Whole purchase units to purchase; null for a material with no price, so no purchase unit.</param>
/// <param name="BuyUnit">What it's purchased in, "sack"; null with no price.</param>
/// <param name="Cost">What the amount needed costs at the material's buffered cost; null with no cost.</param>
/// <param name="BuyCost">What the whole purchase units cost at the price of the brand they're purchased as; null with no price.</param>
public sealed record RequisitionRow(int MaterialId, string Name, string Type, decimal Needed, string Unit, decimal? Buy, string? BuyUnit, decimal? Cost, decimal? BuyCost);

/// <summary>
/// What a plan sells for and earns (RMS, 2026-10-24): each line's sales and profit, at its product's Current Price or, with
/// none, the selling price its costing works out, and the plan's totals.
/// </summary>
/// <param name="Lines">Each line's, in the plan's order; null for a line with no units or no costing in the copy.</param>
/// <param name="MarginPercent">The profit as a percentage of the sales before VAT; 0 with no sales.</param>
/// <param name="Note">Which products have no Current Price, so are counted at their worked-out price; null when all have one.</param>
public sealed record PlanMoney(IReadOnlyList<PlanSales?> Lines, decimal Sales, decimal Profit, decimal MarginPercent, string? Note)
{
    public static PlanMoney Empty { get; } = new([], 0m, 0m, 0m, null);
}
