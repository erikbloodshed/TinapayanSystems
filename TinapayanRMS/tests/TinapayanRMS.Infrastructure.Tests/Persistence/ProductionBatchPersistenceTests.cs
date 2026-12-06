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
/// Saved batches (ProductionBatchRepository): written and read back with their members, each member using the batch's
/// recipe and in one saved batch of it at most, the recipe fixed, a save since refused, and what deleting a product, a made
/// ingredient or the recipe does to them.
/// </summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public class ProductionBatchPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private ProductionBatchRepository Batches => new(CreateDbContextFactory());

    private static ProductionBatchMember ProductMember(int productId) => new() { ProductId = productId };

    private static ProductionBatchMember MadeMember(int madeIngredientId) => new() { MadeIngredientId = madeIngredientId };

    /// <summary>Sweet Dough on Sub-Recipes, and two products linking it, Ube Pandesal with an add-in.</summary>
    private async Task<(int DoughId, int PandesalId, int UbePandesalId)> AddDoughAndProductsAsync()
    {
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var ubeId = await AddIngredientAsync("Ube Flavour", costPerGram: 0.8m);
        var doughId = await AddRecipeAsync("Sweet Dough", [(flourId, 1700m)]);
        var pandesalId = await AddProductAsync("Pandesal");
        await SaveRecipeAsync(pandesalId, new RecipeDraft([], [new LinkedUsageDraft(doughId, UsageAuthoredField.WeightPerPiece, 30m)]));
        var ubePandesalId = await AddProductAsync("Ube Pandesal");
        await SaveRecipeAsync(ubePandesalId, new RecipeDraft([], [new LinkedUsageDraft(doughId, UsageAuthoredField.WeightPerPiece, 30m) { AddIns = [new AddInLine(ubeId, 20m)] }]));
        return (doughId, pandesalId, ubePandesalId);
    }

    private async Task<int> BatchCountAsync()
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.ProductionBatches.CountAsync(Cancellation);
    }

    [Test]
    public async Task A_batch_is_read_back_with_its_members_in_order_and_saving_it_again_replaces_them()
    {
        var (doughId, pandesalId, ubePandesalId) = await AddDoughAndProductsAsync();
        var batch = new ProductionBatch
        {
            Name = "  Morning Sweet Dough ",
            SubRecipeId = doughId,
            Multiplier = 2.5m,
            Members = [ProductMember(ubePandesalId), ProductMember(pandesalId)],
        };

        await Batches.SaveAsync(batch, openedSavedAt: null, Cancellation);

        batch.Id.Should().BePositive();
        batch.UpdatedAt.Should().NotBeNull();
        var read = (await Batches.GetAllAsync(Cancellation)).Should().ContainSingle().Subject;
        read.Name.Should().Be("Morning Sweet Dough");
        read.SubRecipeId.Should().Be(doughId);
        read.Multiplier.Should().Be(2.5m);
        read.UpdatedAt.Should().Be(batch.UpdatedAt);
        read.Members.Select(m => m.ProductId).Should().Equal(ubePandesalId, pandesalId);

        var again = new ProductionBatch { Id = batch.Id, Name = "Sweet Dough x3", SubRecipeId = doughId, Multiplier = 3m, Members = [ProductMember(pandesalId)] };
        await Batches.SaveAsync(again, SavedVersionRules.OpenedAs(read.UpdatedAt), Cancellation);

        var reread = (await Batches.GetAllAsync(Cancellation)).Should().ContainSingle().Subject;
        reread.Name.Should().Be("Sweet Dough x3");
        reread.Multiplier.Should().Be(3m);
        reread.Members.Select(m => m.ProductId).Should().Equal(pandesalId);
        await using var dbContext = CreateDbContext();
        (await dbContext.ProductionBatchMembers.CountAsync(Cancellation)).Should().Be(1, "the old members are gone");
    }

    [Test]
    public async Task A_made_ingredient_made_from_the_recipe_can_share_it()
    {
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var premixId = await AddMadeIngredientAsync("Dry Premix", [(flourId, 1000m)]);
        var batch = new ProductionBatch { Name = "Premix", SubRecipeId = await RecipeIdOfAsync(premixId), Members = [MadeMember(premixId)] };

        await Batches.SaveAsync(batch, openedSavedAt: null, Cancellation);

        (await Batches.GetAllAsync(Cancellation)).Single().Members.Single().MadeIngredientId.Should().Be(premixId);
    }

    [Test]
    public async Task A_member_that_doesn_t_use_the_recipe_is_refused()
    {
        var (doughId, pandesalId, _) = await AddDoughAndProductsAsync();
        var flourId = await AddIngredientAsync("Rye", costPerGram: 0.05m);
        var otherId = await AddRecipeAsync("Rye Dough", [(flourId, 1000m)]);
        var premixId = await AddMadeIngredientAsync("Dry Premix", [(flourId, 1000m)]);
        var spanishBreadId = await AddProductAsync("Spanish Bread");
        await SaveRecipeAsync(spanishBreadId, new RecipeDraft([], [new LinkedUsageDraft(otherId, UsageAuthoredField.WeightPerPiece, 40m)]));
        await new ProductRepository(CreateDbContextFactory()).DeleteAsync(pandesalId, Cancellation);

        var otherRecipe = () => Batches.SaveAsync(new ProductionBatch { Name = "A", SubRecipeId = doughId, Members = [ProductMember(spanishBreadId)] }, null, Cancellation);
        var deleted = () => Batches.SaveAsync(new ProductionBatch { Name = "B", SubRecipeId = doughId, Members = [ProductMember(pandesalId)] }, null, Cancellation);
        var madeFromAnother = () => Batches.SaveAsync(new ProductionBatch { Name = "C", SubRecipeId = doughId, Members = [MadeMember(premixId)] }, null, Cancellation);

        await otherRecipe.Should().ThrowAsync<BusinessRuleException>().WithMessage(ProductionBatchRules.NotUsedByText("Spanish Bread", "Sweet Dough"));
        await deleted.Should().ThrowAsync<BusinessRuleException>().WithMessage(ProductionBatchRules.NotUsedByText("Pandesal", "Sweet Dough"));
        await madeFromAnother.Should().ThrowAsync<BusinessRuleException>().WithMessage(ProductionBatchRules.NotUsedByText("Dry Premix", "Sweet Dough"));
        (await BatchCountAsync()).Should().Be(0);
    }

    [Test]
    public async Task A_member_is_in_one_saved_batch_of_the_recipe_at_most()
    {
        var (doughId, pandesalId, ubePandesalId) = await AddDoughAndProductsAsync();
        await Batches.SaveAsync(new ProductionBatch { Name = "Morning", SubRecipeId = doughId, Members = [ProductMember(pandesalId)] }, null, Cancellation);

        var again = () => Batches.SaveAsync(
            new ProductionBatch { Name = "Afternoon", SubRecipeId = doughId, Members = [ProductMember(ubePandesalId), ProductMember(pandesalId)] }, null, Cancellation);

        await again.Should().ThrowAsync<BusinessRuleException>().WithMessage(ProductionBatchRules.HeldElsewhereText("Pandesal", "Morning"));
        (await BatchCountAsync()).Should().Be(1);

        // The database holds it too, whatever a save checks.
        await using var dbContext = CreateDbContext();
        var afternoon = new ProductionBatch { Name = "Afternoon", SubRecipeId = doughId, Members = [new() { SubRecipeId = doughId, ProductId = pandesalId }] };
        dbContext.ProductionBatches.Add(afternoon);
        var write = () => dbContext.SaveChangesAsync(Cancellation);
        await write.Should().ThrowAsync<DbUpdateException>();
    }

    [Test]
    public async Task A_member_s_recipe_is_always_its_batch_s()
    {
        var (doughId, pandesalId, _) = await AddDoughAndProductsAsync();
        var otherId = await AddRecipeAsync("Rye Dough", [(await AddIngredientAsync("Rye"), 1000m)]);
        var batch = new ProductionBatch { Name = "Morning", SubRecipeId = doughId, Members = [ProductMember(pandesalId)] };
        await Batches.SaveAsync(batch, null, Cancellation);

        await using var dbContext = CreateDbContext();
        dbContext.ProductionBatchMembers.Add(new ProductionBatchMember { ProductionBatchId = batch.Id, SubRecipeId = otherId, ProductId = pandesalId });
        var write = () => dbContext.SaveChangesAsync(Cancellation);

        await write.Should().ThrowAsync<DbUpdateException>();
    }

    [Test]
    public async Task The_name_a_packaging_set_another_recipe_and_a_save_since_are_refused()
    {
        var (doughId, pandesalId, ubePandesalId) = await AddDoughAndProductsAsync();
        var morning = new ProductionBatch { Name = "Morning", SubRecipeId = doughId, Members = [ProductMember(pandesalId)] };
        await Batches.SaveAsync(morning, null, Cancellation);
        var opened = morning.UpdatedAt;
        await Batches.SaveAsync(new ProductionBatch { Id = morning.Id, Name = "Morning", SubRecipeId = doughId, Multiplier = 2m, Members = [ProductMember(pandesalId)] }, null, Cancellation);
        var otherId = await AddRecipeAsync("Rye Dough", [(await AddIngredientAsync("Rye"), 1000m)]);
        var setId = await AddPackagingSetAsync();

        var nameTaken = () => Batches.SaveAsync(new ProductionBatch { Name = "MORNING", SubRecipeId = doughId, Members = [ProductMember(ubePandesalId)] }, null, Cancellation);
        var packaging = () => Batches.SaveAsync(new ProductionBatch { Name = "Boxes", SubRecipeId = setId, Members = [ProductMember(ubePandesalId)] }, null, Cancellation);
        var moved = () => Batches.SaveAsync(new ProductionBatch { Id = morning.Id, Name = "Morning", SubRecipeId = otherId, Members = [ProductMember(pandesalId)] }, null, Cancellation);
        var savedSince = () => Batches.SaveAsync(
            new ProductionBatch { Id = morning.Id, Name = "Morning", SubRecipeId = doughId, Multiplier = 4m, Members = [ProductMember(pandesalId)] },
            SavedVersionRules.OpenedAs(opened),
            Cancellation);

        await nameTaken.Should().ThrowAsync<BusinessRuleException>().WithMessage(ProductionBatchRules.NameTakenText("MORNING"));
        await packaging.Should().ThrowAsync<BusinessRuleException>().WithMessage(ProductionBatchRules.PackagingSetText("Gift Box"));
        await moved.Should().ThrowAsync<BusinessRuleException>().WithMessage(ProductionBatchRules.SubRecipeFixedText("Morning"));
        await savedSince.Should().ThrowAsync<SavedSinceException>();
        (await Batches.GetAllAsync(Cancellation)).Single().Multiplier.Should().Be(2m, "nothing refused was written");
    }

    [Test]
    public async Task Deleting_a_product_for_good_or_a_made_ingredient_takes_it_out_of_its_batch()
    {
        var (doughId, pandesalId, ubePandesalId) = await AddDoughAndProductsAsync();
        await Batches.SaveAsync(new ProductionBatch { Name = "Morning", SubRecipeId = doughId, Members = [ProductMember(pandesalId), ProductMember(ubePandesalId)] }, null, Cancellation);
        var flourId = await AddIngredientAsync("Rye");
        var premixId = await AddMadeIngredientAsync("Dry Premix", [(flourId, 1000m)]);
        await Batches.SaveAsync(new ProductionBatch { Name = "Premix", SubRecipeId = await RecipeIdOfAsync(premixId), Members = [MadeMember(premixId)] }, null, Cancellation);

        var products = new ProductRepository(CreateDbContextFactory());
        await products.DeleteAsync(pandesalId, Cancellation);
        await products.DeletePermanentlyAsync(pandesalId, Cancellation);
        await new RawMaterialRepository(CreateDbContextFactory()).DeleteAsync(premixId, Cancellation);

        var batches = await Batches.GetAllAsync(Cancellation);
        batches.Single(b => b.Name == "Morning").Members.Select(m => m.ProductId).Should().Equal(ubePandesalId);
        batches.Single(b => b.Name == "Premix").Members.Should().BeEmpty("the batch stays, for its recipe, with nothing left sharing it");
    }

    [Test]
    public async Task A_recipe_a_batch_mixes_can_t_be_deleted_but_a_product_s_own_taken_out_of_its_recipe_takes_its_batch()
    {
        var (doughId, _, _) = await AddDoughAndProductsAsync();
        var ryeId = await AddIngredientAsync("Rye");
        var ryeDoughId = await AddRecipeAsync("Rye Dough", [(ryeId, 1000m)]);
        var ryeBreadId = await AddProductAsync("Rye Bread");
        await SaveRecipeAsync(ryeBreadId, new RecipeDraft([], [new LinkedUsageDraft(ryeDoughId, UsageAuthoredField.WeightPerPiece, 50m)]));
        await Batches.SaveAsync(new ProductionBatch { Name = "Rye", SubRecipeId = ryeDoughId, Members = [ProductMember(ryeBreadId)] }, null, Cancellation);

        // Its product takes it out of its recipe, leaving it on Sub-Recipes, linked by none: still the batch's.
        await SaveRecipeAsync(ryeBreadId, new RecipeDraft([], [new LinkedUsageDraft(doughId, UsageAuthoredField.WeightPerPiece, 50m)]));
        var delete = () => new SubRecipeRepository(CreateDbContextFactory()).DeleteStandaloneAsync(ryeDoughId, Cancellation);
        await delete.Should().ThrowAsync<BusinessRuleException>().WithMessage("Rye is a saved batch of Rye Dough, so it can't be deleted.*");

        // A product's own section, in a batch, taken out of its recipe by its Save: the batch goes with it.
        var fillingRoleId = await AddRoleAsync("Filling", sortOrder: 2, isProductOwned: true);
        var (cheeseRollId, fillingId) = await AddProductWithSubRecipeAsync("Cheese Roll", fillingRoleId, [new RecipeLine(ryeId, 200m)]);
        await Batches.SaveAsync(new ProductionBatch { Name = "Cheese Filling", SubRecipeId = fillingId, Members = [ProductMember(cheeseRollId)] }, null, Cancellation);
        await SaveRecipeAsync(cheeseRollId, new RecipeDraft([], [new LinkedUsageDraft(doughId, UsageAuthoredField.WeightPerPiece, 50m)]));

        (await Batches.GetAllAsync(Cancellation)).Select(b => b.Name).Should().Equal("Rye");
    }

    [Test]
    public async Task Deleting_a_batch_takes_its_members()
    {
        var (doughId, pandesalId, _) = await AddDoughAndProductsAsync();
        var batch = new ProductionBatch { Name = "Morning", SubRecipeId = doughId, Members = [ProductMember(pandesalId)] };
        await Batches.SaveAsync(batch, null, Cancellation);

        await Batches.DeleteAsync(batch.Id, Cancellation);
        await Batches.DeleteAsync(batch.Id, Cancellation);

        await using var dbContext = CreateDbContext();
        (await dbContext.ProductionBatches.CountAsync(Cancellation)).Should().Be(0);
        (await dbContext.ProductionBatchMembers.CountAsync(Cancellation)).Should().Be(0);
    }

    /// <summary>A packaging set, "Gift Box", in the Packaging role, inserted past the repository's checks: a batch is refused it before its lines matter.</summary>
    private async Task<int> AddPackagingSetAsync()
    {
        await using var dbContext = CreateDbContext();
        var roleId = await dbContext.SubRecipeRoles.Where(r => r.IsPackaging).Select(r => r.Id).FirstOrDefaultAsync(Cancellation);
        if (roleId == 0)
        {
            roleId = await AddRoleAsync("Packaging", sortOrder: 9, isPackaging: true);
        }

        var set = new SubRecipe { Name = "Gift Box", RoleId = roleId };
        dbContext.SubRecipes.Add(set);
        await dbContext.SaveChangesAsync(Cancellation);
        return set.Id;
    }
}
