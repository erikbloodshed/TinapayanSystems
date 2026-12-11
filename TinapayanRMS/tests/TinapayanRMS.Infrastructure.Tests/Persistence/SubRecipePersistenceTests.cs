using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Persistence;

/// <summary>
/// A product's new recipe sections are saved with it (ProductRepository.SaveAsync's recipe) as sub-recipes on the
/// Sub-Recipes screen, named after the product and their role, and linked: their lines in grams and totals, their
/// names, links from other products, and what's kept when a section or a product goes.
/// </summary>
[NotInParallel(DatabaseCollection.D)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.D)]
public class SubRecipePersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private SubRecipeRoleRepository CreateRoleRepository() => new(CreateDbContextFactory());

    private SubRecipeRepository CreateSubRecipeRepository() => new(CreateDbContextFactory());

    private SubRecipeLineRepository CreateLineRepository() => new(CreateDbContextFactory());

    private ProductSubRecipeUsageRepository CreateUsageRepository() => new(CreateDbContextFactory());

    private ProductRepository CreateProductRepository() => new(CreateDbContextFactory());

    private async Task<SubRecipe> GetSubRecipeAsync(int id)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.SubRecipes.AsNoTracking().SingleAsync(s => s.Id == id, Cancellation);
    }

    private async Task<List<string>> SubRecipeNamesAsync()
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.SubRecipes.OrderBy(s => s.Id).Select(s => s.Name).ToListAsync(Cancellation);
    }

    private static NewSubRecipeDraft New(int roleId, IReadOnlyList<RecipeLine> lines, decimal weightPerPiece = 10m, string? sectionName = null) =>
        new(roleId, lines, UsageAuthoredField.WeightPerPiece, weightPerPiece, sectionName);

    [Test]
    public async Task Saving_a_new_section_keeps_it_as_a_sub_recipe_named_after_the_product_and_its_role_and_links_it()
    {
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var sugarId = await AddIngredientAsync("Sugar", costPerGram: 0.09m);
        var productId = await AddProductAsync("Pandesal");

        await SaveRecipeAsync(productId, new RecipeDraft([New(roleId, [(flourId, 800m), (sugarId, 200m)], 50m)], []));

        var subRecipe = await GetSubRecipeAsync(await SubRecipeIdAsync(productId, roleId));
        subRecipe.Name.Should().Be("Pandesal Dough");
        (await SubRecipeTotalsAsync(subRecipe.Id)).Should().Be((1000m, 58m)); // 800*0.05 + 200*0.09
        var usage = (await CreateUsageRepository().GetForProductAsync(productId, Cancellation)).Should().ContainSingle().Subject;
        usage.SubRecipeId.Should().Be(subRecipe.Id);
        usage.AuthoredField.Should().Be(UsageAuthoredField.WeightPerPiece);
        usage.AuthoredValue.Should().Be(50m, "the piece size is the product's, on its usage");

        usage.SubRecipe!.Role!.Name.Should().Be("Dough");
        (await CreateSubRecipeRepository().GetStandaloneAsync(Cancellation)).Should().ContainSingle(s => s.Id == subRecipe.Id, "it's on the Sub-Recipes screen");
        (await CreateSubRecipeRepository().GetStandaloneLinkedByAsync(Cancellation))[subRecipe.Id]
            .Select(p => p.Name).Should().Equal("Pandesal");
    }

    [Test]
    public async Task A_usage_can_store_a_typed_yield_instead_of_a_weight_per_piece()
    {
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var productId = await AddProductAsync("Pandesal");

        await SaveRecipeAsync(productId, new RecipeDraft(
            [new NewSubRecipeDraft(roleId, [(flourId, 1200m)], UsageAuthoredField.Yield, 24m)], []));

        var usage = (await CreateUsageRepository().GetForProductAsync(productId, Cancellation)).Should().ContainSingle().Subject;
        usage.AuthoredField.Should().Be(UsageAuthoredField.Yield);
        usage.AuthoredValue.Should().Be(24m);
    }

    [Test]
    public async Task A_sections_own_name_goes_after_the_product_and_role_unless_it_is_just_the_roles()
    {
        var doughRoleId = await AddRoleAsync("Dough");
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var flourId = await AddIngredientAsync("Flour");
        var sugarId = await AddIngredientAsync("Sugar");
        var productId = await AddProductAsync("Cheese Roll");

        await SaveRecipeAsync(productId, new RecipeDraft(
            [New(doughRoleId, [(flourId, 1000m)], sectionName: "dough"), New(fillingRoleId, [(sugarId, 100m)], sectionName: " Cheese ")], []));

        (await SubRecipeNamesAsync()).Should().Equal("Cheese Roll Dough", "Cheese Roll Filling: Cheese");
    }

    [Test]
    public async Task A_name_already_taken_gets_the_next_number_among_every_sub_recipe_and_this_saves_own()
    {
        var fillingRoleId = await AddRoleAsync("Filling");
        var sugarId = await AddIngredientAsync("Sugar");
        var milkId = await AddIngredientAsync("Milk");
        var productId = await AddProductAsync("Ensaymada");
        await SaveRecipeAsync(productId, new RecipeDraft([New(fillingRoleId, [(sugarId, 100m)])], []));
        var firstId = await SubRecipeIdAsync(productId, fillingRoleId);

        // Make a Copy of it, then another section going by the role's own name: both would be "Ensaymada Filling".
        await SaveRecipeAsync(productId, new RecipeDraft(
            [New(fillingRoleId, [(sugarId, 100m), (milkId, 50m)]), New(fillingRoleId, [(milkId, 80m)], sectionName: "Filling")], []));

        (await SubRecipeNamesAsync()).Should().Equal("Ensaymada Filling", "Ensaymada Filling 2", "Ensaymada Filling 3");
        (await GetSubRecipeAsync(firstId)).Name.Should().Be("Ensaymada Filling", "the one the recipe no longer uses is kept as it was");
    }

    [Test]
    public async Task A_section_left_out_of_the_recipe_leaves_its_sub_recipe_and_lines_on_the_Sub_Recipes_screen()
    {
        var roleId = await AddRoleAsync("Filling");
        var sugarId = await AddIngredientAsync("Sugar");
        var (productId, custardId) = await AddProductWithSubRecipeAsync("Ensaymada", roleId, [(sugarId, 100m)]);

        await SaveRecipeAsync(productId, new RecipeDraft([], []));

        await using var dbContext = CreateDbContext();
        (await dbContext.SubRecipes.AnyAsync(s => s.Id == custardId, Cancellation)).Should().BeTrue();
        (await dbContext.SubRecipeLines.AnyAsync(l => l.SubRecipeId == custardId, Cancellation)).Should().BeTrue();
        (await dbContext.ProductSubRecipeUsages.AnyAsync(Cancellation)).Should().BeFalse();
    }

    [Test]
    public async Task Another_product_can_link_a_sub_recipe_at_its_own_piece_size()
    {
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var (_, doughId) = await AddProductWithSubRecipeAsync("Ensaymada Big", roleId, [(flourId, 1000m)], weightPerPiece: 60m);
        var smallId = await AddProductAsync("Ensaymada Small");

        await SaveRecipeAsync(smallId, new RecipeDraft([], [new LinkedUsageDraft(doughId, UsageAuthoredField.WeightPerPiece, 30m)]));

        var usage = (await CreateUsageRepository().GetForProductAsync(smallId, Cancellation)).Should().ContainSingle().Subject;
        usage.SubRecipeId.Should().Be(doughId);
        usage.AuthoredValue.Should().Be(30m);
        usage.SubRecipe!.Name.Should().Be("Ensaymada Big Dough");
        (await CreateSubRecipeRepository().GetStandaloneLinkedByAsync(Cancellation))[doughId]
            .Select(p => p.Name).Should().Equal("Ensaymada Big", "Ensaymada Small");
    }

    [Test]
    public async Task Linking_a_nonexistent_sub_recipe_is_rejected()
    {
        var productId = await AddProductAsync("Pandesal");

        var act = () => SaveRecipeAsync(productId, new RecipeDraft([], [new LinkedUsageDraft(999_999, UsageAuthoredField.WeightPerPiece, 10m)]));

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task A_recipe_can_have_several_sub_recipes_in_one_role_new_and_linked_told_apart_by_name()
    {
        var doughRoleId = await AddRoleAsync("Dough");
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var flourId = await AddIngredientAsync("Flour");
        var sugarId = await AddIngredientAsync("Sugar");
        var (_, sweetDoughId) = await AddProductWithSubRecipeAsync("Ensaymada", doughRoleId, [(flourId, 1000m)]);
        var productId = await AddProductAsync("Pandesal");

        var twoUnnamed = () => SaveRecipeAsync(productId, new RecipeDraft(
            [New(fillingRoleId, [(sugarId, 100m)]), New(fillingRoleId, [(sugarId, 200m)])], []));
        var oneNameTwice = () => SaveRecipeAsync(productId, new RecipeDraft(
            [New(fillingRoleId, [(sugarId, 100m)], sectionName: "Ube"), New(fillingRoleId, [(sugarId, 200m)], sectionName: "ube")], []));

        await twoUnnamed.Should().ThrowAsync<BusinessRuleException>().WithMessage("This recipe has more than one Filling without a name*");
        await oneNameTwice.Should().ThrowAsync<BusinessRuleException>().WithMessage("This recipe has two Filling sub-recipes called Ube*");

        // A new Dough beside Ensaymada's, which goes by its name; and an unnamed Filling beside one named Cheese.
        await SaveRecipeAsync(productId, new RecipeDraft(
            [
                New(doughRoleId, [(flourId, 100m)]),
                New(fillingRoleId, [(sugarId, 100m)]),
                New(fillingRoleId, [(sugarId, 200m)], sectionName: " Cheese "),
            ],
            [new LinkedUsageDraft(sweetDoughId, UsageAuthoredField.WeightPerPiece, 30m)]));

        (await SubRecipeNamesAsync()).Should().Equal("Ensaymada Dough", "Pandesal Dough", "Pandesal Filling", "Pandesal Filling: Cheese");
        await using var dbContext = CreateDbContext();
        (await dbContext.ProductSubRecipeUsages.CountAsync(u => u.ProductId == productId, Cancellation)).Should().Be(4);
    }

    [Test]
    public async Task A_linked_section_saved_from_this_product_goes_by_its_own_name_there()
    {
        var fillingRoleId = await AddRoleAsync("Filling");
        var sugarId = await AddIngredientAsync("Sugar");
        var productId = await AddProductAsync("Pandesal");
        await SaveRecipeAsync(productId, new RecipeDraft([New(fillingRoleId, [(sugarId, 100m)], sectionName: "Ube")], []));
        var ubeId = await SubRecipeIdAsync(productId, fillingRoleId);

        // "Pandesal Filling: Ube" reads "Filling: Ube" in Pandesal, so a new Filling can't be called Ube too.
        var act = () => SaveRecipeAsync(productId, new RecipeDraft(
            [New(fillingRoleId, [(sugarId, 200m)], sectionName: "Ube")], [new LinkedUsageDraft(ubeId, UsageAuthoredField.WeightPerPiece, 10m)]));

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("This recipe has two Filling sub-recipes called Ube*");
    }

    [Test]
    public async Task Moving_a_sub_recipe_to_a_role_where_a_product_linking_it_has_one_by_its_name_is_refused()
    {
        var doughRoleId = await AddRoleAsync("Dough");
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2);
        var flourId = await AddIngredientAsync("Flour");
        var sugarId = await AddIngredientAsync("Sugar");
        var (_, doughId) = await AddProductWithSubRecipeAsync("Ensaymada Big", doughRoleId, [(flourId, 1000m)]);
        var smallId = await AddProductAsync("Ensaymada Small");
        await SaveRecipeAsync(smallId, new RecipeDraft(
            [New(fillingRoleId, [(sugarId, 100m)], sectionName: "Ube")], [new LinkedUsageDraft(doughId, UsageAuthoredField.WeightPerPiece, 30m)]));

        // Ensaymada Small's own Filling reads "Filling: Ube" there.
        var act = () => CreateSubRecipeRepository().SaveStandaloneAsync(new SubRecipe { Id = doughId, Name = "Ube", RoleId = fillingRoleId }, [(flourId, 1000m)], Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("Ensaymada Small, which links this sub-recipe, has two Filling sub-recipes called Ube*");
        (await GetSubRecipeAsync(doughId)).RoleId.Should().Be(doughRoleId);

        await CreateSubRecipeRepository().SaveStandaloneAsync(new SubRecipe { Id = doughId, Name = "Ube Dough", RoleId = fillingRoleId }, [(flourId, 1000m)], Cancellation);
        (await GetSubRecipeAsync(doughId)).RoleId.Should().Be(fillingRoleId);
    }

    [Test]
    public async Task A_packaging_material_on_a_line_is_rejected_and_nothing_is_saved()
    {
        var roleId = await AddRoleAsync("Filling");
        var sugarId = await AddIngredientAsync("Sugar");
        var (productId, custardId) = await AddProductWithSubRecipeAsync("Ensaymada", roleId, [(sugarId, 100m)]);
        var pieceId = await SeedUnitOfMeasureAsync("piece", "pc");
        int boxId;
        await using (var dbContext = CreateDbContext())
        {
            var category = await dbContext.RawMaterialCategories.SingleAsync(Cancellation);
            var box = new RawMaterial { Type = RawMaterialType.Packaging, Name = "Cake Box", CategoryId = category.Id, BaseUnitId = pieceId };
            dbContext.RawMaterials.Add(box);
            await dbContext.SaveChangesAsync(Cancellation);
            boxId = box.Id;
        }

        var act = () => SaveRecipeAsync(productId, new RecipeDraft([New(roleId, [(sugarId, 100m), (boxId, 1m)])], []));

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("'Cake Box' is packaging*");
        (await SubRecipeNamesAsync()).Should().Equal(["Ensaymada Filling"], "a rejected save rolls back the sub-recipe it was making");
        (await CreateUsageRepository().GetForProductAsync(productId, Cancellation)).Should().ContainSingle(u => u.SubRecipeId == custardId);
    }

    [Test]
    public async Task A_nonexistent_ingredient_is_rejected_and_nothing_is_saved()
    {
        var roleId = await AddRoleAsync("Filling");
        var sugarId = await AddIngredientAsync("Sugar", costPerGram: 0.09m);
        var (productId, custardId) = await AddProductWithSubRecipeAsync("Ensaymada", roleId, [(sugarId, 100m)]);

        var act = () => SaveRecipeAsync(productId, new RecipeDraft([New(roleId, [(sugarId, 50m), (999_999, 50m)])], []));

        await act.Should().ThrowAsync<BusinessRuleException>();
        (await SubRecipeNamesAsync()).Should().Equal("Ensaymada Filling");
        (await CreateUsageRepository().GetForProductAsync(productId, Cancellation)).Should().ContainSingle(u => u.SubRecipeId == custardId);
    }

    [Test]
    public async Task A_later_part_of_the_save_failing_rolls_back_the_sub_recipe_a_new_section_made()
    {
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour");
        var productId = await AddProductAsync("Pandesal");
        var repository = CreateProductRepository();
        var product = (await repository.GetByIdAsync(productId, Cancellation))!;

        var act = () => repository.SaveAsync(
            product,
            new RecipeDraft([New(roleId, [(flourId, 1000m)])], []),
            packagingLink: null,
            packagingLines: null,
            new CostingParameters { LaborPercent = -1m },
            Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>().WithMessage("*can't be negative*");
        (await SubRecipeNamesAsync()).Should().BeEmpty();
    }

    [Test]
    public async Task Renaming_the_product_leaves_the_names_of_its_sub_recipes_alone()
    {
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour");
        var (productId, doughId) = await AddProductWithSubRecipeAsync("Pandesal", roleId, [(flourId, 1000m)]);
        var repository = CreateProductRepository();
        var product = (await repository.GetByIdAsync(productId, Cancellation))!;
        product.Name = "Pan de Sal";

        await repository.UpdateAsync(product, Cancellation);

        (await GetSubRecipeAsync(doughId)).Name.Should().Be("Pandesal Dough");
    }

    [Test]
    public async Task A_renamed_product_names_the_sections_it_saves_with_the_rename_by_its_new_name()
    {
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour");
        var productId = await AddProductAsync("Pandesal");
        var repository = CreateProductRepository();
        var product = (await repository.GetByIdAsync(productId, Cancellation))!;
        product.Name = "Pan de Sal";

        await repository.SaveAsync(product, new RecipeDraft([New(roleId, [(flourId, 1000m)])], []), null, null, null, Cancellation);

        (await SubRecipeNamesAsync()).Should().Equal("Pan de Sal Dough");
    }

    [Test]
    public async Task GetForSubRecipesAsync_returns_the_lines_of_only_the_sub_recipes_asked_for()
    {
        var fillingRoleId = await AddRoleAsync("Filling");
        var toppingRoleId = await AddRoleAsync("Topping", sortOrder: 2);
        var finishingRoleId = await AddRoleAsync("Finishing", sortOrder: 3);
        var sugarId = await AddIngredientAsync("Sugar");
        var milkId = await AddIngredientAsync("Milk");
        var productId = await AddProductAsync("Ensaymada");
        await SaveRecipeAsync(productId, new RecipeDraft(
        [
            New(fillingRoleId, [(sugarId, 60m), (milkId, 50m)]),
            New(toppingRoleId, [(milkId, 200m)]),
            New(finishingRoleId, [(sugarId, 10m)]),
        ], []));
        var custardId = await SubRecipeIdAsync(productId, fillingRoleId);
        var ubeId = await SubRecipeIdAsync(productId, toppingRoleId);

        var lines = await CreateLineRepository().GetForSubRecipesAsync([custardId, ubeId], Cancellation);

        lines.Select(l => l.SubRecipeId).Should().BeEquivalentTo(new[] { custardId, custardId, ubeId });
        lines.Should().OnlyContain(l => l.Ingredient != null, "a product's recipe shows each line's ingredient");
        (await CreateLineRepository().GetForSubRecipesAsync([], Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task GetLinkableAsync_returns_sub_recipes_with_lines_by_name_with_their_role()
    {
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour");
        await AddProductWithSubRecipeAsync("Pandesal", roleId, [(flourId, 800m)]);
        await AddProductWithSubRecipeAsync("Ensaymada", roleId, [(flourId, 1000m)]);

        var linkable = await CreateSubRecipeRepository().GetLinkableAsync(Cancellation);

        linkable.Select(s => (s.Name, s.Role!.Name)).Should().Equal(("Ensaymada Dough", "Dough"), ("Pandesal Dough", "Dough"));
    }

    [Test]
    public async Task GetByIdsAsync_returns_the_sub_recipes_with_their_role()
    {
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour");
        var (_, doughId) = await AddProductWithSubRecipeAsync("Ensaymada", roleId, [(flourId, 1000m)]);

        var subRecipe = (await CreateSubRecipeRepository().GetByIdsAsync([doughId], Cancellation)).Should().ContainSingle().Subject;

        subRecipe.Name.Should().Be("Ensaymada Dough");
        subRecipe.Role!.Name.Should().Be("Dough");
        (await CreateSubRecipeRepository().GetByIdsAsync([], Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task Deleting_a_product_permanently_keeps_the_sub_recipes_it_used_and_their_lines()
    {
        var roleId = await AddRoleAsync("Filling");
        var sugarId = await AddIngredientAsync("Sugar");
        var (productId, custardId) = await AddProductWithSubRecipeAsync("Ensaymada", roleId, [(sugarId, 100m)]);

        await CreateProductRepository().DeletePermanentlyAsync(productId, Cancellation);

        await using var dbContext = CreateDbContext();
        (await dbContext.SubRecipes.AnyAsync(s => s.Id == custardId, Cancellation)).Should().BeTrue();
        (await dbContext.SubRecipeLines.AnyAsync(l => l.SubRecipeId == custardId, Cancellation)).Should().BeTrue();
        (await dbContext.ProductSubRecipeUsages.AnyAsync(Cancellation)).Should().BeFalse();
    }

    [Test]
    public async Task Deleting_a_product_permanently_leaves_another_product_linking_its_sub_recipe_as_it_was()
    {
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour");
        var (bigId, doughId) = await AddProductWithSubRecipeAsync("Ensaymada Big", roleId, [(flourId, 1000m)]);
        var smallId = await AddProductAsync("Ensaymada Small");
        await SaveRecipeAsync(smallId, new RecipeDraft([], [new LinkedUsageDraft(doughId, UsageAuthoredField.WeightPerPiece, 30m)]));

        await CreateProductRepository().DeletePermanentlyAsync(bigId, Cancellation);

        (await CreateProductRepository().GetByIdAsync(bigId, Cancellation)).Should().BeNull();
        (await CreateUsageRepository().GetForProductAsync(smallId, Cancellation)).Should().ContainSingle(u => u.SubRecipeId == doughId);
    }

    [Test]
    public async Task Deleting_an_ingredient_that_is_in_use_by_a_sub_recipe_is_blocked()
    {
        var roleId = await AddRoleAsync("Filling");
        var sugarId = await AddIngredientAsync("Sugar");
        await AddProductWithSubRecipeAsync("Ensaymada", roleId, [(sugarId, 100m)]);

        await using var dbContext = CreateDbContext();
        var act = () => dbContext.RawMaterials.Where(i => i.Id == sugarId).ExecuteDeleteAsync(Cancellation);

        await act.Should().ThrowAsync<Npgsql.PostgresException>();
    }

    [Test]
    public async Task Deleting_a_role_that_is_in_use_by_a_sub_recipe_is_blocked()
    {
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour");
        await AddProductWithSubRecipeAsync("Pandesal", roleId, [(flourId, 100m)]);

        var act = () => CreateRoleRepository().DeleteAsync(roleId, Cancellation);

        // ExecuteDeleteAsync issues a raw DELETE outside EF Core's change tracker, so an
        // FK violation surfaces as the driver's own PostgresException, not a DbUpdateException.
        await act.Should().ThrowAsync<Npgsql.PostgresException>();
    }

    [Test]
    public async Task Deleting_an_unused_role_succeeds()
    {
        var roleId = await AddRoleAsync("Dough");

        await CreateRoleRepository().DeleteAsync(roleId, Cancellation);

        (await CreateRoleRepository().GetAllAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task SubRecipeRoleRepository_UpdateAsync_rejects_a_nonexistent_role()
    {
        var act = () => CreateRoleRepository().UpdateAsync(new SubRecipeRole { Id = 999_999, Name = "Ghost", SortOrder = 1 }, Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>();
    }

    [Test]
    public async Task SubRecipeRoleRepository_UpdateAsync_renames_a_role_and_keeps_its_place()
    {
        var roleId = await AddRoleAsync("Dough", sortOrder: 1);
        var roleRepository = CreateRoleRepository();

        await roleRepository.UpdateAsync(new SubRecipeRole { Id = roleId, Name = "Sourdough", SortOrder = 9 }, Cancellation);

        var updated = (await roleRepository.GetAllAsync(Cancellation)).Should().ContainSingle().Subject;
        updated.Name.Should().Be("Sourdough");
        updated.SortOrder.Should().Be(1, "only ReorderAsync, the Roles table's Save, changes a role's place");
    }

    [Test]
    public async Task SubRecipeRoleRepository_AddAsync_puts_a_new_role_last()
    {
        await AddRoleAsync("Dough", sortOrder: 1);
        await AddRoleAsync("Filling", sortOrder: 4);
        var roleRepository = CreateRoleRepository();

        await roleRepository.AddAsync(new SubRecipeRole { Name = "Glaze", SortOrder = 2 }, Cancellation);

        var all = await roleRepository.GetAllAsync(Cancellation);
        all.Select(r => (r.Name, r.SortOrder)).Should().Equal(("Dough", 1), ("Filling", 4), ("Glaze", 5));
    }

    [Test]
    public async Task SubRecipeRoleRepository_AddAsync_numbers_the_first_role_1()
    {
        await CreateRoleRepository().AddAsync(new SubRecipeRole { Name = "Glaze" }, Cancellation);

        (await CreateRoleRepository().GetAllAsync(Cancellation)).Should().ContainSingle().Which.SortOrder.Should().Be(1);
    }

    [Test]
    public async Task SubRecipeRoleRepository_ReorderAsync_numbers_the_roles_in_the_order_given()
    {
        var doughId = await AddRoleAsync("Dough", sortOrder: 2);
        var fillingId = await AddRoleAsync("Filling", sortOrder: 5);
        var toppingId = await AddRoleAsync("Topping", sortOrder: 9);
        var roleRepository = CreateRoleRepository();

        await roleRepository.ReorderAsync([toppingId, doughId, fillingId], Cancellation);

        (await roleRepository.GetAllAsync(Cancellation)).Select(r => (r.Name, r.SortOrder))
            .Should().Equal(("Topping", 1), ("Dough", 2), ("Filling", 3));
    }

    [Test]
    public async Task SubRecipeRoleRepository_ReorderAsync_puts_a_role_not_given_after_the_others_in_its_own_order()
    {
        var doughId = await AddRoleAsync("Dough", sortOrder: 1);
        await AddRoleAsync("Filling", sortOrder: 2);
        await AddRoleAsync("Glaze", sortOrder: 3);
        var toppingId = await AddRoleAsync("Topping", sortOrder: 4);
        var roleRepository = CreateRoleRepository();

        await roleRepository.ReorderAsync([toppingId, doughId], Cancellation);

        (await roleRepository.GetAllAsync(Cancellation)).Select(r => (r.Name, r.SortOrder))
            .Should().Equal(("Topping", 1), ("Dough", 2), ("Filling", 3), ("Glaze", 4));
    }

    [Test]
    public async Task Deleting_a_role_numbers_the_rest_again_without_a_gap()
    {
        await AddRoleAsync("Dough", sortOrder: 1);
        var fillingId = await AddRoleAsync("Filling", sortOrder: 2);
        await AddRoleAsync("Topping", sortOrder: 3);
        var roleRepository = CreateRoleRepository();

        await roleRepository.DeleteAsync(fillingId, Cancellation);

        (await roleRepository.GetAllAsync(Cancellation)).Select(r => (r.Name, r.SortOrder))
            .Should().Equal(("Dough", 1), ("Topping", 2));
    }
}
