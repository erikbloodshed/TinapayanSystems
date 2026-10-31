using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.ApplicationCore.Rms;

/// <summary>
/// Copies TinapayanRMS's recipes into this database through its Recipe API (2026-10-31): the categories, ingredients and
/// BOMs, every raw material with what it's bought in, every mix with its lines, and the products with their recipes,
/// packaging, prices and costs. Everything is read before anything is saved, so RMS failing part way leaves the last copy
/// whole. A class rather than static *Rules, as GroupResolver is, since it holds what it reads through.
/// </summary>
public sealed class RmsSync(IRmsRecipeSource rms, IRecipeCopyRepository copy, TimeProvider clock)
{
    public async Task<RecipeSync> SyncAsync(CancellationToken cancellationToken)
    {
        var categories = await rms.GetCategoriesAsync(cancellationToken);
        var ingredients = await rms.GetIngredientsAsync(cancellationToken);
        var boms = await rms.GetBomsAsync(cancellationToken);
        var materials = await rms.GetMaterialsAsync(cancellationToken);
        var mixes = await rms.GetMixDetailsAsync(cancellationToken);
        var products = await rms.GetProductsAsync(cancellationToken);
        var recipes = await rms.GetProductRecipesAsync(cancellationToken);

        return await copy.ReplaceAsync(
            new RmsRecipeCopy(categories, ingredients, boms, materials, mixes, products, recipes), clock.GetLocalNow().DateTime, cancellationToken);
    }
}
