using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>Reads sub-recipe lines. They're written with their owner product, by IProductRepository.SaveAsync.</summary>
public interface ISubRecipeLineRepository
{
    /// <summary>
    /// The lines of every sub-recipe in <paramref name="subRecipeIds"/>, each with its Ingredient, in
    /// one query: a product's recipe shows the lines of all its sub-recipes.
    /// </summary>
    Task<IReadOnlyList<SubRecipeLine>> GetForSubRecipesAsync(IReadOnlyCollection<int> subRecipeIds, CancellationToken cancellationToken);
}
