namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>
/// A product that uses a standalone sub-recipe (<see cref="ISubRecipeRepository.GetStandaloneLinkedByAsync"/>) or a raw
/// material (<see cref="IRawMaterialRepository.GetDependentsAsync"/>): its id, so a screen can open it, its name, to show, and
/// its category's name (null when uncategorized) and whether it's a composite, which pick the tile's icon.
/// </summary>
public sealed record LinkingProduct(int Id, string Name, string? CategoryName, bool IsComposite = false)
{
    /// <summary>
    /// What the material makes up of the product's material cost, "38% of materials" (Raw Materials' Dependents);
    /// null where it isn't worked out, as on Sub-Recipes' tiles.
    /// </summary>
    public string? CostShareText { get; init; }
}
