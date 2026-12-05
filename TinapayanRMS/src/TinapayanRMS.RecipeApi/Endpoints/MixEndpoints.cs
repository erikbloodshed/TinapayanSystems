using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.RecipeApi.Contracts;

namespace TinapayanRMS.RecipeApi.Endpoints;

/// <summary>The mixes, the sub-recipes with ingredients, and what goes into a batch of one.</summary>
public static class MixEndpoints
{
    public static void Map(RouteGroupBuilder api)
    {
        // What products can link or copy: every sub-recipe with lines, a product's own ones included, never a packaging set.
        api.MapGet("/mixes", async (ISubRecipeRepository subRecipes, ISubRecipeLineRepository lines, CancellationToken cancellationToken) =>
            (await DetailsAsync(subRecipes, lines, cancellationToken)).Select(d => d.Mix).ToList());

        // Every mix with its lines at once: what TinapayanBMS's sync copies, in a few queries rather than a
        // call per mix.
        api.MapGet("/mixes/details", (ISubRecipeRepository subRecipes, ISubRecipeLineRepository lines, CancellationToken cancellationToken) =>
            DetailsAsync(subRecipes, lines, cancellationToken));

        api.MapGet("/mixes/{id:int}",async (int id, ISubRecipeRepository subRecipes, ISubRecipeLineRepository lines, CancellationToken cancellationToken) =>
        {
            var mix = (await subRecipes.GetByIdsAsync([id], cancellationToken)).SingleOrDefault();
            if (mix?.Role is null or { IsPackaging: true })
            {
                return Results.NotFound(new ApiError($"No mix has id {id}."));
            }

            return Results.Ok(DetailOf(mix, await lines.GetForSubRecipesAsync([id], cancellationToken)));
        });
    }

    private static async Task<List<MixDetail>> DetailsAsync(
        ISubRecipeRepository subRecipes, ISubRecipeLineRepository lines, CancellationToken cancellationToken)
    {
        var mixes = await subRecipes.GetLinkableAsync(cancellationToken);
        var linesOf = (await lines.GetForSubRecipesAsync([.. mixes.Select(m => m.Id)], cancellationToken)).ToLookup(l => l.SubRecipeId);
        return [.. mixes.Select(mix => DetailOf(mix, [.. linesOf[mix.Id]]))];
    }

    /// <summary>A mix with its lines in the recipe's order, grams per batch; what a batch weighs is what they weigh.</summary>
    private static MixDetail DetailOf(SubRecipe mix, IReadOnlyCollection<SubRecipeLine> lines) => new(
        new MixInfo(mix.Id, mix.Name, mix.RoleId, mix.Role?.Name ?? string.Empty, mix.Role?.SortOrder ?? 0, lines.Sum(l => l.Grams), mix.OwnerProduct?.Name),
        [
            .. lines
                .OrderBy(l => l.SortOrder)
                .ThenBy(l => l.Id)
                .Select(l => new MixLine(l.IngredientId, l.Ingredient?.Name ?? string.Empty, l.Grams, l.IsFormulaBase, l.KitId)),
        ]);
}
