using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Persistence;

/// <summary>
/// A section's place among its role's (ProductSubAssemblyUsage.SortOrder, a tab dragged on the Products screen), as the
/// recipe's Save writes it, and carried by Clone and Create Variant.
/// </summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public class ProductSectionOrderPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task Sections_places_save_and_a_clone_and_a_variant_keep_them()
    {
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2, isProductOwned: true);
        var ubeId = await AddIngredientAsync("Ube Halaya", costPerGram: 0.2m);
        var cheeseId = await AddIngredientAsync("Cheese", costPerGram: 0.3m);
        var productId = await AddProductAsync("Ensaymada");
        await SaveRecipeAsync(productId, new RecipeDraft(
            [
                new NewSubAssemblyDraft(fillingRoleId, [(ubeId, 200m)], UsageAuthoredField.WeightPerPiece, 10m, SectionName: "Ube") { SortOrder = 2 },
                new NewSubAssemblyDraft(fillingRoleId, [(cheeseId, 100m)], UsageAuthoredField.WeightPerPiece, 5m, SectionName: "Cheese") { SortOrder = 1 },
            ],
            []));

        var cloneId = await new ProductCloner(CreateDbContextFactory()).CloneAsync(productId, "Ensaymada Copy", Cancellation);
        var variantId = await new ProductCloner(CreateDbContextFactory()).CreateVariantAsync(productId, "Ensaymada Small", Cancellation);

        await using var dbContext = CreateDbContext();
        var places = await dbContext.ProductSubAssemblyUsages
            .Select(u => new { u.ProductId, u.SortOrder, Ingredient = dbContext.SubAssemblyLines.First(l => l.SubAssemblyId == u.SubAssemblyId).IngredientId })
            .ToListAsync(Cancellation);
        foreach (var id in new[] { productId, cloneId, variantId })
        {
            places.Where(p => p.ProductId == id).OrderBy(p => p.SortOrder).Select(p => p.Ingredient).Should().Equal([cheeseId, ubeId], $"product {id} keeps Cheese before Ube");
        }
    }
}
