using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.UseCases.SubRecipes;

/// <summary>What the Sub-Recipes screen reads.</summary>
public interface ISubRecipeQueries
{
    /// <summary>The roles, the raw materials, the standalone sub-recipes, and what links and is made from each, read side by side.</summary>
    Task<SubRecipesCatalog> ReadCatalogAsync(CancellationToken cancellationToken);

    /// <summary>A sub-recipe's lines as saved: a packaging set's lines, or a recipe's ingredient lines.</summary>
    Task<SubRecipeContent> ReadContentAsync(int subRecipeId, bool isPackagingSet, CancellationToken cancellationToken);

    /// <summary>The Made categories a made ingredient can be filed in (Make In-House Ingredient).</summary>
    Task<IReadOnlyList<RawMaterialCategory>> ReadMadeCategoriesAsync(CancellationToken cancellationToken);
}
