using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Batches;
using TinapayanRMS.UseCases.Tests.Fixtures;

namespace TinapayanRMS.UseCases.Tests.Batches;

/// <summary>
/// What Batches' Saved tab reads and writes: the saved batches laid out from what's saved, the recipes a batch can be of
/// with the batch holding each use, a member gone stale or deleted, and the editor's saves and deletes.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ProductionBatchQueriesTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private ProductionBatchQueries CreateQueries()
    {
        var factory = CreateDbContextFactory();
        return new(CreateUnitOfWork(), BatchQueriesTests.CreateReader(factory), new ProductionBatchRepository(factory), new ProductRepository(factory));
    }

    private ProductionBatchEditor CreateEditor() => new(new ProductionBatchRepository(CreateDbContextFactory()));

    private static RecordRef Product(int id) => new(RecordKind.Products, id);

    /// <summary>Sweet Dough (Flour in Dry, Water in Wet), Pandesal linking it, Ube Pandesal with Ube Flavour in Wet, and Dry Premix made from a recipe of its own.</summary>
    private async Task<(int DoughId, int PandesalId, int UbePandesalId, int PremixId, Kit Dry, Kit Wet)> AddShopAsync()
    {
        var kits = new KitRepository(CreateDbContextFactory());
        Kit dry = new() { Name = "Dry" }, wet = new() { Name = "Wet" };
        await kits.AddAsync(dry, Cancellation);
        await kits.AddAsync(wet, Cancellation);
        var flourId = await AddIngredientAsync("Flour");
        var waterId = await AddIngredientAsync("Water");
        var ubeId = await AddIngredientAsync("Ube Flavour");
        var doughId = await new SubRecipeRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            new SubRecipe { Name = "Sweet Dough", RoleId = await AddRoleAsync("Dough") },
            [new RecipeLine(flourId, 1000m, KitId: dry.Id), new RecipeLine(waterId, 700m, KitId: wet.Id)],
            Cancellation);
        var pandesalId = await AddProductAsync("Pandesal");
        await SaveRecipeAsync(pandesalId, new RecipeDraft([], [new LinkedUsageDraft(doughId, UsageAuthoredField.WeightPerPiece, 30m)]));
        var ubePandesalId = await AddProductAsync("Ube Pandesal");
        await SaveRecipeAsync(ubePandesalId, new RecipeDraft(
            [],
            [new LinkedUsageDraft(doughId, UsageAuthoredField.WeightPerPiece, 30m) { AddIns = [new AddInLine(ubeId, 20m, wet.Id)] }]));
        var premixId = await AddMadeIngredientAsync("Dry Premix", [(flourId, 500m)]);
        return (doughId, pandesalId, ubePandesalId, premixId, dry, wet);
    }

    [Test]
    public async Task A_saved_batch_is_read_with_its_recipe_and_members_and_laid_out_with_each_member_s_extras()
    {
        var (doughId, pandesalId, ubePandesalId, _, _, wet) = await AddShopAsync();
        var id = await CreateEditor().SaveAsync(
            new ProductionBatchDraft(0, "Morning Sweet Dough", doughId, 2.5m, [Product(ubePandesalId), Product(pandesalId)], null), Cancellation);

        var read = await CreateQueries().ReadAsync(Cancellation);

        var batch = read.Batches.Should().ContainSingle().Subject;
        batch.Id.Should().Be(id);
        batch.Recipe.Name.Should().Be("Sweet Dough");
        batch.Members.Select(m => m.Name).Should().Equal("Ube Pandesal", "Pandesal");
        var layout = read.LayOut(batch, count: 2m);
        layout.Kits.Select(k => (k.Kit?.Name, string.Join(", ", k.Lines.Select(l => $"{l.Line.Name} {l.Total:0}"))))
            .Should().Equal(("Dry", "Flour 5000"), ("Wet", "Water 3500"));
        layout.RecipeWeight.Should().Be(1700m);
        layout.Shares.Select(s => (s.Name, string.Join(", ", s.Extras.Select(e => $"{e.Name} {e.Grams:0} in {e.KitId}")), s.IsStale))
            .Should().Equal(("Ube Pandesal", $"Ube Flavour 20 in {wet.Id}", false), ("Pandesal", string.Empty, false));
    }

    [Test]
    public async Task Each_recipe_lists_what_uses_it_and_the_saved_batch_holding_each()
    {
        var (doughId, pandesalId, _, premixId, _, _) = await AddShopAsync();
        var morningId = await CreateEditor().SaveAsync(new ProductionBatchDraft(0, "Morning", doughId, 1m, [Product(pandesalId)], null), Cancellation);

        var read = await CreateQueries().ReadAsync(Cancellation);

        read.Recipes.Select(r => r.Recipe.Name).Should().Equal("Dry Premix Base", "Sweet Dough");
        read.Recipes.Single(r => r.Recipe.SubRecipeId == doughId).Uses.Select(u => (u.Member.Name, u.HeldById, u.HeldByName))
            .Should().Equal(("Pandesal", (int?)morningId, "Morning"), ("Ube Pandesal", null, null));
        read.Recipes.Single(r => r.Recipe.Name == "Dry Premix Base").Uses.Single().Member
            .Should().Be(new BatchMember(new RecordRef(RecordKind.RawMaterials, premixId), "Dry Premix" + BatchReader.MadeIngredientSuffix));
    }

    [Test]
    public async Task A_member_that_no_longer_uses_the_recipe_is_stale_and_a_deleted_product_says_so()
    {
        var (doughId, pandesalId, ubePandesalId, _, _, _) = await AddShopAsync();
        var otherId = await AddRecipeAsync("Rye Dough", [(await AddIngredientAsync("Rye"), 1000m)]);
        var editor = CreateEditor();
        await editor.SaveAsync(new ProductionBatchDraft(0, "Morning", doughId, 1m, [Product(pandesalId), Product(ubePandesalId)], null), Cancellation);

        await SaveRecipeAsync(pandesalId, new RecipeDraft([], [new LinkedUsageDraft(otherId, UsageAuthoredField.WeightPerPiece, 30m)]));
        await new ProductRepository(CreateDbContextFactory()).DeleteAsync(ubePandesalId, Cancellation);
        var read = await CreateQueries().ReadAsync(Cancellation);

        var batch = read.Batches.Single();
        batch.Members.Select(m => m.Name).Should().Equal("Pandesal", "Ube Pandesal (deleted)");
        read.LayOut(batch, 1m).Stale.Select(s => s.Name).Should().Equal("Pandesal", "Ube Pandesal (deleted)");
        read.Recipes.Should().NotContain(r => r.Recipe.SubRecipeId == doughId, "nothing uses it now");
    }

    [Test]
    public async Task The_editor_saves_over_a_batch_it_opened_refuses_one_saved_since_and_deletes()
    {
        var (doughId, pandesalId, ubePandesalId, _, _, _) = await AddShopAsync();
        var editor = CreateEditor();
        var id = await editor.SaveAsync(new ProductionBatchDraft(0, "Morning", doughId, 1m, [Product(pandesalId)], null), Cancellation);
        var opened = (await CreateQueries().ReadAsync(Cancellation)).Batches.Single();

        await editor.SaveAsync(new ProductionBatchDraft(id, "Morning", doughId, 2m, [Product(pandesalId), Product(ubePandesalId)], opened.UpdatedAt), Cancellation);
        var overSaved = () => editor.SaveAsync(new ProductionBatchDraft(id, "Morning", doughId, 3m, [Product(pandesalId)], opened.UpdatedAt), Cancellation);

        await overSaved.Should().ThrowAsync<SavedSinceException>();
        var saved = (await CreateQueries().ReadAsync(Cancellation)).Batches.Single();
        saved.Multiplier.Should().Be(2m);
        saved.Members.Should().HaveCount(2);

        await editor.DeleteAsync(id, Cancellation);
        (await CreateQueries().ReadAsync(Cancellation)).Batches.Should().BeEmpty();
    }
}
