namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// What making and running cost beside the materials, each as a percentage of a product's ingredient (sub-recipe) cost
/// (CostingRules.CalculateCostFromSubRecipePercent): labor, overhead and administrative, without the markup, which is what
/// the business chooses to earn rather than a cost.
/// </summary>
public readonly record struct OperatingCostPercents(decimal Labor, decimal Overhead, decimal Administrative);
