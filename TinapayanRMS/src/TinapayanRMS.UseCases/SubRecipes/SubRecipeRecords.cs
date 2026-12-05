using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.UseCases.SubRecipes;

/// <summary>
/// What the Sub-Recipes screen reads to show its list and fill its forms' pickers, read together: the roles, every raw
/// material, the standalone sub-recipes, the products linking each, the made ingredients made from each, the Units of
/// Measure and the kits.
/// </summary>
public sealed record SubRecipesCatalog(
    IReadOnlyList<SubRecipeRole> Roles,
    IReadOnlyList<RawMaterial> RawMaterials,
    IReadOnlyList<SubRecipe> SubRecipes,
    IReadOnlyDictionary<int, IReadOnlyList<LinkingProduct>> LinkedBy,
    IReadOnlyDictionary<int, IReadOnlyList<MadeIngredientUse>> MadeFrom)
{
    /// <summary>The shop's Units of Measure, whose standard units a packaging set's line can be typed in (PricedPackagingLine.UnitChoices).</summary>
    public IReadOnlyList<UnitOfMeasure> UnitsOfMeasure { get; init; } = [];

    /// <summary>The kits, in their order, which a recipe line's Kit column offers.</summary>
    public IReadOnlyList<Kit> Kits { get; init; } = [];
}

/// <summary>A sub-recipe's lines as saved: a recipe's ingredient lines, or a packaging set's lines, the other one empty.</summary>
public sealed record SubRecipeContent(IReadOnlyList<SubRecipeLine> Lines, IReadOnlyList<SubRecipePackagingLine> PackagingLines);

/// <summary>One of a recipe's lines as a Save writes it: the ingredient as the screen priced it, and how much goes in.</summary>
/// <param name="AuthoredBakersPercent">The percentage typed for the line, or null when its grams were.</param>
/// <param name="KitId">The kit it's weighed out into, null for the batch's own.</param>
public sealed record IngredientLineDraft(RawMaterial Ingredient, decimal Grams, bool IsFormulaBase, decimal? AuthoredBakersPercent, int? KitId = null);

/// <summary>One of a packaging set's lines as a Save writes it: how much of the material one set takes.</summary>
/// <param name="UnitOfMeasureId">A standard unit of the material's base unit's kind (StandardUnitRules), or null for its base unit.</param>
public sealed record PackagingLineDraft(int PackagingMaterialId, int? UnitOfMeasureId, decimal QtyPerSet);

/// <summary>
/// What a Sub-Recipes form's Save writes: the sub-recipe (0 for a new one), its name and role, and its lines, a
/// recipe's or a packaging set's as its role says, with when it had last been saved as the form took it, which a save made
/// since by another PC refuses it over (SavedVersionRules).
/// </summary>
public sealed record SubRecipeSaveRequest(
    int Id,
    string Name,
    int RoleId,
    bool IsPackagingSet,
    DateTime? SavedVersion,
    IReadOnlyList<IngredientLineDraft> Lines,
    IReadOnlyList<PackagingLineDraft> PackagingLines);

/// <summary>A product whose base cost a sub-recipe's new lines move, for one sellable unit.</summary>
public sealed record RecipeImpact(string ProductName, decimal BaseCostBefore, decimal BaseCostAfter)
{
    public decimal Change => BaseCostAfter - BaseCostBefore;
}
