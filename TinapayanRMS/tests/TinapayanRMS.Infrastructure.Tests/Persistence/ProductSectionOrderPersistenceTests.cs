using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Persistence;

/// <summary>
/// A section's place among its role's (ProductSubRecipeUsage.SortOrder, a tab dragged on the Products screen), as the
/// recipe's Save writes it, carried by Clone and Create Variant, and cleared when the Sub-Recipes screen moves a linked
/// one to another role.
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
                new NewSubRecipeDraft(fillingRoleId, [(ubeId, 200m)], UsageAuthoredField.WeightPerPiece, 10m, SectionName: "Ube") { SortOrder = 2 },
                new NewSubRecipeDraft(fillingRoleId, [(cheeseId, 100m)], UsageAuthoredField.WeightPerPiece, 5m, SectionName: "Cheese") { SortOrder = 1 },
            ],
            []));

        var cloneId = await new ProductCloner(CreateDbContextFactory()).CloneAsync(productId, "Ensaymada Copy", Cancellation);
        var variantId = await new ProductCloner(CreateDbContextFactory()).CreateVariantAsync(productId, "Ensaymada Small", Cancellation);

        await using var dbContext = CreateDbContext();
        var places = await dbContext.ProductSubRecipeUsages
            .Select(u => new { u.ProductId, u.SortOrder, Ingredient = dbContext.SubRecipeLines.First(l => l.SubRecipeId == u.SubRecipeId).IngredientId })
            .ToListAsync(Cancellation);
        foreach (var id in new[] { productId, cloneId, variantId })
        {
            places.Where(p => p.ProductId == id).OrderBy(p => p.SortOrder).Select(p => p.Ingredient).Should().Equal([cheeseId, ubeId], $"product {id} keeps Cheese before Ube");
        }
    }

    [Test]
    public async Task A_linked_section_moved_to_another_role_on_Sub_Recipes_loses_its_place()
    {
        var ubeId = await AddIngredientAsync("Ube Halaya", costPerGram: 0.2m);
        var cheeseId = await AddIngredientAsync("Cheese", costPerGram: 0.3m);
        var ubeFillingId = await AddRecipeAsync("Ube Filling", [(ubeId, 200m)]);
        var cheeseFillingId = await AddRecipeAsync("Cheese Filling", [(cheeseId, 100m)]);
        var toppingRoleId = await AddRoleAsync("Topping", sortOrder: 3);
        var productId = await AddProductAsync("Ensaymada");
        await SaveRecipeAsync(productId, new RecipeDraft(
            [],
            [
                new LinkedUsageDraft(ubeFillingId, UsageAuthoredField.WeightPerPiece, 10m) { SortOrder = 2 },
                new LinkedUsageDraft(cheeseFillingId, UsageAuthoredField.WeightPerPiece, 5m) { SortOrder = 1 },
            ]));
        var repository = new SubRecipeRepository(CreateDbContextFactory());

        await repository.MoveAsync([new SubRecipeMove(cheeseFillingId, toppingRoleId)], Cancellation);
        await using (var dbContext = CreateDbContext())
        {
            var cheese = await dbContext.SubRecipes.AsNoTracking().SingleAsync(s => s.Id == cheeseFillingId, Cancellation);
            await repository.SaveStandaloneAsync(new SubRecipe { Id = ubeFillingId, Name = "Ube Filling", RoleId = toppingRoleId }, [new RecipeLine(ubeId, 200m)], Cancellation);
            cheese.RoleId.Should().Be(toppingRoleId);
        }

        await using var check = CreateDbContext();
        (await check.ProductSubRecipeUsages.Where(u => u.ProductId == productId).Select(u => u.SortOrder).ToListAsync(Cancellation))
            .Should().OnlyContain(place => place == 0, "a place is among the old role's sections, so in the new one each goes last");
    }
}
