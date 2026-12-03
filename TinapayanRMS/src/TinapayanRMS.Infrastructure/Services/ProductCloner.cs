using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;

namespace TinapayanRMS.Infrastructure.Services;

public sealed class ProductCloner(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : IProductCloner
{
    public Task<int> CloneAsync(int sourceProductId, string newProductName, CancellationToken cancellationToken) =>
        CreateFromAsync(sourceProductId, newProductName, asVariant: false, cancellationToken);

    public Task<int> CreateVariantAsync(int sourceProductId, string newProductName, CancellationToken cancellationToken) =>
        CreateFromAsync(sourceProductId, newProductName, asVariant: true, cancellationToken);

    /// <summary>
    /// A clone links the sub-assemblies the source's recipe links, has its own copy of each of the source's own, and
    /// copies its packaging. A variant links every sub-assembly the source uses, its own ones included, and has no
    /// packaging. A composite's copy holds the same products, at the same quantities, either way. The
    /// product row — its quantity required and whether it's a composite among the rest — and its costing are copied alike.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Maintainability", "CA1506:Avoid excessive class coupling", Justification = "Baseline of 2026-11-20 (ADR 0004): split it when it next changes for another reason.")]
    private async Task<int> CreateFromAsync(int sourceProductId, string newProductName, bool asVariant, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);

        var source = await dbContext.Products.AsNoTracking().FirstOrDefaultAsync(p => p.Id == sourceProductId, cancellationToken)
            ?? throw new BusinessRuleException($"Product {sourceProductId} does not exist.");

        // What the source shows: its usages (with its own sub-assemblies' lines), its packaging resolved through any
        // link, and its costing.
        var usages = await dbContext.ProductSubAssemblyUsages
            .AsNoTracking()
            .Include(u => u.SubAssembly)
            .ThenInclude(s => s!.Role)
            .Where(u => u.ProductId == sourceProductId)
            .OrderBy(u => u.Id)
            .ToListAsync(cancellationToken);
        var ownIds = usages.Where(u => u.SubAssembly!.OwnerProductId == sourceProductId).Select(u => u.SubAssemblyId).ToList();
        var ownLines = (await dbContext.SubAssemblyLines
                .AsNoTracking()
                .Where(l => ownIds.Contains(l.SubAssemblyId))
                .OrderBy(l => l.SortOrder)
                .ThenBy(l => l.Id)
                .ToListAsync(cancellationToken))
            .ToLookup(l => l.SubAssemblyId);

        // Keyed on the usage, not the sub-assembly: an add-in is the source product's own, and two
        // products linking the same sub-assembly each have their own set.
        var usageIds = usages.Select(u => u.Id).ToList();
        var addInsByUsage = (await dbContext.UsageAddInLines
                .AsNoTracking()
                .Where(l => usageIds.Contains(l.UsageId))
                .OrderBy(l => l.SortOrder)
                .ThenBy(l => l.Id)
                .ToListAsync(cancellationToken))
            .ToLookup(l => l.UsageId);
        var sectionLinesByUsage = (await dbContext.UsageSectionLines
                .AsNoTracking()
                .Where(l => usageIds.Contains(l.UsageId))
                .OrderBy(l => l.Position)
                .ThenBy(l => l.Id)
                .ToListAsync(cancellationToken))
            .ToLookup(l => l.UsageId);
        var packagingLines = await PackagingLineRepository.ResolveEffectiveAsync(dbContext, sourceProductId, cancellationToken);
        var bulkLines = (await PackagingLineRepository.ReadBulkAsync(dbContext, [sourceProductId], cancellationToken))[sourceProductId];

        // A packaging set the source links directly stays linked, like its recipe's sub-assemblies: it's kept apart to
        // be shared. Reached through another product's link, it's copied like the rest of that product's packaging. Its
        // bulk packaging's set, if it links one, stays linked the same way.
        var sourceLinks = await dbContext.PackagingLinks.AsNoTracking().Where(l => l.ProductId == sourceProductId).ToListAsync(cancellationToken);
        var sourceLink = sourceLinks.FirstOrDefault(l => !l.IsBulk);
        var sourceBulkSetId = sourceLinks.FirstOrDefault(l => l.IsBulk)?.LinkedSubAssemblyId;
        var costing = await dbContext.CostingParameters.AsNoTracking().FirstOrDefaultAsync(c => c.ProductId == sourceProductId, cancellationToken);

        // Not the source's stage: a clone is a new product, so it starts in Innovation, in the folder at the source's
        // folder's path there (Production › Breads's clone in Innovation › Breads), made if it isn't there.
        var folders = await dbContext.ProductFolders.AsNoTracking().ToListAsync(cancellationToken);
        var folderId = await ProductFolderRepository.EnsurePathAsync(
            dbContext, ProductStage.Innovation, ProductFolderRules.PathOf(folders, source.FolderId), [], cancellationToken);
        var newProduct = new Product
        {
            Name = newProductName,
            Stage = ProductStage.Innovation,
            FolderId = folderId,
            Description = source.Description,
            CategoryId = source.CategoryId,
            QuantityRequired = source.QuantityRequired,
            CurrentPrice = source.CurrentPrice,
            IsComposite = source.IsComposite,
            IncludesComponentPackaging = source.IncludesComponentPackaging,
        };
        await ProductRepository.AddAsync(dbContext, newProduct, cancellationToken);

        // Its tags, as it's the same kind of product: a variant or a clone of a Holiday bread is one too.
        var tagIds = await dbContext.ProductTagLinks.Where(l => l.ProductId == sourceProductId).Select(l => l.TagId).ToListAsync(cancellationToken);
        dbContext.ProductTagLinks.AddRange(tagIds.Select(tagId => new ProductTagLink { ProductId = newProduct.Id, TagId = tagId }));
        await dbContext.SaveChangesAsync(cancellationToken);

        // A composite's products are products in their own right whichever way it's copied: the new one holds the same
        // ones. Its own sections (a topping, a filling) are copied or linked as any product's are.
        if (source.IsComposite)
        {
            var components = await ProductComponentRepository.GetForProductAsync(dbContext, sourceProductId, cancellationToken);
            await ProductComponentRepository.SetComponentsAsync(
                dbContext, newProduct, [.. components.Select(c => (c.ComponentProductId, c.Quantity))], cancellationToken);
        }

        await ProductSubAssemblyUsageRepository.SetRecipeAsync(
            dbContext,
            newProduct.Id,
            asVariant ? VariantRecipe(usages, addInsByUsage, sectionLinesByUsage) : DerivedRecipe(usages, ownLines, addInsByUsage, sectionLinesByUsage),
            linksOthersOwn: asVariant,
            cancellationToken);

        // A variant has no packaging: it's given its own afterward.
        if (!asVariant && sourceLink?.LinkedSubAssemblyId is { } setId)
        {
            dbContext.PackagingLinks.Add(new PackagingLink { ProductId = newProduct.Id, LinkedSubAssemblyId = setId });
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else if (!asVariant && packagingLines.Count > 0)
        {
            await PackagingLineRepository.SetLinesAsync(dbContext, newProduct.Id, AsTyped(packagingLines), cancellationToken);
        }

        // Its bulk packaging stands apart from how its packaging per piece is had, so a clone copies its lines, or links the
        // set it links, with how many products a pack holds.
        if (!asVariant && sourceBulkSetId is not null)
        {
            await PackagingLinkRepository.SetBulkLinkAsync(dbContext, newProduct.Id, sourceBulkSetId, cancellationToken);
            newProduct.BulkPackagingQuantity = source.BulkPackagingQuantity;
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else if (!asVariant && bulkLines.Count > 0)
        {
            await PackagingLineRepository.SetBulkLinesAsync(dbContext, newProduct.Id, AsTyped(bulkLines), cancellationToken);
            newProduct.BulkPackagingQuantity = source.BulkPackagingQuantity;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        if (costing is not null)
        {
            await CostingParametersRepository.SetAsync(dbContext, newProduct.Id, costing, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return newProduct.Id;
    }

    /// <summary>Saved packaging lines as SetLinesAsync takes them: each as it was typed.</summary>
    private static List<(int PackagingMaterialId, int? UnitOfMeasureId, PackagingLineAuthoredField AuthoredField, decimal AuthoredValue)> AsTyped(
        IEnumerable<PackagingLine> lines) =>
        [.. lines.Select(l => (l.PackagingMaterialId, l.UnitOfMeasureId, l.AuthoredField,
            l.AuthoredField == PackagingLineAuthoredField.QtyPerUnit ? l.QtyPerUnit : l.UnitsPerPackagingUnit))];

    /// <summary>
    /// The new product's recipe, at the source's piece sizes: its own copy of each of the source's own
    /// sub-assemblies (lines, role, and its section name there, named after the new product by SetRecipeAsync), and a
    /// link to every one the source links, with the source's add-ins on it as the new product's own. A section on another's
    /// lines still is, the copy's where the source's own was copied.
    /// </summary>
    private static RecipeDraft DerivedRecipe(
        List<ProductSubAssemblyUsage> usages,
        ILookup<int, SubAssemblyLine> ownLines,
        ILookup<int, UsageAddInLine> addInsByUsage,
        ILookup<int, UsageSectionLine> sectionLinesByUsage)
    {
        List<NewSubAssemblyDraft> own = [];
        List<LinkedUsageDraft> linked = [];
        Dictionary<int, int> sectionIdOf = [];
        foreach (var usage in usages)
        {
            var subAssembly = usage.SubAssembly!;
            if (subAssembly.OwnerProductId == usage.ProductId)
            {
                // A product's own has no add-ins, but should one have them they go in with its lines, as Make a Copy
                // folds them in: never a duplicate ingredient (ProductRules.EnsureValidAddIns).
                own.Add(new NewSubAssemblyDraft(
                    subAssembly.RoleId,
                    [
                        .. ownLines[subAssembly.Id].Select(l => new RecipeLine(l.IngredientId, l.Grams, l.IsFormulaBase, l.AuthoredBakersPercent)),
                        .. addInsByUsage[usage.Id].Select(l => new RecipeLine(l.IngredientId, l.Grams)),
                    ],
                    usage.AuthoredField,
                    usage.AuthoredValue,
                    subAssembly.SectionName)
                {
                    // Its own whatever its role: the source's may have been unlinked in a role that isn't product-owned.
                    Placement = new SectionPlacement.ProductsOwn(),
                });
                sectionIdOf[usage.SubAssemblyId] = RecipeDraft.SectionIdOf(0, own.Count - 1);
                continue;
            }

            linked.Add(new LinkedUsageDraft(usage.SubAssemblyId, usage.AuthoredField, usage.AuthoredValue)
            {
                AddIns = [.. addInsByUsage[usage.Id].Select(l => (l.IngredientId, l.Grams))],
            });
            sectionIdOf[usage.SubAssemblyId] = usage.SubAssemblyId;
        }

        // Its lines that are its other sections use the copy's sections; one using a section the copy doesn't have, which no
        // save leaves, is dropped.
        IReadOnlyList<SectionLineDraft> SectionLinesOf(ProductSubAssemblyUsage usage) =>
        [
            .. sectionLinesByUsage[usage.Id]
                .Where(l => sectionIdOf.ContainsKey(l.SectionSubAssemblyId))
                .Select(l => new SectionLineDraft(sectionIdOf[l.SectionSubAssemblyId], l.Grams, l.AuthoredBakersPercent, l.Position)),
        ];
        var ownUsages = usages.Where(u => u.SubAssembly!.OwnerProductId == u.ProductId).ToList();
        var linkedUsages = usages.Where(u => u.SubAssembly!.OwnerProductId != u.ProductId).ToList();
        return new RecipeDraft(
            [.. own.Select((draft, i) => draft with { SectionLines = SectionLinesOf(ownUsages[i]), IsUnlocked = ownUsages[i].IsUnlocked, SortOrder = ownUsages[i].SortOrder })],
            [.. linked.Select((draft, i) => draft with { SectionLines = SectionLinesOf(linkedUsages[i]), IsUnlocked = linkedUsages[i].IsUnlocked, SortOrder = linkedUsages[i].SortOrder })]);
    }

    /// <summary>
    /// A variant's recipe, at the source's piece sizes: a link to every sub-assembly the source uses, its own ones and
    /// the ones it links from the Sub-Assemblies screen alike, with the source's add-ins and its lines that are sections on
    /// each as the variant's own, among its add-ins.
    /// </summary>
    private static RecipeDraft VariantRecipe(
        List<ProductSubAssemblyUsage> usages, ILookup<int, UsageAddInLine> addInsByUsage, ILookup<int, UsageSectionLine> sectionLinesByUsage) =>
        new(
            [],
            [
                .. usages
                    .Select(u => new LinkedUsageDraft(u.SubAssemblyId, u.AuthoredField, u.AuthoredValue)
                    {
                        AddIns = [.. addInsByUsage[u.Id].Select(l => (l.IngredientId, l.Grams))],
                        SectionLines = [.. sectionLinesByUsage[u.Id].Select(l => new SectionLineDraft(l.SectionSubAssemblyId, l.Grams, l.AuthoredBakersPercent, l.Position))],
                        IsUnlocked = u.IsUnlocked,
                        SortOrder = u.SortOrder,
                    }),
            ]);
}
