using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Repositories;

public sealed class RecipeCopyRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IRecipeCopyRepository
{
    public const string MixGoneText = "That mix is no longer in the copy from TinapayanRMS. Sync, then try again.";

    /// <summary>The advisory lock a sync holds for its transaction, so two PCs syncing at once take turns: "prewsync" in ASCII.</summary>
    private const long SyncLockKey = 0x7072_6577_7379_6E63;

    public async Task<IReadOnlyList<RmsCategory>> GetCategoriesAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.RecipeCategories.AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new RmsCategory(c.Id, c.Name, c.Type))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RmsIngredient>> GetIngredientsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return IngredientsOf(await dbContext.RecipeIngredients.AsNoTracking().OrderBy(i => i.Name).ToListAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<RmsMix>> GetMixesAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return [.. (await dbContext.RecipeMixes.AsNoTracking().OrderBy(m => m.RoleSortOrder).ThenBy(m => m.RoleName).ThenBy(m => m.Name).ToListAsync(cancellationToken))
            .Select(MixOf)];
    }

    public async Task<RmsMixDetail> GetMixAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var mix = await dbContext.RecipeMixes.AsNoTracking()
            .Include(m => m.Lines.OrderBy(l => l.SortOrder))
            .SingleOrDefaultAsync(m => m.Id == id, cancellationToken)
            ?? throw new BusinessRuleException(MixGoneText);
        return new RmsMixDetail(MixOf(mix), [.. mix.Lines.Select(l => new RmsMixLine(l.IngredientId, l.IngredientName, l.Grams, l.IsFormulaBase))]);
    }

    public async Task<IReadOnlyList<MixAddIn>> GetMixAddInsAsync(int subAssemblyId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var fromProducts = await (
                from section in dbContext.RecipeSections
                where section.SubAssemblyId == subAssemblyId
                join product in dbContext.RecipeProducts on section.ProductId equals product.Id
                from line in section.Lines
                where line.IsAddIn
                orderby product.Name, line.SortOrder
                select new { By = product.Name, line.IngredientId, Ingredient = line.IngredientName, line.Grams })
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        var fromMade = await (
                from made in dbContext.RecipeIngredients
                where made.SubAssemblyId == subAssemblyId
                join line in dbContext.RecipeBomLines on made.Id equals line.IngredientId
                where line.IsAddIn
                join component in dbContext.RecipeIngredients on line.ComponentIngredientId equals component.Id
                orderby made.Name, line.SortOrder
                select new { By = made.Name, IngredientId = line.ComponentIngredientId, Ingredient = component.Name, line.Grams })
            .AsNoTracking()
            .ToListAsync(cancellationToken);
        return
        [
            .. fromProducts.Concat(fromMade)
                .GroupBy(a => a.IngredientId)
                .Select(g => new MixAddIn(g.Key, g.First().Ingredient, [.. g.Select(a => new AddInUse(a.By, a.Grams))])),
        ];
    }

    public async Task<IReadOnlyList<RmsProduct>> GetProductsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return ProductsOf(await dbContext.RecipeProducts.AsNoTracking().OrderBy(p => p.Name).ToListAsync(cancellationToken));
    }

    public async Task<PlanningData> GetPlanningDataAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var products = await dbContext.RecipeProducts.AsNoTracking()
            .Include(p => p.Components.OrderBy(c => c.SortOrder))
            .Include(p => p.Packaging.OrderBy(k => k.SortOrder))
            .Include(p => p.Sections.OrderBy(s => s.SortOrder))
            .ThenInclude(s => s.Lines.OrderBy(l => l.IsAddIn).ThenBy(l => l.SortOrder))
            .AsSplitQuery()
            .OrderBy(p => p.Name)
            .ToListAsync(cancellationToken);
        var ingredients = await dbContext.RecipeIngredients.AsNoTracking().ToListAsync(cancellationToken);
        var boms = await dbContext.RecipeBomLines.AsNoTracking().OrderBy(l => l.IngredientId).ThenBy(l => l.SortOrder).ToListAsync(cancellationToken);
        var materials = await dbContext.RecipeMaterials.AsNoTracking().ToListAsync(cancellationToken);

        return PlanningData.From(
            ProductsOf(products),
            [.. products.Select(RecipeOf)],
            IngredientsOf(ingredients),
            [.. boms.Select(l => new RmsBomLine(l.IngredientId, l.ComponentIngredientId, l.Grams, l.IsAddIn))],
            [.. materials.Select(m => new RmsMaterial(m.Id, m.Name, m.Type, m.Unit, m.CostPerBaseUnit, m.BuyUnit, m.BaseUnitsPerBuyUnit, m.BuyUnitPrice))]);
    }

    public async Task<IReadOnlyDictionary<int, string>> GetMixFingerprintsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var lines = await dbContext.RecipeMixLines.AsNoTracking()
            .Select(l => new { l.MixId, l.IngredientId, l.Grams })
            .ToListAsync(cancellationToken);
        return lines.GroupBy(l => l.MixId).ToDictionary(g => g.Key, g => MixFingerprints.Of(g.Select(l => (l.IngredientId, l.Grams))));
    }

    public async Task<RecipeSync?> GetLastSyncAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.RecipeSyncs.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
    }

    /// <summary>
    /// Every copy table emptied and filled again, in one transaction held under an advisory lock: a second PC syncing meanwhile waits for this one, then replaces what it saved. Nothing
    /// points into the copy (packs are snapshots, assignments keep RMS's ids), so emptying it takes nothing else with it.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Maintainability", "CA1506", Justification = "It writes every table of the copy in one transaction under one lock, and so names each of their entities; split, the statements of one transaction would be spread over methods that each mean nothing alone.")]
    public async Task<RecipeSync> ReplaceAsync(RmsRecipeCopy copy, DateTime syncedAt, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({SyncLockKey})", cancellationToken);

        await dbContext.RecipeSectionLines.ExecuteDeleteAsync(cancellationToken);
        await dbContext.RecipeSections.ExecuteDeleteAsync(cancellationToken);
        await dbContext.RecipeProductComponents.ExecuteDeleteAsync(cancellationToken);
        await dbContext.RecipeProductPackaging.ExecuteDeleteAsync(cancellationToken);
        await dbContext.RecipeProducts.ExecuteDeleteAsync(cancellationToken);
        await dbContext.RecipeMixLines.ExecuteDeleteAsync(cancellationToken);
        await dbContext.RecipeMixes.ExecuteDeleteAsync(cancellationToken);
        await dbContext.RecipeBomLines.ExecuteDeleteAsync(cancellationToken);
        await dbContext.RecipeIngredients.ExecuteDeleteAsync(cancellationToken);
        await dbContext.RecipeCategories.ExecuteDeleteAsync(cancellationToken);
        await dbContext.RecipeMaterials.ExecuteDeleteAsync(cancellationToken);

        dbContext.RecipeCategories.AddRange(copy.Categories.DistinctBy(c => c.Id).Select(c => new RecipeCategory { Id = c.Id, Name = c.Name, Type = c.Type }));
        dbContext.RecipeIngredients.AddRange(copy.Ingredients.DistinctBy(i => i.Id).Select(i => new RecipeIngredient
        {
            Id = i.Id,
            Name = i.Name,
            CategoryId = i.CategoryId,
            CategoryName = i.Category,
            Source = i.Source,
            WeightLossPercent = i.WeightLossPercent,
            LinkedToId = i.LinkedToId,
            WeightSharePercent = i.WeightSharePercent,
            SubAssemblyId = i.SubAssemblyId,
            Allergens = i.Allergens is { Count: > 0 } allergens ? string.Join(", ", allergens) : null,
            TolerancePercent = i.TolerancePercent,
        }));
        dbContext.RecipeMaterials.AddRange(copy.Materials.DistinctBy(m => m.Id).Select(m => new RecipeMaterial
        {
            Id = m.Id,
            Name = m.Name,
            Type = m.Type,
            Unit = m.Unit,
            CostPerBaseUnit = m.CostPerBaseUnit,
            BuyUnit = m.BuyUnit,
            BaseUnitsPerBuyUnit = m.BaseUnitsPerBuyUnit,
            BuyUnitPrice = m.BuyUnitPrice,
        }));
        dbContext.RecipeBomLines.AddRange(copy.Boms
            .GroupBy(l => l.IngredientId)
            .SelectMany(bom => bom.Select((l, i) => new RecipeBomLine
            {
                IngredientId = l.IngredientId,
                SortOrder = i,
                ComponentIngredientId = l.ComponentIngredientId,
                Grams = l.Grams,
                IsAddIn = l.IsAddIn,
            })));
        dbContext.RecipeMixes.AddRange(copy.Mixes.DistinctBy(m => m.Mix.Id).Select(m => new RecipeMix
        {
            Id = m.Mix.Id,
            Name = m.Mix.Name,
            RoleId = m.Mix.RoleId,
            RoleName = m.Mix.Role,
            RoleSortOrder = m.Mix.RoleSortOrder,
            BatchWeight = m.Mix.BatchWeight,
            OwnerProduct = m.Mix.OwnerProduct,
            Lines = [.. m.Lines.Select((l, i) => new RecipeMixLine
            {
                SortOrder = i,
                IngredientId = l.IngredientId,
                IngredientName = l.Ingredient,
                Grams = l.Grams,
                IsFormulaBase = l.IsFormulaBase,
            })],
        }));

        var recipes = copy.Recipes.DistinctBy(r => r.ProductId).ToDictionary(r => r.ProductId);
        dbContext.RecipeProducts.AddRange(copy.Products.DistinctBy(p => p.Id).Select(p => ProductOf(p, recipes.GetValueOrDefault(p.Id))));

        var sync = await dbContext.RecipeSyncs.SingleOrDefaultAsync(cancellationToken);
        if (sync is null)
        {
            sync = new RecipeSync();
            dbContext.RecipeSyncs.Add(sync);
        }

        sync.SyncedAt = syncedAt;
        sync.MixCount = copy.Mixes.Count;
        sync.IngredientCount = copy.Ingredients.Count;
        sync.ProductCount = copy.Products.Count;

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return sync;
    }

    // A product with no recipe in RMS's answer is copied as one with nothing in it.
    private static RecipeProduct ProductOf(RmsProduct product, RmsProductRecipe? recipe) =>
        CopyOf(product, recipe ?? new RmsProductRecipe(product.Id, product.QuantityRequired, [], []));

    private static RecipeProduct CopyOf(RmsProduct product, RmsProductRecipe recipe) => new()
    {
        Id = product.Id,
        Name = product.Name,
        Category = product.Category,
        Stage = product.Stage,
        IsComposite = product.IsComposite,
        QuantityRequired = recipe.QuantityRequired,
        WastagePercent = recipe.WastagePercent,
        IncludesComponentPackaging = recipe.IncludesComponentPackaging,
        CurrentPrice = recipe.Costing?.CurrentPrice,
        SellingPrice = recipe.Costing?.SellingPrice ?? 0m,
        VatPercent = recipe.Costing?.VatPercent ?? 0m,
        BaseCost = recipe.Costing?.BaseCost ?? 0m,
        HasCosting = recipe.Costing is not null,
        RecipeVersion = recipe.RecipeVersion,
        RecipeVersionSavedAt = recipe.RecipeVersionSavedAt,
        Packaging = [.. (recipe.PackagingPerUnit ?? []).Select((k, i) => new RecipeProductPackaging { SortOrder = i, MaterialId = k.MaterialId, BaseQuantity = k.BaseQuantity })],
        Components = [.. recipe.Components.Select((c, i) => new RecipeProductComponent { SortOrder = i, ComponentProductId = c.ProductId, Quantity = c.Quantity })],
        Sections = [.. recipe.Sections.Select((s, i) => new RecipeSection
        {
            SortOrder = i,
            SubAssemblyId = s.SubAssemblyId,
            SectionName = s.SectionName,
            LinkedName = s.LinkedName,
            RoleName = s.Role,
            AuthoredField = s.AuthoredField,
            AuthoredValue = s.AuthoredValue,
            Lines =
            [
                .. s.Lines.Select((l, j) => new RecipeSectionLine { IsAddIn = false, SortOrder = j, IngredientId = l.IngredientId, IngredientName = l.Ingredient, Grams = l.Grams }),
                .. s.AddIns.Select((a, j) => new RecipeSectionLine { IsAddIn = true, SortOrder = j, IngredientId = a.IngredientId, IngredientName = a.Ingredient, Grams = a.Grams }),
            ],
        })],
    };

    private static RmsProductRecipe RecipeOf(RecipeProduct product) => new(
        product.Id,
        product.QuantityRequired,
        [.. product.Components.Select(c => new RmsComponent(c.ComponentProductId, c.Quantity))],
        [
            .. product.Sections.Select(s => new RmsSection(
                s.SubAssemblyId,
                s.SectionName,
                s.LinkedName,
                s.RoleName,
                s.AuthoredField,
                s.AuthoredValue,
                [.. s.Lines.Where(l => !l.IsAddIn).Select(LineOf)],
                [.. s.Lines.Where(l => l.IsAddIn).Select(LineOf)])),
        ],
        product.WastagePercent,
        [.. product.Packaging.Select(k => new RmsPackagingPerUnit(k.MaterialId, k.BaseQuantity))],
        product.IncludesComponentPackaging,
        product.HasCosting ? new RmsProductCosting(product.CurrentPrice, product.SellingPrice, product.VatPercent, product.BaseCost) : null,
        product.RecipeVersion,
        product.RecipeVersionSavedAt);

    private static RmsPlanLine LineOf(RecipeSectionLine line) => new(line.IngredientId, line.IngredientName, line.Grams);

    private static RmsMix MixOf(RecipeMix m) => new(m.Id, m.Name, m.RoleId, m.RoleName, m.RoleSortOrder, m.BatchWeight, m.OwnerProduct);

    private static List<RmsIngredient> IngredientsOf(IEnumerable<RecipeIngredient> ingredients) =>
    [
        .. ingredients.Select(i => new RmsIngredient(
            i.Id, i.Name, i.CategoryId, i.CategoryName, i.Source, i.WeightLossPercent, i.LinkedToId, i.WeightSharePercent, i.SubAssemblyId,
            i.Allergens?.Split(", "), i.TolerancePercent)),
    ];

    private static List<RmsProduct> ProductsOf(IEnumerable<RecipeProduct> products) =>
        [.. products.Select(p => new RmsProduct(p.Id, p.Name, p.Category, p.Stage, p.IsComposite, p.QuantityRequired))];
}
