using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Infrastructure.Services;
using TinapayanRMS.Infrastructure.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;

namespace TinapayanRMS.Infrastructure.Tests.Persistence;

/// <summary>
/// The kit each recipe line is weighed out into (KitId): written by every Save that writes lines, a product's own sections,
/// a linked one's lines and add-ins, and its lines that are sections, kept by a Save that's refused over nothing, and
/// carried by Clone and Create Variant.
/// </summary>
[NotInParallel(DatabaseCollection.C)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.C)]
public class LineKitPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private async Task<int> AddKitAsync(string name)
    {
        var kit = new Kit { Name = name };
        await new KitRepository(CreateDbContextFactory()).AddAsync(kit, Cancellation);
        return kit.Id;
    }

    private async Task<List<(int IngredientId, int? KitId)>> LineKitsAsync(int subRecipeId)
    {
        await using var dbContext = CreateDbContext();
        return [.. (await dbContext.SubRecipeLines.Where(l => l.SubRecipeId == subRecipeId).OrderBy(l => l.SortOrder)
            .Select(l => new { l.IngredientId, l.KitId }).ToListAsync(Cancellation)).Select(l => (l.IngredientId, l.KitId))];
    }

    private async Task<List<(int IngredientId, int? KitId)>> AddInKitsAsync(int productId)
    {
        var addIns = (await new ProductSubRecipeUsageRepository(CreateDbContextFactory()).GetLinesForProductAsync(productId, Cancellation)).AddIns;
        return [.. addIns.Select(a => (a.IngredientId, a.KitId))];
    }

    [Test]
    public async Task A_product_s_own_section_keeps_each_line_s_kit_and_none_is_the_batch_s_own()
    {
        var dryId = await AddKitAsync("Dry");
        var wetId = await AddKitAsync("Wet");
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var milkId = await AddIngredientAsync("Milk", costPerGram: 0.1m);
        var yeastId = await AddIngredientAsync("Yeast", costPerGram: 0.5m);

        var (_, doughId) = await AddProductWithSubRecipeAsync(
            "Pandesal", roleId, [new RecipeLine(flourId, 1000m, KitId: dryId), new RecipeLine(milkId, 500m, KitId: wetId), (yeastId, 10m)]);

        (await LineKitsAsync(doughId)).Should().Equal((flourId, dryId), (milkId, wetId), (yeastId, (int?)null));
    }

    [Test]
    public async Task A_linked_section_s_lines_saved_from_a_product_and_its_add_ins_keep_their_kits()
    {
        var dryId = await AddKitAsync("Dry");
        var wetId = await AddKitAsync("Wet");
        var roleId = await AddRoleAsync("Dough");
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var ubeId = await AddIngredientAsync("Ube Flavour", costPerGram: 0.8m);
        var (_, doughId) = await AddProductWithSubRecipeAsync("Pandesal", roleId, [new RecipeLine(flourId, 1000m, KitId: dryId)], weightPerPiece: 30m);
        var ubeBreadId = await AddProductAsync("Ube Pandesal");

        IReadOnlyList<RecipeLine> taken = [new RecipeLine(flourId, 1000m, KitId: dryId)];
        await SaveRecipeAsync(ubeBreadId, new RecipeDraft([], [
            new LinkedUsageDraft(doughId, UsageAuthoredField.WeightPerPiece, 30m)
            {
                Lines = [new RecipeLine(flourId, 900m, KitId: dryId)],
                LinesTaken = taken,
                AddIns = [new AddInLine(ubeId, 20m, wetId)],
            },
        ]));

        (await LineKitsAsync(doughId)).Should().Equal([(flourId, dryId)], "the lines taken had the kit they're saved with, so the Save isn't refused, and the kit stays");
        (await AddInKitsAsync(ubeBreadId)).Should().Equal((ubeId, wetId));
    }

    [Test]
    public async Task A_line_that_s_another_section_keeps_its_kit()
    {
        var mainId = await AddKitAsync("Main");
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 1, isProductOwned: true);
        var spongeRoleId = await AddRoleAsync("Sponge", sortOrder: 2, isProductOwned: true, canGoIntoOtherSections: true);
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var productId = await AddProductAsync("Spanish Bread");

        await SaveRecipeAsync(productId, new RecipeDraft(
            [
                new NewSubRecipeDraft(doughRoleId, [(flourId, 1000m)], UsageAuthoredField.WeightPerPiece, 60m)
                {
                    SectionLines = [new SectionLineDraft(RecipeDraft.SectionIdOf(0, 1), 300m, null, 1, mainId)],
                },
                new NewSubRecipeDraft(spongeRoleId, [(flourId, 400m)], UsageAuthoredField.WeightPerPiece, 0m),
            ],
            []));

        var lines = (await new ProductSubRecipeUsageRepository(CreateDbContextFactory()).GetLinesForProductAsync(productId, Cancellation)).SectionLines;
        lines.Select(l => l.KitId).Should().Equal(mainId);
    }

    [Test]
    public async Task Clone_and_Create_Variant_carry_the_kits()
    {
        var dryId = await AddKitAsync("Dry");
        var wetId = await AddKitAsync("Wet");
        var roleId = await AddRoleAsync("Filling", isProductOwned: true);
        var doughRoleId = await AddRoleAsync("Dough", sortOrder: 2);
        var sugarId = await AddIngredientAsync("Sugar", costPerGram: 0.06m);
        var flourId = await AddIngredientAsync("Flour", costPerGram: 0.05m);
        var ubeId = await AddIngredientAsync("Ube Flavour", costPerGram: 0.8m);
        var (_, doughId) = await AddProductWithSubRecipeAsync("Pandesal", doughRoleId, [(flourId, 1000m)], weightPerPiece: 30m);
        var sourceId = await AddProductAsync("Ube Bread");
        await SaveRecipeAsync(sourceId, new RecipeDraft(
            [new NewSubRecipeDraft(roleId, [new RecipeLine(sugarId, 200m, KitId: dryId)], UsageAuthoredField.WeightPerPiece, 10m)],
            [new LinkedUsageDraft(doughId, UsageAuthoredField.WeightPerPiece, 30m) { AddIns = [new AddInLine(ubeId, 20m, wetId)] }]));

        var cloneId = await new ProductCloner(CreateDbContextFactory()).CloneAsync(sourceId, "Ube Bread Copy", Cancellation);
        var variantId = await new ProductCloner(CreateDbContextFactory()).CreateVariantAsync(sourceId, "Ube Bread Small", Cancellation);

        (await LineKitsAsync(await SubRecipeIdAsync(cloneId, roleId))).Should().Equal([(sugarId, dryId)], "the clone's own copy of the filling keeps its kits");
        (await AddInKitsAsync(cloneId)).Should().Equal((ubeId, wetId));
        (await AddInKitsAsync(variantId)).Should().Equal((ubeId, wetId));
    }

    [Test]
    public async Task A_made_ingredient_s_add_ins_keep_their_kits_and_its_BOM_reads_them()
    {
        var dryId = await AddKitAsync("Dry");
        var wetId = await AddKitAsync("Wet");
        var sugarId = await AddIngredientAsync("Sugar");
        var butterId = await AddIngredientAsync("Butter");
        var vanillaId = await AddIngredientAsync("Vanilla");
        var colourId = await AddIngredientAsync("Ube Colour");
        var icingId = await AddMadeIngredientAsync("Butter Icing", [(sugarId, 400m), (butterId, 200m)]);
        var repository = new RawMaterialRepository(CreateDbContextFactory());

        await repository.SaveAsync(
            (await repository.GetByIdAsync(icingId, Cancellation))!,
            brandPrices: null,
            [new AddInLine(vanillaId, 5m, wetId), new AddInLine(colourId, 2m)],
            Cancellation);

        var addIns = (await new IngredientBomLineRepository(CreateDbContextFactory()).GetForIngredientAsync(icingId, Cancellation)).Where(l => l.IsAddIn);
        addIns.Select(l => (l.ComponentIngredientId, l.KitId)).Should().Equal((vanillaId, (int?)wetId), (colourId, null));
        var deleteWet = () => new KitRepository(CreateDbContextFactory()).DeleteAsync(wetId, Cancellation);
        await deleteWet.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("'Wet' is the kit of 1 add-in. Rename it instead, or put those lines in another kit first.");
        await new KitRepository(CreateDbContextFactory()).DeleteAsync(dryId, Cancellation);
    }
}
