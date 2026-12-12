using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Interfaces;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Pricing;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.RawMaterials;
using TinapayanRMS.UseCases.Tests.Fixtures;

namespace TinapayanRMS.UseCases.Tests.RawMaterials;

/// <summary>What a raw material makes up of each product's material cost, for Raw Materials' Dependents tiles.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class MaterialCostSharesTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task A_material_is_its_share_of_a_products_material_cost_wherever_it_is_in_the_recipe()
    {
        var (ensaymadaId, flourId, sugarId, syrupId) = await AddEnsaymadaAsync();
        var shares = CreateShares();

        // A batch of 100: 900 g of flour at 0.05 is 45.00, and 100 g of syrup, made from sugar at 0.09, is 9.00.
        (await shares.ReadAsync(flourId, [ensaymadaId], Cancellation))[ensaymadaId].Should().BeApproximately(45m / 54m, 0.0000001m);
        (await shares.ReadAsync(syrupId, [ensaymadaId], Cancellation))[ensaymadaId].Should().BeApproximately(9m / 54m, 0.0000001m);
        (await shares.ReadAsync(sugarId, [ensaymadaId], Cancellation))[ensaymadaId].Should().BeApproximately(9m / 54m, 0.0000001m, "sugar is in it through the syrup");
    }

    [Test]
    public async Task A_composite_is_priced_with_all_the_products_it_holds_even_those_without_the_material()
    {
        var (ensaymadaId, flourId, _, _) = await AddEnsaymadaAsync();
        var cheeseId = await AddIngredientAsync("Cheese", costPerGram: 0.10m);
        var (cheeseRollId, _) = await AddProductWithSubRecipeAsync("Cheese Roll", await RoleIdAsync("Dough"), [(cheeseId, 1000m)], weightPerPiece: 100m);
        var boxId = await new ProductRepository(CreateDbContextFactory()).SaveAsync(
            new Product { Name = "Pasalubong Box", IsComposite = true },
            new RecipeDraft([], []) { Components = [(ensaymadaId, 2), (cheeseRollId, 1)] },
            null,
            null,
            null,
            Cancellation);

        // Two Ensaymada bring 2 × 0.54, 0.90 of it flour, and a Cheese Roll 10.00.
        var shares = await CreateShares().ReadAsync(flourId, [ensaymadaId, boxId], Cancellation);

        shares[boxId].Should().BeApproximately(0.90m / 11.08m, 0.0000001m);
    }

    // Its reads are one moment (IUnitOfWork.ReadSnapshotAsync). Each in a moment of its own, a made ingredient saved after the
    // materials were read comes with the BOM lines, and repricing it looks for it among the materials.
    [Test]
    public async Task A_made_ingredient_saved_between_its_reads_is_in_none_of_them()
    {
        var (ensaymadaId, flourId, _, _) = await AddEnsaymadaAsync();
        var levainRecipeId = await AddRecipeAsync("Levain Base", [(flourId, 500m)]);
        var shares = CreateShares(CreateUnitOfWork(), bomLines => new SaveBeforeRead(bomLines, () => AddLevainAsync(levainRecipeId)));

        var read = await shares.ReadAsync(flourId, [ensaymadaId], Cancellation);

        read[ensaymadaId].Should().BeApproximately(45m / 54m, 0.0000001m);
        await using var dbContext = CreateDbContext();
        (await dbContext.RawMaterials.AnyAsync(m => m.Name == "Levain", Cancellation)).Should().BeTrue("it was committed all the same");
    }

    /// <summary>A made ingredient committed at once, on a connection of the test's own, as a Save on another PC.</summary>
    private async Task AddLevainAsync(int recipeId)
    {
        await using var dbContext = CreateDbContext();
        var categoryId = await dbContext.RawMaterialCategories.Where(c => c.Type == RawMaterialCategoryType.Made).Select(c => c.Id).FirstAsync(Cancellation);
        dbContext.RawMaterials.Add(new RawMaterial
        {
            Name = "Levain",
            Type = RawMaterialType.Ingredient,
            Source = RawMaterialSource.Made,
            CategoryId = categoryId,
            WeightLossPercent = 0m,
            SubRecipeId = recipeId,
        });
        await dbContext.SaveChangesAsync(Cancellation);
    }

    /// <summary>The BOM lines as they're read, with <paramref name="save"/> committed just before each read of them all.</summary>
    private sealed class SaveBeforeRead(IIngredientBomLineRepository bomLines, Func<Task> save) : IIngredientBomLineRepository
    {
        public Task<IReadOnlyList<IngredientBomLine>> GetForIngredientAsync(int ingredientId, CancellationToken cancellationToken) =>
            bomLines.GetForIngredientAsync(ingredientId, cancellationToken);

        public async Task<IReadOnlyList<IngredientBomLine>> GetAllAsync(CancellationToken cancellationToken)
        {
            await save();
            return await bomLines.GetAllAsync(cancellationToken);
        }
    }
    /// <summary>Ensaymada: a Dough of 900 g of flour at 0.05 and 100 g of syrup made from sugar at 0.09, 10 g a piece.</summary>
    private async Task<(int ProductId, int FlourId, int SugarId, int SyrupId)> AddEnsaymadaAsync()
    {
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1);
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var sugarId = await AddIngredientAsync("Sugar", costPerGram: 0.09m);
        var syrupId = await AddMadeIngredientAsync("Syrup", [(sugarId, 1000m)]);
        var (productId, _) = await AddProductWithSubRecipeAsync("Ensaymada", doughRoleId, [(flourId, 900m), (syrupId, 100m)], weightPerPiece: 10m);
        return (productId, flourId, sugarId, syrupId);
    }

    private async Task<int> RoleIdAsync(string name)
    {
        await using var dbContext = CreateDbContext();
        return dbContext.SubRecipeRoles.Where(r => r.Name == name).Select(r => r.Id).Single();
    }

    private MaterialCostShares CreateShares(IUnitOfWork? unitOfWork = null, Func<IIngredientBomLineRepository, IIngredientBomLineRepository>? bomLines = null)
    {
        var factory = CreateDbContextFactory();
        return new MaterialCostShares(
            unitOfWork ?? CreateUnitOfWork(),
            new ProductRepository(factory),
            new RawMaterialRepository(factory),
            (bomLines ?? (real => real))(new IngredientBomLineRepository(factory)),
            new SavedProductReader(
                new PackagingLinkRepository(factory),
                new ProductSubRecipeUsageRepository(factory),
                new PackagingLineRepository(factory),
                new CostingParametersRepository(factory),
                new SubRecipeLineRepository(factory),
                new ProductRepository(factory),
                new CostingDefaultsRepository(factory),
                CreateUnitOfWork()));
    }
}
