using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Repositories;

/// <summary>
/// Writes a linked usage's add-ins. There's no read side here: they're loaded with the product's usages
/// (<see cref="ProductSubRecipeUsageRepository.GetLinesForProductAsync"/>), as a usage's own detail.
/// </summary>
public static class UsageAddInLineRepository
{
    /// <summary>
    /// Replaces a linked usage's add-in lines on the caller's context, which should hold a transaction.
    /// Lines are in grams, every one must be an ingredient, and none may be one the linked recipe already
    /// has (<see cref="ProductRules.EnsureValidAddIns"/>). Nothing is deleted until every line passes.
    /// <para>
    /// An add-in is this product's own, never the sub-recipe's: the sub-recipe's lines stay as they are,
    /// and a usage's effective batch, its lines and its add-ins, is worked out on read
    /// (ProductRules.CalculateEffectiveBatch).
    /// </para>
    /// </summary>
    /// <param name="usage">The usage, tracked by <paramref name="dbContext"/> and saved already (it has its id).</param>
    internal static async Task SetLinesAsync(
        TinapayanRMSDbContext dbContext,
        ProductSubRecipeUsage usage,
        string subRecipeName,
        IReadOnlyList<AddInLine> lines,
        CancellationToken cancellationToken)
    {
        var names = await LineChecks.UsableIngredientNamesAsync(dbContext, [.. lines.Select(l => l.IngredientId)], cancellationToken);

        var baseIngredientIds = await dbContext.SubRecipeLines
            .Where(l => l.SubRecipeId == usage.SubRecipeId)
            .Select(l => l.IngredientId)
            .ToListAsync(cancellationToken);

        ProductRules.EnsureValidAddIns(
            [.. lines.Select(l => (l.IngredientId, l.Grams, names[l.IngredientId]))],
            subRecipeName,
            baseIngredientIds);

        await dbContext.UsageAddInLines
            .Where(l => l.UsageId == usage.Id)
            .ExecuteDeleteAsync(cancellationToken);

        dbContext.UsageAddInLines.AddRange(lines.Select((l, index) => new UsageAddInLine
        {
            UsageId = usage.Id,
            IngredientId = l.IngredientId,
            Grams = l.Grams,
            SortOrder = index,
            KitId = l.KitId,
        }));

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
