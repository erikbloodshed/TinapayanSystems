using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Queries;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class ProductionBatchRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : IProductionBatchRepository
{
    public Task<IReadOnlyList<ProductionBatch>> GetAllAsync(CancellationToken cancellationToken) =>
        dbContextFactory.ReadAsync<IReadOnlyList<ProductionBatch>>(
            async dbContext =>
            {
                var batches = await dbContext.QueryAsync<ProductionBatch>(
                    $"SELECT {Columns.Of<ProductionBatch>("b")} FROM production_batches b ORDER BY b.name, b.id", null, cancellationToken);
                var members = (await dbContext.QueryAsync<ProductionBatchMember>(
                        $"SELECT {Columns.Of<ProductionBatchMember>("m")} FROM production_batch_members m ORDER BY m.sort_order, m.id", null, cancellationToken))
                    .ToLookup(m => m.ProductionBatchId);
                foreach (var batch in batches)
                {
                    batch.Members = [.. members[batch.Id]];
                }

                return batches;
            },
            cancellationToken);

    public async Task SaveAsync(ProductionBatch batch, DateTime? openedSavedAt, CancellationToken cancellationToken)
    {
        ProductionBatchRules.EnsureValid(batch.Name, batch.Multiplier, batch.Members);
        var name = batch.Name.Trim();

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        // One turn for the checks and the writes, so no save lands between them.
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var subRecipe = await dbContext.SubRecipes
            .Where(s => s.Id == batch.SubRecipeId)
            .Select(s => new { s.Name, s.Role!.IsPackaging })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new BusinessRuleException("That recipe was deleted. Pick another.");
        if (subRecipe.IsPackaging)
        {
            throw new BusinessRuleException(ProductionBatchRules.PackagingSetText(subRecipe.Name));
        }

        ProductionBatch? stored = null;
        if (batch.Id != 0)
        {
            // Deleted since it was opened: saved over by another, as far as this Save can tell.
            stored = await dbContext.ProductionBatches.FirstOrDefaultAsync(b => b.Id == batch.Id, cancellationToken)
                ?? throw new SavedSinceException(SavedVersionRules.SavedSinceText(name));
            SavedVersionRules.EnsureNotSavedSince(stored.Name, stored.UpdatedAt, openedSavedAt);
            if (stored.SubRecipeId != batch.SubRecipeId)
            {
                throw new BusinessRuleException(ProductionBatchRules.SubRecipeFixedText(stored.Name));
            }
        }

        // The name's column ignores case, so "morning dough" is "Morning Dough".
        if (await dbContext.ProductionBatches.AnyAsync(b => b.Name == name && b.Id != batch.Id, cancellationToken))
        {
            throw new BusinessRuleException(ProductionBatchRules.NameTakenText(name));
        }

        var memberNames = await EnsureMembersUseItAsync(dbContext, batch, subRecipe.Name, cancellationToken);
        await EnsureNoneHeldElsewhereAsync(dbContext, batch, memberNames, cancellationToken);

        if (stored is null)
        {
            stored = new ProductionBatch { SubRecipeId = batch.SubRecipeId };
            dbContext.ProductionBatches.Add(stored);
        }
        else
        {
            await dbContext.ProductionBatchMembers.Where(m => m.ProductionBatchId == stored.Id).ExecuteDeleteAsync(cancellationToken);
        }

        stored.Name = name;
        stored.Multiplier = batch.Multiplier;
        stored.UpdatedAt = dbContext.LocalNow();
        stored.Members =
        [
            .. batch.Members.Select((m, i) => new ProductionBatchMember
            {
                SubRecipeId = batch.SubRecipeId,
                ProductId = m.ProductId,
                MadeIngredientId = m.MadeIngredientId,
                SortOrder = i,
            }),
        ];

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        batch.Id = stored.Id;
        batch.UpdatedAt = stored.UpdatedAt;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.ProductionBatches.Where(b => b.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>
    /// Refuses a member that doesn't use the batch's sub-recipe as saved now: a product deleted, or whose recipe doesn't
    /// have it; a made ingredient made from another. Returns each member's name, by its product's or ingredient's id.
    /// </summary>
    private static async Task<Dictionary<(int? ProductId, int? MadeIngredientId), string>> EnsureMembersUseItAsync(
        TinapayanRMSDbContext dbContext, ProductionBatch batch, string subRecipeName, CancellationToken cancellationToken)
    {
        List<int> productIds = [.. batch.Members.Where(m => m.ProductId is not null).Select(m => m.ProductId!.Value)];
        List<int> madeIds = [.. batch.Members.Where(m => m.MadeIngredientId is not null).Select(m => m.MadeIngredientId!.Value)];
        var products = await dbContext.Products
            .Where(p => productIds.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.DeletedAt })
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        HashSet<int> usingIt =
        [
            .. await dbContext.ProductSubRecipeUsages
                .Where(u => u.SubRecipeId == batch.SubRecipeId && productIds.Contains(u.ProductId))
                .Select(u => u.ProductId)
                .ToListAsync(cancellationToken),
        ];
        var made = await dbContext.RawMaterials
            .Where(m => madeIds.Contains(m.Id))
            .Select(m => new { m.Id, m.Name, m.SubRecipeId })
            .ToDictionaryAsync(m => m.Id, cancellationToken);

        Dictionary<(int?, int?), string> names = [];
        foreach (var member in batch.Members)
        {
            if (member.ProductId is { } productId)
            {
                var product = products.GetValueOrDefault(productId);
                var name = product?.Name ?? $"Product {productId}";
                if (product is null || product.DeletedAt is not null || !usingIt.Contains(productId))
                {
                    throw new BusinessRuleException(ProductionBatchRules.NotUsedByText(name, subRecipeName));
                }

                names[(productId, null)] = name;
            }
            else if (member.MadeIngredientId is { } madeId)
            {
                var ingredient = made.GetValueOrDefault(madeId);
                var name = ingredient?.Name ?? $"Ingredient {madeId}";
                if (ingredient is null || ingredient.SubRecipeId != batch.SubRecipeId)
                {
                    throw new BusinessRuleException(ProductionBatchRules.NotUsedByText(name, subRecipeName));
                }

                names[(null, madeId)] = name;
            }
        }

        return names;
    }

    /// <summary>Refuses a member already in another saved batch of the sub-recipe, naming that batch, before the unique index would.</summary>
    private static async Task EnsureNoneHeldElsewhereAsync(
        TinapayanRMSDbContext dbContext,
        ProductionBatch batch,
        Dictionary<(int? ProductId, int? MadeIngredientId), string> memberNames,
        CancellationToken cancellationToken)
    {
        List<int> productIds = [.. memberNames.Keys.Where(k => k.ProductId is not null).Select(k => k.ProductId!.Value)];
        List<int> madeIds = [.. memberNames.Keys.Where(k => k.MadeIngredientId is not null).Select(k => k.MadeIngredientId!.Value)];
        var held = await dbContext.ProductionBatchMembers
            .Where(m => m.SubRecipeId == batch.SubRecipeId && m.ProductionBatchId != batch.Id)
            .Where(m => (m.ProductId != null && productIds.Contains(m.ProductId.Value))
                || (m.MadeIngredientId != null && madeIds.Contains(m.MadeIngredientId.Value)))
            .OrderBy(m => m.ProductionBatch!.Name)
            .Select(m => new { m.ProductId, m.MadeIngredientId, BatchName = m.ProductionBatch!.Name })
            .FirstOrDefaultAsync(cancellationToken);
        if (held is not null)
        {
            throw new BusinessRuleException(ProductionBatchRules.HeldElsewhereText(memberNames[(held.ProductId, held.MadeIngredientId)], held.BatchName));
        }
    }
}
