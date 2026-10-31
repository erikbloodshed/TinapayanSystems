namespace TinapayanPreweigh.ApplicationCore.Rms;

/// <summary>
/// The recipes, read from TinapayanRMS's Recipe API at the address Settings gives (RmsSettings): what RmsSync copies into
/// this database, which the screens read. Each call reads the settings again, so a new address takes effect at once.
/// A call that can't reach it throws RmsUnavailableException; one RMS refuses throws a BusinessRuleException with RMS's
/// own message.
/// </summary>
public interface IRmsRecipeSource
{
    Task<RmsStatus> GetStatusAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RmsIngredient>> GetIngredientsAsync(CancellationToken cancellationToken);

    /// <summary>Every made ingredient's BOM lines, each BOM in its order.</summary>
    Task<IReadOnlyList<RmsBomLine>> GetBomsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RmsCategory>> GetCategoriesAsync(CancellationToken cancellationToken);

    /// <summary>Every raw material, packaging included, with its unit, buffered cost and what it's bought in.</summary>
    Task<IReadOnlyList<RmsMaterial>> GetMaterialsAsync(CancellationToken cancellationToken);

    /// <summary>Every mix with its lines, in one call.</summary>
    Task<IReadOnlyList<RmsMixDetail>> GetMixDetailsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<RmsProduct>> GetProductsAsync(CancellationToken cancellationToken);

    /// <summary>Every product's recipe, packaging, price and cost.</summary>
    Task<IReadOnlyList<RmsProductRecipe>> GetProductRecipesAsync(CancellationToken cancellationToken);
}
