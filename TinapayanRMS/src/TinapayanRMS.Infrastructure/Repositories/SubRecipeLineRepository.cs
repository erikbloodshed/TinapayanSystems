using Dapper;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Queries;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class SubRecipeLineRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : ISubRecipeLineRepository
{
    public async Task<IReadOnlyList<SubRecipeLine>> GetForSubRecipesAsync(IReadOnlyCollection<int> subRecipeIds, CancellationToken cancellationToken)
    {
        if (subRecipeIds.Count == 0)
        {
            return [];
        }

        return await dbContextFactory.ReadAsync<IReadOnlyList<SubRecipeLine>>(
            async dbContext => (await dbContext.Connection().QueryAsync<SubRecipeLine, RawMaterial, SubRecipeLine>(
                dbContext.Command(
                    $"""
                    SELECT {Columns.Of<SubRecipeLine>("l")}, {Columns.Of<RawMaterial>("i")}
                    FROM sub_recipe_lines l
                    JOIN raw_materials i ON i.id = l.ingredient_id
                    WHERE l.sub_recipe_id IN ({DapperReads.IdsTable})
                    ORDER BY l.sort_order, l.id
                    """,
                    new { ids = DapperReads.IdList(subRecipeIds) },
                    cancellationToken),
                (line, ingredient) =>
                {
                    line.Ingredient = ingredient;
                    return line;
                },
                splitOn: "Id")).AsList(),
            cancellationToken);
    }

    /// <summary>
    /// Replaces the sub-recipe's whole line set on the caller's context (edited together) and saves. Lines are in grams,
    /// and every one must be an ingredient
    /// (RawMaterialRules.EnsureUsableInRecipes). Nothing is deleted until every line passes. Every line write goes
    /// through here, so here is where the made ingredients made from it are cascaded, in the caller's transaction,
    /// after a check that no line closes a loop through one of them.
    /// </summary>
    /// <param name="subRecipe">The sub-recipe, tracked by <paramref name="dbContext"/> and saved already (it has its id).</param>
    internal static async Task SetLinesAsync(
        TinapayanRMSDbContext dbContext,
        SubRecipe subRecipe,
        IReadOnlyList<RecipeLine> lines,
        CancellationToken cancellationToken)
    {
        SubRecipeRules.EnsureValidLines(lines);

        var ingredientIds = lines.Select(l => l.IngredientId).ToList();
        await LineChecks.UsableIngredientNamesAsync(dbContext, ingredientIds, cancellationToken);

        await dbContext.SubRecipeLines
            .Where(l => l.SubRecipeId == subRecipe.Id)
            .ExecuteDeleteAsync(cancellationToken);

        dbContext.SubRecipeLines.AddRange(lines.Select((l, index) => new SubRecipeLine
        {
            SubRecipeId = subRecipe.Id,
            IngredientId = l.IngredientId,
            Grams = l.Grams,
            IsFormulaBase = l.IsFormulaBase,
            AuthoredBakersPercent = l.AuthoredBakersPercent,
            SortOrder = index,
            KitId = l.KitId,
        }));

        // Its lines are part of it, wherever they're written from (a product's Save relining one it links): saved now, so a
        // Sub-Recipes form opened before refuses to save over them (SavedVersionRules).
        subRecipe.UpdatedAt = dbContext.LocalNow();

        await dbContext.SaveChangesAsync(cancellationToken);

        // A made ingredient made from it has these lines in its BOM (IngredientBoms), so each is checked for a loop through
        // them, against one read of the graph however many there are, then repriced, which reaches every made ingredient
        // using it in turn.
        var madeFromIt = await dbContext.RawMaterials
            .Where(m => m.SubRecipeId == subRecipe.Id)
            .Select(m => new { m.Id, m.Name })
            .ToListAsync(cancellationToken);
        if (madeFromIt.Count > 0)
        {
            var graph = await IngredientDependencies.LoadAsync(dbContext, cancellationToken);
            foreach (var made in madeFromIt)
            {
                IngredientBomRules.EnsureNotInOwnRecipe(made.Id, made.Name, subRecipe.Name, ingredientIds);
                graph.EnsureNoCycle(made.Id, graph.DependenciesOf(made.Id));
            }
        }

        await IngredientCostPropagator.RecomputeAndPropagateAsync(dbContext, [.. madeFromIt.Select(m => m.Id)], cancellationToken);
    }
}
