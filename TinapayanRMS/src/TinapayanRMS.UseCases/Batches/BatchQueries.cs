using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.UseCases.Batches;

/// <summary>What the Batches screen reads: every batch the products in use and the made ingredients make, and the kits.</summary>
public interface IBatchQueries
{
    /// <summary>
    /// The batches (BatchRules.Group) of every product in use, a composite's own sections included (not the products it
    /// holds, whose batches are their own), and of every made ingredient made from a sub-recipe, with its add-ins; and the kits, in their order. As of one moment, off
    /// the calling thread. Nothing is priced.
    /// </summary>
    Task<BatchesRead> ReadAsync(CancellationToken cancellationToken);
}

/// <summary>The batches, in the order a list shows them, and the kits in theirs.</summary>
public sealed record BatchesRead(IReadOnlyList<Batch> Batches, IReadOnlyList<Kit> Kits);

/// <inheritdoc cref="IBatchQueries"/>
public sealed class BatchQueries(
    IUnitOfWork unitOfWork,
    IProductRepository productRepository,
    IProductSubRecipeUsageRepository usageRepository,
    ISubRecipeRepository subRecipeRepository,
    ISubRecipeLineRepository lineRepository,
    IRawMaterialRepository rawMaterialRepository,
    IIngredientBomLineRepository bomLineRepository,
    IKitRepository kitRepository) : IBatchQueries
{
    /// <summary>How a made ingredient is named among what uses a batch.</summary>
    public const string MadeIngredientSuffix = " (in-house ingredient)";

    public Task<BatchesRead> ReadAsync(CancellationToken cancellationToken) => Task.Run(
        () => unitOfWork.ReadSnapshotAsync(() => ReadInOneSnapshotAsync(cancellationToken), cancellationToken),
        cancellationToken);

    private async Task<BatchesRead> ReadInOneSnapshotAsync(CancellationToken cancellationToken)
    {
        var products = await productRepository.GetAllAsync(cancellationToken);
        List<int> productIds = [.. products.Select(p => p.Id)];
        var usages = await usageRepository.GetForProductsAsync(productIds, cancellationToken);
        var usageLines = await usageRepository.GetLinesForProductsAsync(productIds, cancellationToken);
        var materials = (await rawMaterialRepository.GetAllAsync(cancellationToken)).ToDictionary(m => m.Id);
        var madeIngredients = materials.Values.Where(m => m.Source == RawMaterialSource.Made && m.SubRecipeId is not null).ToList();
        var bomAddIns = (await bomLineRepository.GetAllAsync(cancellationToken)).Where(l => l.IsAddIn).ToLookup(l => l.IngredientId);

        List<int> subRecipeIds = [.. usages.Select(u => u.SubRecipeId).Concat(madeIngredients.Select(m => m.SubRecipeId!.Value)).Distinct()];
        var subRecipes = (await subRecipeRepository.GetByIdsAsync(subRecipeIds, cancellationToken)).ToDictionary(s => s.Id);
        var lines = (await lineRepository.GetForSubRecipesAsync(subRecipeIds, cancellationToken)).ToLookup(l => l.SubRecipeId);
        var kits = await kitRepository.GetAllAsync(cancellationToken);

        string NameOf(int ingredientId) => materials.TryGetValue(ingredientId, out var m) ? m.Name : $"Ingredient {ingredientId}";
        var uses = ProductUses(products, usages, usageLines, NameOf, id => subRecipes.TryGetValue(id, out var s) ? s.Name : $"Sub-recipe {id}")
            .Concat(MadeUses(madeIngredients, bomAddIns, NameOf));
        return new BatchesRead(BatchRules.Group(SourcesOf(subRecipes.Values, lines, NameOf), uses, kits), kits);
    }

    /// <summary>
    /// Every sub-recipe with ingredients a batch can be made of, with its lines in order; a packaging set is none. Each line
    /// is part of the sub-recipe, and of the product owning it, if one does.
    /// </summary>
    private static List<BatchSource> SourcesOf(IEnumerable<SubRecipe> subRecipes, ILookup<int, SubRecipeLine> lines, Func<int, string> nameOf) =>
    [
        .. subRecipes.Where(s => s.Role?.IsPackaging != true).Select(s =>
        {
            RecordRef[] records = s.OwnerProductId is { } ownerId
                ? [new(RecordKind.SubRecipes, s.Id), new(RecordKind.Products, ownerId)]
                : [new(RecordKind.SubRecipes, s.Id)];
            return new BatchSource(
                s.Id,
                s.Name,
                s.Role?.Name ?? string.Empty,
                s.Role?.SortOrder ?? 0,
                [
                    .. lines[s.Id].OrderBy(l => l.SortOrder).ThenBy(l => l.Id).Select(l => new BatchLine(nameOf(l.IngredientId), l.Grams, l.KitId, l.IngredientId)
                    {
                        Targets = [new KitTarget(KitTargetKind.SubRecipeLine, s.Id, l.SortOrder, l.IngredientId, l.KitId, records)],
                    }),
                ]);
        }),
    ];

    /// <summary>Each product's sections, with its add-ins and its lines that are its other sections, in their order.</summary>
    private static IEnumerable<BatchUse> ProductUses(
        IReadOnlyList<Product> products,
        IReadOnlyList<ProductSubRecipeUsage> usages,
        UsageLines usageLines,
        Func<int, string> nameOf,
        Func<int, string> sectionNameOf)
    {
        var productNames = products.ToDictionary(p => p.Id, p => p.Name);
        var addInsByUsage = usageLines.AddIns.ToLookup(a => a.UsageId);
        var sectionLinesByUsage = usageLines.SectionLines.ToLookup(l => l.UsageId);
        return usages.Select(u =>
        {
            RecordRef[] product = [new(RecordKind.Products, u.ProductId)];
            return new BatchUse(
                productNames.GetValueOrDefault(u.ProductId, $"Product {u.ProductId}"),
                u.SubRecipeId,
                [
                    .. addInsByUsage[u.Id].OrderBy(a => a.SortOrder).ThenBy(a => a.Id).Select(a => new BatchLine(nameOf(a.IngredientId), a.Grams, a.KitId, a.IngredientId)
                    {
                        Targets = [new KitTarget(KitTargetKind.ProductAddIn, u.Id, a.SortOrder, a.IngredientId, a.KitId, product)],
                    }),
                    .. sectionLinesByUsage[u.Id].OrderBy(l => l.Position).ThenBy(l => l.Id)
                        .Select(l => new BatchLine(sectionNameOf(l.SectionSubRecipeId), l.Grams, l.KitId, l.SectionSubRecipeId, IsSection: true)
                        {
                            Targets = [new KitTarget(KitTargetKind.ProductSectionLine, u.Id, l.Position, l.SectionSubRecipeId, l.KitId, product)],
                        }),
                ])
            {
                Owner = product[0],
            };
        });
    }

    /// <summary>Each made ingredient made from a sub-recipe, with its add-ins, each in its kit.</summary>
    private static IEnumerable<BatchUse> MadeUses(IEnumerable<RawMaterial> madeIngredients, ILookup<int, IngredientBomLine> addIns, Func<int, string> nameOf) =>
        madeIngredients.Select(m =>
        {
            RecordRef[] material = [new(RecordKind.RawMaterials, m.Id)];
            return new BatchUse(
                m.Name + MadeIngredientSuffix,
                m.SubRecipeId!.Value,
                [
                    .. addIns[m.Id].OrderBy(l => l.SortOrder).Select(l => new BatchLine(nameOf(l.ComponentIngredientId), l.Grams, l.KitId, l.ComponentIngredientId)
                    {
                        Targets = [new KitTarget(KitTargetKind.MadeAddIn, m.Id, l.SortOrder, l.ComponentIngredientId, l.KitId, material)],
                    }),
                ])
            {
                Owner = material[0],
            };
        });
}
