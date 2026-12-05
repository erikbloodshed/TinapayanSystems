using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Serilog;
using TinapayanRMS.ApplicationCore.Validators;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Repositories;
using TinapayanRMS.Presentation.Settings;
using TinapayanRMS.Presentation.Tests.Fixtures;
using TinapayanRMS.Tests.Common.Fixtures;
using TinapayanRMS.UseCases.Settings;

namespace TinapayanRMS.Presentation.Tests.Settings;

/// <summary>
/// Settings' Kits table (what every table shares is ProductCategoriesStateTests'): kits listed in their order, one renamed,
/// added and another deleted in one Save, the order written with them; and one a recipe line still goes in isn't deleted,
/// the Save saying why and changing nothing.
/// </summary>
[NotInParallel(DatabaseCollection.D)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.D)]
public class KitsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private KitEditor CreateEditor() => new(new KitRepository(CreateDbContextFactory()), new KitValidator(), CreateUnitOfWork());

    private KitsState CreateState(List<string> asked)
    {
        var state = new KitsState(CreateEditor(), new LoggerConfiguration().CreateLogger());
        state.ConfirmDelete.RegisterHandler(context =>
        {
            asked.Add(context.Input);
            context.SetOutput(true);
        });
        return state;
    }

    private async Task<int> AddKitAsync(string name)
    {
        var kit = new Kit { Name = name };
        await new KitRepository(CreateDbContextFactory()).AddAsync(kit, Cancellation);
        return kit.Id;
    }

    [Test]
    public Task Kits_are_renamed_added_and_deleted_in_one_Save_in_the_tables_order() => UiThread.RunAsync(async () =>
    {
        await AddKitAsync("Main");
        await AddKitAsync("Dry");
        await AddKitAsync("Spare");
        List<string> asked = [];
        var state = CreateState(asked);
        await state.LoadCommand.ExecuteAsync();
        state.Rows.Select(r => r.Name).Should().Equal("Main", "Dry", "Spare");

        state.SelectedRow = state.Rows.Single(r => r.Name == "Spare");
        await state.RemoveCommand.ExecuteAsync();
        state.Rows.Single(r => r.Name == "Dry").Name = "Dry goods";
        var row = state.NewRow();
        row.Name = "Wet";
        state.Rows.Insert(0, row);
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Be("Kits saved.");
        asked.Should().Equal("Delete the 'Spare' kit? This can't be undone.");
        state.Rows.Select(r => r.Name).Should().Equal("Wet", "Main", "Dry goods");
        (await CreateEditor().GetAllAsync(Cancellation)).Select(k => (k.Name, k.SortOrder)).Should().Equal(("Wet", 1), ("Main", 2), ("Dry goods", 3));
    });

    [Test]
    public Task A_kit_a_line_goes_in_isnt_deleted_and_nothing_in_that_Save_is() => UiThread.RunAsync(async () =>
    {
        var dryId = await AddKitAsync("Dry");
        var flourId = await AddIngredientAsync("Flour");
        var doughId = await AddRecipeAsync("Sweet Dough", [(flourId, 1000m)]);
        await using (var dbContext = CreateDbContext())
        {
            await dbContext.SubRecipeLines.Where(l => l.SubRecipeId == doughId).ExecuteUpdateAsync(set => set.SetProperty(l => l.KitId, dryId), Cancellation);
        }

        List<string> asked = [];
        var state = CreateState(asked);
        await state.LoadCommand.ExecuteAsync();
        state.SelectedRow = state.Rows.Single();
        await state.RemoveCommand.ExecuteAsync();
        var row = state.NewRow();
        row.Name = "Wet";
        state.Rows.Add(row);
        await state.SaveCommand.ExecuteAsync();

        state.ErrorMessage.Should().StartWith("'Dry' is the kit of 1 sub-recipe line. Rename it instead");
        (await CreateEditor().GetAllAsync(Cancellation)).Select(k => k.Name).Should().Equal(["Dry"], "the Save is all or nothing");
    });
}
