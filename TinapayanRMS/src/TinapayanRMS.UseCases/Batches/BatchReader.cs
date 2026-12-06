using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.UseCases.Batches;

/// <summary>
/// What a batch is made of, as Batches' two lists read it: every use of a sub-recipe, by the products in use (a composite's
/// own sections included, not the products it holds, whose batches are their own) and the made ingredients made from one,
/// each with what it puts in on top and its owner; the sub-recipes they use, with their lines; and the kits. Nothing is
/// priced. Its caller reads it inside a snapshot of its own (IUnitOfWork.ReadSnapshotAsync), with anything else it reads.
/// </summary>
public sealed class BatchReader(
    IProductRepository productRepository,
    IProductSubRecipeUsageRepository usageRepository,
    ISubRecipeRepository subRecipeRepository,
    ISubRecipeLineRepository lineRepository,
    IRawMaterialRepository rawMaterialRepository,
    IIngredientBomLineRepository bomLineRepository,
    IKitRepository kitRepository)
{
    /// <summary>How a made ingredient is named among what uses a batch.</summary>
    public const string MadeIngredientSuffix = " (in-house ingredient)";

    /// <summary>
    /// The uses, the sub-recipes they use and <paramref name="moreSubRecipeIds"/> (a saved batch's, which nothing may use
    /// now), and the kits. A packaging set is no batch's sub-recipe and is left out.
    /// </summary>
    public async Task<BatchParts> ReadAsync(IReadOnlyCollection<int> moreSubRecipeIds, CancellationToken cancellationToken)
    {
        var products = await productRepository.GetAllAsync(cancellationToken);
        List<int> productIds = [.. products.Select(p => p.Id)];
        var usages = await usageRepository.GetForProductsAsync(productIds, cancellationToken);
        var usageLines = await usageRepository.GetLinesForProductsAsync(productIds, cancellationToken);
        var materials = (await rawMaterialRepository.GetAllAsync(cancellationToken)).ToDictionary(m => m.Id);
        var madeIngredients = materials.Values.Where(m => m.Source == RawMaterialSource.Made && m.SubRecipeId is not null).ToList();
        var bomAddIns = (await bomLineRepository.GetAllAsync(cancellationToken)).Where(l => l.IsAddIn).ToLookup(l => l.IngredientId);

        List<int> subRecipeIds =
        [
            .. usages.Select(u => u.SubRecipeId).Concat(madeIngredients.Select(m => m.SubRecipeId!.Value)).Concat(moreSubRecipeIds).Distinct(),
        ];
        var subRecipes = (await subRecipeRepository.GetByIdsAsync(subRecipeIds, cancellationToken)).ToDictionary(s => s.Id);
        var lines = (await lineRepository.GetForSubRecipesAsync(subRecipeIds, cancellationToken)).ToLookup(l => l.SubRecipeId);
        var kits = await kitRepository.GetAllAsync(cancellationToken);

        string NameOf(int ingredientId) => materials.TryGetValue(ingredientId, out var m) ? m.Name : $"Ingredient {ingredientId}";
        List<BatchUse> uses =
        [
            .. ProductUses(products, usages, usageLines, NameOf, id => subRecipes.TryGetValue(id, out var s) ? s.Name : $"Sub-recipe {id}"),
            .. MadeUses(madeIngredients, bomAddIns, NameOf),
        ];
        return new BatchParts(
            SourcesOf(subRecipes.Values, lines, NameOf),
            uses,
            kits,
            products.ToDictionary(p => p.Id, p => p.Name),
            materials.Values.Where(m => m.Source == RawMaterialSource.Made).ToDictionary(m => m.Id, m => m.Name + MadeIngredientSuffix));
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

/// <summary>
/// What BatchReader read: the sub-recipes a batch can be made of, every use of one, the kits in their order, and the names
/// of the products in use and of every made ingredient (with <see cref="BatchReader.MadeIngredientSuffix"/>), by id.
/// </summary>
public sealed record BatchParts(
    IReadOnlyList<BatchSource> Sources,
    IReadOnlyList<BatchUse> Uses,
    IReadOnlyList<Kit> Kits,
    IReadOnlyDictionary<int, string> ProductNames,
    IReadOnlyDictionary<int, string> MadeIngredientNames);
