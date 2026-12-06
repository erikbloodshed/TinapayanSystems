using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.UseCases.Batches;

/// <summary>What Batches' Saved tab reads: the saved batches, the recipes a batch can be saved of with what uses each, and the kits.</summary>
public interface IProductionBatchQueries
{
    /// <summary>
    /// The saved batches by name, each with its recipe's lines and its members; every recipe a product in use or a made
    /// ingredient uses, with those uses and the saved batch holding each; and the kits. As of one moment, off the calling
    /// thread. Nothing is priced.
    /// </summary>
    Task<ProductionBatchesRead> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>
/// The saved batches, the recipes a batch can be saved of (by role, then name), every use of a recipe (for a batch's
/// layout, ProductionBatchRules.LayOut), and the kits in their order.
/// </summary>
public sealed record ProductionBatchesRead(
    IReadOnlyList<SavedBatch> Batches,
    IReadOnlyList<BatchRecipe> Recipes,
    IReadOnlyList<BatchUse> Uses,
    IReadOnlyList<Kit> Kits)
{
    /// <summary><paramref name="batch"/> laid out for <paramref name="count"/> batches, from what was read with it.</summary>
    public ProductionBatchLayout LayOut(SavedBatch batch, decimal count) =>
        ProductionBatchRules.LayOut(batch.Recipe, batch.Multiplier, batch.Members, Uses, Kits, count);
}

/// <summary>A saved batch as read: its recipe with its lines, and its members, named.</summary>
/// <param name="UpdatedAt">When it was last saved: what its Save is checked against.</param>
public sealed record SavedBatch(int Id, string Name, BatchSource Recipe, decimal Multiplier, DateTime? UpdatedAt, IReadOnlyList<BatchMember> Members);

/// <summary>A recipe a batch can be saved of, and each use of it, which can be one of its members.</summary>
public sealed record BatchRecipe(BatchSource Recipe, IReadOnlyList<RecipeUse> Uses);

/// <summary>
/// A use of a recipe as a batch's member: the product or made ingredient, named, and the saved batch it's in, if one is
/// (a use is in one at most).
/// </summary>
public sealed record RecipeUse(BatchMember Member, int? HeldById, string? HeldByName);

/// <inheritdoc cref="IProductionBatchQueries"/>
public sealed class ProductionBatchQueries(
    IUnitOfWork unitOfWork,
    BatchReader reader,
    IProductionBatchRepository batchRepository,
    IProductRepository productRepository) : IProductionBatchQueries
{
    /// <summary>What a member whose product or made ingredient can't be found is called.</summary>
    public static string MissingName(RecordRef owner) =>
        owner.Kind == RecordKind.Products ? $"Product {owner.Id}" : $"Ingredient {owner.Id}";

    public Task<ProductionBatchesRead> ReadAsync(CancellationToken cancellationToken) => Task.Run(
        () => unitOfWork.ReadSnapshotAsync(() => ReadInOneSnapshotAsync(cancellationToken), cancellationToken),
        cancellationToken);

    private async Task<ProductionBatchesRead> ReadInOneSnapshotAsync(CancellationToken cancellationToken)
    {
        var batches = await batchRepository.GetAllAsync(cancellationToken);
        var parts = await reader.ReadAsync([.. batches.Select(b => b.SubRecipeId).Distinct()], cancellationToken);

        // A product in the Deleted folder is read only when a batch still names one: its name, " (deleted)".
        Dictionary<int, string> productNames = new(parts.ProductNames);
        if (batches.SelectMany(b => b.Members).Any(m => m.ProductId is { } id && !productNames.ContainsKey(id)))
        {
            foreach (var deleted in await productRepository.GetDeletedAsync(cancellationToken))
            {
                productNames.TryAdd(deleted.Id, $"{deleted.Name} (deleted)");
            }
        }

        BatchMember MemberOf(RecordRef owner) => new(
            owner,
            (owner.Kind == RecordKind.Products ? productNames : parts.MadeIngredientNames).GetValueOrDefault(owner.Id) ?? MissingName(owner));

        var sources = parts.Sources.ToDictionary(s => s.SubRecipeId);
        List<SavedBatch> saved =
        [
            .. batches.Select(b => new SavedBatch(
                b.Id,
                b.Name,
                sources.GetValueOrDefault(b.SubRecipeId) ?? new BatchSource(b.SubRecipeId, $"Sub-recipe {b.SubRecipeId}", string.Empty, 0, []),
                b.Multiplier,
                b.UpdatedAt,
                [.. b.Members.Select(m => MemberOf(OwnerOf(m)))])),
        ];

        // Which saved batch holds each use: by its recipe and what it is.
        var heldBy = batches
            .SelectMany(b => b.Members.Select(m => (Key: (b.SubRecipeId, OwnerOf(m)), Batch: b)))
            .ToDictionary(p => p.Key, p => p.Batch);
        List<BatchRecipe> recipes =
        [
            .. parts.Uses
                .Where(u => u.Owner is not null && sources.ContainsKey(u.SubRecipeId))
                .GroupBy(u => u.SubRecipeId)
                .Select(g => new BatchRecipe(
                    sources[g.Key],
                    [
                        .. g.Select(u => heldBy.GetValueOrDefault((g.Key, u.Owner!)) is { } batch
                                ? new RecipeUse(MemberOf(u.Owner!), batch.Id, batch.Name)
                                : new RecipeUse(MemberOf(u.Owner!), null, null))
                            .OrderBy(u => u.Member.Name, StringComparer.CurrentCultureIgnoreCase),
                    ]))
                .OrderBy(r => r.Recipe.RoleSortOrder)
                .ThenBy(r => r.Recipe.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(r => r.Recipe.SubRecipeId),
        ];

        return new ProductionBatchesRead(saved, recipes, parts.Uses, parts.Kits);
    }

    private static RecordRef OwnerOf(ProductionBatchMember member) =>
        member.ProductId is { } productId ? new RecordRef(RecordKind.Products, productId) : new RecordRef(RecordKind.RawMaterials, member.MadeIngredientId!.Value);
}
