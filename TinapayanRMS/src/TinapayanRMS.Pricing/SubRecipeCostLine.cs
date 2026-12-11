namespace TinapayanRMS.Pricing;

/// <summary>
/// One sub-recipe's part of the Costing Summary's Sub-recipes row: what it costs in one sellable unit,
/// and its share of the selling price.
/// </summary>
/// <param name="Name">What the recipe calls it: its tab's header (ProductUsageEdit.SectionName), e.g. "Filling: Ube".</param>
public sealed record SubRecipeCostLine(string Name, decimal Cost, decimal Share);
