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
/// A batch's lines put in another kit from Batches (KitRepository.PutInKitAsync): through to every kind of stored line, all
/// or none, refused over a line saved since or a kit deleted, and each record they're part of stamped as saved, so a form
/// opened before refuses to save over the kit.
/// </summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public class KitMovePersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime LongAgo = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Unspecified);

    private KitRepository Kits => new(CreateDbContextFactory());

    private async Task<int> AddKitAsync(string name)
    {
        var kit = new Kit { Name = name };
        await Kits.AddAsync(kit, Cancellation);
        return kit.Id;
    }

    /// <summary>A sub-recipe on Sub-Recipes, Flour in <paramref name="flourKitId"/>, and its first line as Batches reads it.</summary>
    private async Task<(int SubRecipeId, int RoleId, int FlourId, KitTarget Flour)> AddDoughAsync(int? flourKitId)
    {
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var doughId = await new SubRecipeRepository(CreateDbContextFactory()).SaveStandaloneAsync(
            new SubRecipe { Name = "Sweet Dough", RoleId = roleId }, [new RecipeLine(flourId, 1000m, KitId: flourKitId)], Cancellation);
        return (doughId, roleId, flourId, new KitTarget(KitTargetKind.SubRecipeLine, doughId, 0, flourId, flourKitId, [new RecordRef(RecordKind.SubRecipes, doughId)]));
    }

    private async Task<List<int?>> SubRecipeLineKitsAsync(int subRecipeId)
    {
        await using var dbContext = CreateDbContext();
        return await dbContext.SubRecipeLines.Where(l => l.SubRecipeId == subRecipeId).OrderBy(l => l.SortOrder).Select(l => l.KitId).ToListAsync(Cancellation);
    }

    /// <summary>Every product, sub-recipe and raw material marked as saved long ago, so a stamp since shows.</summary>
    private async Task MarkAllSavedLongAgoAsync()
    {
        await using var dbContext = CreateDbContext();
        await dbContext.Products.ExecuteUpdateAsync(s => s.SetProperty(p => p.UpdatedAt, LongAgo), Cancellation);
        await dbContext.SubRecipes.ExecuteUpdateAsync(s => s.SetProperty(r => r.UpdatedAt, LongAgo), Cancellation);
        await dbContext.RawMaterials.ExecuteUpdateAsync(s => s.SetProperty(m => m.UpdatedAt, LongAgo), Cancellation);
    }

    [Test]
    public async Task Every_kind_of_line_goes_in_the_kit_and_the_records_they_re_part_of_are_stamped_as_saved()
    {
        var dryId = await AddKitAsync("Dry");
        var wetId = await AddKitAsync("Wet");
        var (doughId, _, flourId, flour) = await AddDoughAsync(dryId);
        var ubeId = await AddIngredientAsync("Ube Flavour", costPerGram: 0.8m);
        var vanillaId = await AddIngredientAsync("Vanilla", costPerGram: 1m);
        var usages = new ProductSubRecipeUsageRepository(CreateDbContextFactory());

        // A product linking the dough with an add-in, and one linking it as it is.
        var ubePandesalId = await AddProductAsync("Ube Pandesal");
        await SaveRecipeAsync(ubePandesalId, new RecipeDraft([], [new LinkedUsageDraft(doughId, UsageAuthoredField.Yield, 30m) { AddIns = [new AddInLine(ubeId, 20m)] }]));
        var ube = (await usages.GetLinesForProductAsync(ubePandesalId, Cancellation)).AddIns.Single();
        var plainPandesalId = await AddProductAsync("Plain Pandesal");
        await SaveRecipeAsync(plainPandesalId, new RecipeDraft([], [new LinkedUsageDraft(doughId, UsageAuthoredField.Yield, 30m)]));

        // A product's own sections, the sponge a line of the dough.
        var spanishBreadId = await AddProductAsync("Spanish Bread");
        await SaveRecipeAsync(spanishBreadId, new RecipeDraft(
            [
                new NewSubRecipeDraft(await AddRoleAsync("Bread Dough", sortOrder: 2, isProductOwned: true), [(flourId, 1000m)], UsageAuthoredField.WeightPerPiece, 60m)
                {
                    SectionLines = [new SectionLineDraft(RecipeDraft.SectionIdOf(0, 1), 300m, null, 1)],
                },
                new NewSubRecipeDraft(await AddRoleAsync("Sponge", sortOrder: 3, isProductOwned: true, canGoIntoOtherSections: true), [(flourId, 400m)], UsageAuthoredField.WeightPerPiece, 0m),
            ],
            []));
        var sponge = (await usages.GetLinesForProductAsync(spanishBreadId, Cancellation)).SectionLines.Single();

        // A made ingredient with an add-in.
        var icingId = await AddMadeIngredientAsync("Butter Icing", [(flourId, 100m)]);
        var materials = new RawMaterialRepository(CreateDbContextFactory());
        await materials.SaveAsync((await materials.GetByIdAsync(icingId, Cancellation))!, brandPrices: null, [new AddInLine(vanillaId, 5m)], Cancellation);

        await MarkAllSavedLongAgoAsync();
        int versionsBefore;
        await using (var dbContext = CreateDbContext())
        {
            versionsBefore = await dbContext.ProductVersions.CountAsync(Cancellation);
        }

        await Kits.PutInKitAsync(
            [
                flour,
                new KitTarget(KitTargetKind.ProductAddIn, ube.UsageId, ube.SortOrder, ubeId, null, [new RecordRef(RecordKind.Products, ubePandesalId)]),
                new KitTarget(KitTargetKind.ProductSectionLine, sponge.UsageId, sponge.Position, sponge.SectionSubRecipeId, null, [new RecordRef(RecordKind.Products, spanishBreadId)]),
                new KitTarget(KitTargetKind.MadeAddIn, icingId, 0, vanillaId, null, [new RecordRef(RecordKind.RawMaterials, icingId)]),
            ],
            wetId,
            Cancellation);

        (await SubRecipeLineKitsAsync(doughId)).Should().Equal(wetId);
        (await usages.GetLinesForProductAsync(ubePandesalId, Cancellation)).AddIns.Single().KitId.Should().Be(wetId);
        (await usages.GetLinesForProductAsync(spanishBreadId, Cancellation)).SectionLines.Single().KitId.Should().Be(wetId);
        await using (var dbContext = CreateDbContext())
        {
            (await dbContext.IngredientAddInLines.SingleAsync(l => l.IngredientId == icingId, Cancellation)).KitId.Should().Be(wetId);

            var stamped = await dbContext.Products.Where(p => p.UpdatedAt > LongAgo).Select(p => p.Id).ToListAsync(Cancellation);
            stamped.Should().BeEquivalentTo([ubePandesalId, spanishBreadId], "a product whose own line moved is saved, and one that only links the dough isn't");
            (await dbContext.SubRecipes.Where(s => s.UpdatedAt > LongAgo).Select(s => s.Id).ToListAsync(Cancellation)).Should().Equal(doughId);
            (await dbContext.RawMaterials.Where(m => m.UpdatedAt > LongAgo).Select(m => m.Id).ToListAsync(Cancellation)).Should().Equal(icingId);
            (await dbContext.ProductVersions.CountAsync(Cancellation)).Should().Be(versionsBefore, "a kit moves no cost, and a version keeps no kits");
        }
    }

    [Test]
    public async Task A_line_saved_since_it_was_read_refuses_the_whole_move()
    {
        var dryId = await AddKitAsync("Dry");
        var wetId = await AddKitAsync("Wet");
        var (doughId, _, flourId, flour) = await AddDoughAsync(dryId);

        var otherKit = () => Kits.PutInKitAsync([flour with { KitIdAsRead = null }], wetId, Cancellation);
        var otherItem = () => Kits.PutInKitAsync([flour with { ItemId = flourId + 1000 }], wetId, Cancellation);
        var gone = () => Kits.PutInKitAsync([flour, flour with { Position = 1 }], wetId, Cancellation);

        foreach (var move in new[] { otherKit, otherItem, gone })
        {
            await move.Should().ThrowAsync<SavedSinceException>().WithMessage(KitRepository.LinesChangedText);
        }

        (await SubRecipeLineKitsAsync(doughId)).Should().Equal([dryId], "nothing is moved when one line isn't as it was read");
    }

    [Test]
    public async Task A_kit_deleted_since_is_refused()
    {
        var dryId = await AddKitAsync("Dry");
        var wetId = await AddKitAsync("Wet");
        var (doughId, _, _, flour) = await AddDoughAsync(dryId);
        await Kits.DeleteAsync(wetId, Cancellation);

        var move = () => Kits.PutInKitAsync([flour], wetId, Cancellation);

        await move.Should().ThrowAsync<BusinessRuleException>().WithMessage("That kit was deleted. Pick another.");
        (await SubRecipeLineKitsAsync(doughId)).Should().Equal(dryId);
    }

    [Test]
    public async Task A_line_put_in_the_batch_s_own_kit_names_none_and_a_form_opened_before_can_t_save_over_it()
    {
        var dryId = await AddKitAsync("Dry");
        var (doughId, roleId, flourId, flour) = await AddDoughAsync(dryId);
        var subRecipes = new SubRecipeRepository(CreateDbContextFactory());
        var opened = (await subRecipes.GetByIdsAsync([doughId], Cancellation)).Single().UpdatedAt;

        await Kits.PutInKitAsync([flour], null, Cancellation);

        (await SubRecipeLineKitsAsync(doughId)).Should().Equal([(int?)null]);
        var saveFromForm = () => subRecipes.SaveStandaloneAsync(
            new SubRecipe { Id = doughId, Name = "Sweet Dough", RoleId = roleId, UpdatedAt = SavedVersionRules.OpenedAs(opened) },
            [new RecipeLine(flourId, 1200m, KitId: dryId)],
            Cancellation);
        await saveFromForm.Should().ThrowAsync<SavedSinceException>();
        (await SubRecipeLineKitsAsync(doughId)).Should().Equal([(int?)null], "the form's Save would have put the line back in Dry");
    }
}
