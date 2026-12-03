using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Tests.Common.Fixtures;

/// <summary>
/// Base for every Respawn-backed integration test class. The DbContext/DbContextFactory
/// plumbing (and the Respawn reset before each test) is identical across every one of
/// them, so it lives here once instead of being retyped per file.
///
/// Each concrete test class names its collection itself, since the key differs from class to class:
/// [NotInParallel(DatabaseCollection.Name)] and [ClassDataSource&lt;DatabaseFixture&gt;(Shared = SharedType.Keyed,
/// Key = DatabaseCollection.Name)], or in Presentation.Tests and Infrastructure.Tests DatabaseCollection.A to D, each with a
/// database of its own. Without NotInParallel the class's tests would run side by side against one database, each
/// resetting it under the others; without the keyed ClassDataSource, TUnit has no fixture to construct it with.
/// </summary>
public abstract class PersistenceTestBase(DatabaseFixtureBase fixture)
{
    protected static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    /// <summary>Empties the test database before each test.</summary>
    [Before(Test)]
    public Task ResetDatabaseAsync() => fixture.ResetAsync();

    protected TinapayanRMSDbContext CreateDbContext() =>
        new(CreateDbContextOptions());

    /// <summary>
    /// The app's own factory (DatabaseHost's), so a test's repositories join a unit of work as the app's do. With
    /// <paramref name="clock"/> (a TestClock), its saves stamp their times from it.
    /// </summary>
    protected IDbContextFactory<TinapayanRMSDbContext> CreateDbContextFactory(TimeProvider? clock = null) =>
        new SharedTransactionDbContextFactory(fixture.ConnectionString, clock);

    /// <summary>
    /// A unit of work on the test database. Every factory from <see cref="CreateDbContextFactory"/> joins it, so the
    /// repositories a test made before it take part.
    /// </summary>
    protected IUnitOfWork CreateUnitOfWork() => new SharedTransactionDbContextFactory(fixture.ConnectionString);

    protected RawMaterialBrandPriceRepository CreateBrandPriceRepository() => new(CreateDbContextFactory());

    /// <summary>
    /// Prices a purchased material at a single, unnamed brand, replacing any it had, as the Purchase Cost Setup's Save does.
    /// The cost cascades. <paramref name="unitId"/> is one of its alternative units, which the price is bought in a pack of
    /// (that unit's unit of measure, holding its multiplier in base units), or null for a price per base unit.
    /// </summary>
    protected async Task SetPriceAsync(int rawMaterialId, int? unitId, decimal price)
    {
        var brandPrice = new RawMaterialBrandPrice { Price = price };
        if (unitId is { } id)
        {
            await using var dbContext = CreateDbContext();
            var unit = await dbContext.RawMaterialUnits.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id && u.RawMaterialId == rawMaterialId, Cancellation)
                ?? throw new InvalidOperationException($"Unit {id} isn't one of raw material {rawMaterialId}'s.");
            brandPrice.PackUnitId = unit.UnitOfMeasureId;
            brandPrice.BaseUnitsPerPack = unit.BaseUnitsPerUnit;
            brandPrice.ContentsQuantity = unit.BaseUnitsPerUnit;
        }

        await CreateBrandPriceRepository().SetAsync(rawMaterialId, [brandPrice], Cancellation);
    }

    /// <summary>
    /// Prices a purchased material at a single, unnamed brand bought in a pack of <paramref name="packUnitOfMeasureId"/>
    /// holding <paramref name="baseUnitsPerPack"/> base units, replacing any it had. The cost cascades.
    /// </summary>
    protected Task SetPackPriceAsync(int rawMaterialId, int packUnitOfMeasureId, decimal baseUnitsPerPack, decimal price) =>
        CreateBrandPriceRepository().SetAsync(
            rawMaterialId,
            [new RawMaterialBrandPrice { PackUnitId = packUnitOfMeasureId, BaseUnitsPerPack = baseUnitsPerPack, ContentsQuantity = baseUnitsPerPack, Price = price }],
            Cancellation);

    /// <summary>
    /// SetPriceAsync, then the screen's Recalculate and Save: a price change alone leaves a priced material's fixed
    /// buffered cost where it was, so this is how a new price reaches what recipes are costed with.
    /// </summary>
    protected async Task SetPriceAndRecalculateBufferAsync(int rawMaterialId, int? unitId, decimal price)
    {
        await SetPriceAsync(rawMaterialId, unitId, price);
        await RecalculateBufferAsync(rawMaterialId);
    }

    /// <summary>Sets a purchased material's fixed buffered cost to its cost with its buffer percent on top, and saves it. It cascades.</summary>
    protected async Task RecalculateBufferAsync(int rawMaterialId)
    {
        var repository = new RawMaterialRepository(CreateDbContextFactory());
        var material = (await repository.GetByIdAsync(rawMaterialId, Cancellation))!;
        material.BufferedCostPerBaseUnit = RawMaterialRules.BufferedCost(material.CostPerBaseUnit, material.CostBufferPercent);
        await repository.UpdateAsync(material, Cancellation);
    }

    /// <summary>
    /// UnitOfMeasure has no migration-seeded rows (Phase: units are fully user-managed,
    /// no protected/well-known ids), so any test that needs a unit as an FK target seeds
    /// its own via this helper rather than relying on a shared baseline row.
    /// </summary>
    protected async Task<int> SeedUnitOfMeasureAsync(string name, string abbreviation)
    {
        await using var dbContext = CreateDbContext();
        var unit = new UnitOfMeasure { Name = name, Abbreviation = abbreviation };
        dbContext.UnitsOfMeasure.Add(unit);
        await dbContext.SaveChangesAsync(Cancellation);
        return unit.Id;
    }

    /// <summary>
    /// For a helper that seeds several rows in the same test and just needs "any valid
    /// unit" for each (the unit itself is never the point of the test) -- reuses the
    /// existing row by name within the test instead of colliding with the unique Name
    /// index on a second SeedUnitOfMeasureAsync("piece", ...) call.
    /// </summary>
    protected async Task<int> GetOrCreateUnitOfMeasureAsync(string name, string abbreviation)
    {
        await using var dbContext = CreateDbContext();
        var existing = await dbContext.UnitsOfMeasure.FirstOrDefaultAsync(u => u.Name == name, Cancellation);
        if (existing is not null)
        {
            return existing.Id;
        }

        var unit = new UnitOfMeasure { Name = name, Abbreviation = abbreviation };
        dbContext.UnitsOfMeasure.Add(unit);
        await dbContext.SaveChangesAsync(Cancellation);
        return unit.Id;
    }

    /// <summary>
    /// Gives an ingredient a "kilogram" alternative unit of 1,000 g and returns the unit's id, so a
    /// test can price it per kilogram (₱90 a kilogram is ₱0.09 a gram).
    /// </summary>
    protected async Task<int> AddKilogramUnitAsync(int ingredientId)
    {
        var kilogramId = await GetOrCreateUnitOfMeasureAsync("kilogram", "kg");

        await using var dbContext = CreateDbContext();
        var unit = new RawMaterialUnit { RawMaterialId = ingredientId, UnitOfMeasureId = kilogramId, BaseUnitsPerUnit = 1000m };
        dbContext.RawMaterialUnits.Add(unit);
        await dbContext.SaveChangesAsync(Cancellation);
        return unit.Id;
    }

    /// <summary>The id of the kilogram unit AddKilogramUnitAsync gave <paramref name="ingredientId"/>.</summary>
    protected async Task<int> KilogramUnitIdAsync(int ingredientId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.RawMaterialUnits
            .Where(u => u.RawMaterialId == ingredientId && u.UnitOfMeasure!.Name == "kilogram")
            .Select(u => u.Id)
            .SingleAsync(Cancellation);
    }

    /// <summary>An empty product, for a test to fill.</summary>
    protected async Task<int> AddProductAsync(string name)
    {
        await using var dbContext = CreateDbContext();
        var product = new Product { Name = name };
        dbContext.Products.Add(product);
        await dbContext.SaveChangesAsync(Cancellation);
        return product.Id;
    }

    /// <summary>
    /// Settings' shop-wide Wastage % set to <paramref name="wastagePercent"/>, which every product is priced with: 3% until
    /// something is saved. The other defaults stay as they are. Set it before the screen or reader that prices a product
    /// reads it.
    /// </summary>
    protected Task SetWastageAsync(decimal wastagePercent) => ChangeDefaultsAsync(defaults => defaults.WastagePercent = wastagePercent);

    /// <summary>
    /// Settings' shop VAT set to <paramref name="vatPercent"/>, which every product is priced with: none until something is
    /// saved. The other defaults stay as they are. Set it before the screen or reader that prices a product reads it.
    /// </summary>
    protected Task SetVatAsync(decimal vatPercent) => ChangeDefaultsAsync(defaults => defaults.VatPercent = vatPercent);

    private async Task ChangeDefaultsAsync(Action<CostingDefaults> change)
    {
        var repository = new CostingDefaultsRepository(CreateDbContextFactory());
        var defaults = await repository.GetAsync(Cancellation);
        change(defaults);
        await repository.SetAsync(defaults, Cancellation);
    }

    /// <summary>No wastage on any product, as a test's figures assume when they're about something else.</summary>
    protected Task WithoutWastageAsync() => SetWastageAsync(0m);

    /// <summary>A role for a test's sub-assemblies; <paramref name="isPackaging"/> makes it the role packaging sets go in.</summary>
    protected async Task<int> AddRoleAsync(string name, int sortOrder = 1, bool isPackaging = false, bool isProductOwned = false, bool canGoIntoOtherSections = false)
    {
        await using var dbContext = CreateDbContext();
        var role = new SubAssemblyRole
        {
            Name = name,
            SortOrder = sortOrder,
            IsPackaging = isPackaging,
            IsProductOwned = isProductOwned,
            CanGoIntoOtherSections = canGoIntoOtherSections,
        };
        dbContext.SubAssemblyRoles.Add(role);
        await dbContext.SaveChangesAsync(Cancellation);
        return role.Id;
    }

    /// <summary>A packaging category, which is all a packaging material can be filed under (RawMaterialRules.EnsureCategoryMatchesType).</summary>
    protected async Task<int> AddPackagingCategoryAsync(string name = "Boxes")
    {
        await using var dbContext = CreateDbContext();
        var category = new RawMaterialCategory { Name = name, Type = RawMaterialCategoryType.Packaging };
        dbContext.RawMaterialCategories.Add(category);
        await dbContext.SaveChangesAsync(Cancellation);
        return category.Id;
    }

    /// <summary>The id of the supplier named <paramref name="name"/> (Settings → Suppliers): the test's one, added the first time it's asked for.</summary>
    protected async Task<int> SupplierIdAsync(string name)
    {
        await using var dbContext = CreateDbContext();
        var supplier = await dbContext.Suppliers.FirstOrDefaultAsync(s => s.Name == name, Cancellation);
        if (supplier is null)
        {
            supplier = new Supplier { Name = name };
            dbContext.Suppliers.Add(supplier);
            await dbContext.SaveChangesAsync(Cancellation);
        }

        return supplier.Id;
    }

    /// <summary>
    /// The id of a Made category, which is all a made ingredient can be filed under (RawMaterialRules.CategoryTypeFor): the
    /// test's one by that name, added the first time it's asked for.
    /// </summary>
    protected async Task<int> MadeCategoryIdAsync(string name = "In-House")
    {
        await using var dbContext = CreateDbContext();
        var category = await dbContext.RawMaterialCategories.FirstOrDefaultAsync(c => c.Name == name, Cancellation);
        if (category is null)
        {
            category = new RawMaterialCategory { Name = name, Type = RawMaterialCategoryType.Made };
            dbContext.RawMaterialCategories.Add(category);
            await dbContext.SaveChangesAsync(Cancellation);
        }

        return category.Id;
    }

    /// <summary>
    /// A purchased ingredient, in a shared "Ingredients" category, costing <paramref name="costPerGram"/> a gram, and
    /// <paramref name="bufferedCostPerGram"/> buffered, or the same with no buffer.
    /// </summary>
    protected async Task<int> AddIngredientAsync(string name, decimal costPerGram = 0m, decimal? bufferedCostPerGram = null)
    {
        await using var dbContext = CreateDbContext();
        var category = await dbContext.RawMaterialCategories.FirstOrDefaultAsync(c => c.Name == "Ingredients", Cancellation)
            ?? new RawMaterialCategory { Name = "Ingredients" };
        var ingredient = new RawMaterial
        {
            Name = name,
            Category = category,
            Source = RawMaterialSource.Purchased,
            CostPerBaseUnit = costPerGram,
            BufferedCostPerBaseUnit = bufferedCostPerGram ?? costPerGram,
        };
        dbContext.RawMaterials.Add(ingredient);
        await dbContext.SaveChangesAsync(Cancellation);
        return ingredient.Id;
    }

    /// <summary>
    /// A recipe on the Sub-Assemblies screen named <paramref name="name"/>, in a "Base" role added the first time, made of
    /// <paramref name="lines"/> (grams), saved as that screen's Save does (SubAssemblyRepository.SaveStandaloneAsync), which
    /// totals it. What a made ingredient is made from.
    /// </summary>
    protected async Task<int> AddRecipeAsync(string name, IReadOnlyList<(int IngredientId, decimal Grams)> lines)
    {
        int roleId;
        await using (var dbContext = CreateDbContext())
        {
            roleId = await dbContext.SubAssemblyRoles.Where(r => r.Name == "Base").Select(r => r.Id).FirstOrDefaultAsync(Cancellation);
        }

        if (roleId == 0)
        {
            roleId = await AddRoleAsync("Base");
        }

        return await new SubAssemblyRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            new SubAssembly { Name = name, RoleId = roleId }, [.. lines.Select(l => new RecipeLine(l.IngredientId, l.Grams))], Cancellation);
    }

    /// <summary>
    /// A recipe with no lines, inserted past the repository's checks, for a made ingredient whose recipe a test doesn't
    /// look at: a made ingredient has to be made from one (CK_RawMaterials_SubAssemblyMatchesSource).
    /// </summary>
    protected async Task<int> AddEmptyRecipeAsync()
    {
        int roleId;
        await using (var dbContext = CreateDbContext())
        {
            roleId = await dbContext.SubAssemblyRoles.Where(r => r.Name == "Base").Select(r => r.Id).FirstOrDefaultAsync(Cancellation);
        }

        if (roleId == 0)
        {
            roleId = await AddRoleAsync("Base");
        }

        await using var context = CreateDbContext();
        var recipe = new SubAssembly { Name = $"Recipe {Guid.NewGuid():N}", RoleId = roleId };
        context.SubAssemblies.Add(recipe);
        await context.SaveChangesAsync(Cancellation);
        return recipe.Id;
    }

    /// <summary>
    /// A made ingredient named <paramref name="name"/>, in a Made category ("In-House" unless named), made from a new
    /// recipe of <paramref name="lines"/> named "{name} Base" (AddRecipeAsync), with <paramref name="weightLossPercent"/>
    /// and no add-ins, saved as the Raw Materials screen's Save does, so it's costed. Its sub-assembly is
    /// <see cref="RecipeIdOfAsync"/>'s.
    /// </summary>
    protected async Task<int> AddMadeIngredientAsync(
        string name, IReadOnlyList<(int IngredientId, decimal Grams)> lines, decimal weightLossPercent = 0m, string categoryName = "In-House")
    {
        var recipeId = await AddRecipeAsync($"{name} Base", lines);
        var made = new RawMaterial
        {
            Name = name,
            Type = RawMaterialType.Ingredient,
            Source = RawMaterialSource.Made,
            CategoryId = await MadeCategoryIdAsync(categoryName),
            WeightLossPercent = weightLossPercent,
            SubAssemblyId = recipeId,
        };
        return await new RawMaterialRepository(CreateDbContextFactory()).SaveAsync(made, [], brandPrices: null, addIns: null, Cancellation);
    }

    /// <summary>The id of the sub-assembly <paramref name="madeIngredientId"/> is made from.</summary>
    protected async Task<int> RecipeIdOfAsync(int madeIngredientId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.RawMaterials.Where(m => m.Id == madeIngredientId).Select(m => m.SubAssemblyId!.Value).SingleAsync(Cancellation);
    }

    /// <summary>
    /// Replaces the lines of the sub-assembly <paramref name="madeIngredientId"/> is made from, keeping its name and role, as
    /// the Sub-Assemblies screen's Save does: the made ingredient, and everything using it, is repriced.
    /// </summary>
    protected async Task SetRecipeLinesAsync(int madeIngredientId, IReadOnlyList<(int IngredientId, decimal Grams)> lines)
    {
        var recipeId = await RecipeIdOfAsync(madeIngredientId);
        SubAssembly recipe;
        await using (var dbContext = CreateDbContext())
        {
            recipe = await dbContext.SubAssemblies.AsNoTracking().SingleAsync(s => s.Id == recipeId, Cancellation);
        }

        await new SubAssemblyRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            recipe, [.. lines.Select(l => new RecipeLine(l.IngredientId, l.Grams))], Cancellation);
    }

    /// <summary>Saves <paramref name="productId"/>'s recipe as the Products screen's Save does (ProductRepository.SaveAsync), keeping its name.</summary>
    protected async Task SaveRecipeAsync(int productId, RecipeDraft recipe)
    {
        var repository = new TinapayanRMS.Infrastructure.Repositories.ProductRepository(CreateDbContextFactory());
        var product = (await repository.GetByIdAsync(productId, Cancellation))!;
        await repository.SaveAsync(product, recipe, packagingLink: null, packagingLines: null, costing: null, Cancellation);
    }

    /// <summary>The id of the sub-assembly <paramref name="productId"/>'s recipe uses in the role <paramref name="roleId"/>, which it has one of.</summary>
    protected async Task<int> SubAssemblyIdAsync(int productId, int roleId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.ProductSubAssemblyUsages
            .Where(u => u.ProductId == productId && u.SubAssembly!.RoleId == roleId)
            .Select(u => u.SubAssemblyId)
            .SingleAsync(Cancellation);
    }

    /// <summary>The id of <paramref name="productId"/>'s usage of <paramref name="subAssemblyId"/>, which its add-ins hang off.</summary>
    protected async Task<int> UsageIdAsync(int productId, int subAssemblyId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.ProductSubAssemblyUsages
            .Where(u => u.ProductId == productId && u.SubAssemblyId == subAssemblyId)
            .Select(u => u.Id)
            .SingleAsync(Cancellation);
    }

    /// <summary>
    /// A new product with one new sub-assembly, in the role <paramref name="roleId"/>, made of <paramref name="lines"/>
    /// (grams), used at <paramref name="weightPerPiece"/> grams a piece, saved through ProductRepository.SaveAsync, which
    /// keeps it on the Sub-Assemblies screen as "{productName} {role}" and links it.
    /// </summary>
    protected async Task<(int ProductId, int SubAssemblyId)> AddProductWithSubAssemblyAsync(
        string productName, int roleId, IReadOnlyList<RecipeLine> lines, decimal weightPerPiece = 10m)
    {
        var productId = await AddProductAsync(productName);
        await SaveRecipeAsync(productId, new RecipeDraft(
            [new NewSubAssemblyDraft(roleId, lines, UsageAuthoredField.WeightPerPiece, weightPerPiece)],
            []));
        return (productId, await SubAssemblyIdAsync(productId, roleId));
    }

    /// <summary>
    /// A sub-assembly's batch, read through its saved lines and their ingredients' buffered costs as saved now: what every
    /// recipe using it is costed from (SubAssemblyRules.CalculateTotals). Nothing stores it.
    /// </summary>
    protected async Task<(decimal TotalWeight, decimal TotalCost)> SubAssemblyTotalsAsync(int subAssemblyId)
    {
        var lines = await new SubAssemblyLineRepository(CreateDbContextFactory()).GetForSubAssembliesAsync([subAssemblyId], Cancellation);
        return SubAssemblyRules.CalculateTotals([.. lines.Select(l => (l.Grams, l.Ingredient!.BufferedCostPerBaseUnit))]);
    }

    private DbContextOptions<TinapayanRMSDbContext> CreateDbContextOptions() =>
        TinapayanRMSDbContext.CreateOptions(fixture.ConnectionString);
}
