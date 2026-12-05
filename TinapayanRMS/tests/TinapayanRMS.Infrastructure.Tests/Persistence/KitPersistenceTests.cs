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
/// Settings → Kits: added after the others, read in their order, renamed and put in another order; and deleted only while
/// no sub-recipe line, add-in or section line goes in one, the others numbered again.
/// </summary>
[NotInParallel(DatabaseCollection.A)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.A)]
public class KitPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private KitRepository CreateRepository() => new(CreateDbContextFactory());

    private async Task<Kit> AddKitAsync(string name)
    {
        var kit = new Kit { Name = name };
        await CreateRepository().AddAsync(kit, Cancellation);
        return kit;
    }

    private async Task<IReadOnlyList<(string Name, int SortOrder)>> KitsAsync() =>
        [.. (await CreateRepository().GetAllAsync(Cancellation)).Select(k => (k.Name, k.SortOrder))];

    [Test]
    public async Task Kits_are_added_after_the_others_renamed_and_put_in_another_order()
    {
        var main = await AddKitAsync("Main");
        var dry = await AddKitAsync("Dry");
        var wet = await AddKitAsync("Wet");
        (await KitsAsync()).Should().Equal(("Main", 1), ("Dry", 2), ("Wet", 3));

        await CreateRepository().UpdateAsync(new Kit { Id = dry.Id, Name = "Dry goods" }, Cancellation);
        await CreateRepository().ReorderAsync([wet.Id, main.Id], Cancellation);

        (await KitsAsync()).Should().Equal(("Wet", 1), ("Main", 2), ("Dry goods", 3));
    }

    [Test]
    public async Task A_name_is_a_kits_own_in_any_case()
    {
        await AddKitAsync("Dry");

        var act = () => AddKitAsync("DRY");

        await act.Should().ThrowAsync<DbUpdateException>("the name's column ignores case");
    }

    [Test]
    public async Task A_kit_a_line_goes_in_isnt_deleted_and_the_refusal_says_how_many_go_in_it()
    {
        var main = await AddKitAsync("Main");
        var dry = await AddKitAsync("Dry");
        var flourId = await AddIngredientAsync("Flour");
        var sugarId = await AddIngredientAsync("Sugar");
        var ubeId = await AddIngredientAsync("Ube Flavour");
        var doughId = await AddRecipeAsync("Sweet Dough", [(flourId, 1000m), (sugarId, 200m)]);
        var productId = await AddProductAsync("Ube Pandesal");
        await SaveRecipeAsync(productId, new RecipeDraft([], [new LinkedUsageDraft(doughId, UsageAuthoredField.WeightPerPiece, 30m) { AddIns = [(ubeId, 20m)] }]));
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.SubRecipeLines.Where(l => l.SubRecipeId == doughId).ExecuteUpdateAsync(set => set.SetProperty(l => l.KitId, dry.Id), Cancellation);
            await dbContext.UsageAddInLines.ExecuteUpdateAsync(set => set.SetProperty(l => l.KitId, dry.Id), Cancellation);
        }

        var act = () => CreateRepository().DeleteAsync(dry.Id, Cancellation);

        await act.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("'Dry' is the kit of 2 sub-recipe lines and 1 add-in. Rename it instead, or put those lines in another kit first.");
        (await KitsAsync()).Should().HaveCount(2);

        await using (var dbContext = CreateDbContext())
        {
            await dbContext.SubRecipeLines.ExecuteUpdateAsync(set => set.SetProperty(l => l.KitId, (int?)null), Cancellation);
            await dbContext.UsageAddInLines.ExecuteUpdateAsync(set => set.SetProperty(l => l.KitId, (int?)null), Cancellation);
        }

        await CreateRepository().DeleteAsync(main.Id, Cancellation);
        (await KitsAsync()).Should().Equal(("Dry", 1));
    }

    [Test]
    public async Task A_kit_already_gone_is_deleted_without_a_word()
    {
        var act = () => CreateRepository().DeleteAsync(12345, Cancellation);

        await act.Should().NotThrowAsync();
    }
}
