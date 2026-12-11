using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.UseCases.QuickFind;

/// <summary>What Find (Ctrl+K) reads: every record it can open, by name.</summary>
public interface IQuickFindQueries
{
    /// <summary>
    /// Every raw material, standalone sub-recipe (a product's own is opened with its product) and product, read side by
    /// side, off the calling thread.
    /// </summary>
    Task<FindableRecords> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>The records Find can open, with the category, or a sub-recipe's role, each is listed with.</summary>
public sealed record FindableRecords(IReadOnlyList<RawMaterial> RawMaterials, IReadOnlyList<SubRecipe> SubRecipes, IReadOnlyList<Product> Products);

/// <inheritdoc cref="IQuickFindQueries"/>
public sealed class QuickFindQueries(
    IRawMaterialRepository rawMaterialRepository, ISubRecipeRepository subRecipeRepository, IProductRepository productRepository) : IQuickFindQueries
{
    public async Task<FindableRecords> ReadAsync(CancellationToken cancellationToken)
    {
        // Together, off the calling thread: three lists of names, none worked out from another, so they needn't be one moment.
        var rawMaterialsRead = Task.Run(() => rawMaterialRepository.GetAllAsync(cancellationToken), cancellationToken);
        var subRecipesRead = Task.Run(() => subRecipeRepository.GetStandaloneAsync(cancellationToken), cancellationToken);
        var productsRead = Task.Run(() => productRepository.GetAllAsync(cancellationToken), cancellationToken);
        await Task.WhenAll(rawMaterialsRead, subRecipesRead, productsRead);
        return new FindableRecords(await rawMaterialsRead, await subRecipesRead, await productsRead);
    }
}
