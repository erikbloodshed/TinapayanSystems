using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.Settings;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.Settings;

/// <summary>Settings' Orders tab: the stores, added, renamed, made inactive and deleted, and the cut-off.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class OrderSettingsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public Task A_store_is_added_then_renamed_and_made_inactive() => UiThread.RunAsync(async () =>
    {
        await AddStoreAsync("Main Store");
        var state = await LoadedStateAsync();

        state.AddStoreCommand.CanExecute().Should().BeFalse("there's no name yet");
        state.NewStoreName = " Branch 2 ";
        await state.AddStoreCommand.ExecuteAsync();

        state.SuccessMessage.Should().Be("Branch 2 was added.");
        state.NewStoreName.Should().BeEmpty();
        var branch = state.Stores.Single(s => s.Name == "Branch 2");
        branch.IsChanged.Should().BeFalse();

        branch.Name = "Branch Two";
        branch.IsActive = false;
        branch.IsChanged.Should().BeTrue();
        await state.SaveStoreAsync(branch);

        state.ErrorMessage.Should().BeNull();
        state.Stores.Select(s => (s.Name, s.IsActive)).Should().Equal(("Branch Two", false), ("Main Store", true));
    });

    [Test]
    public Task A_store_with_orders_isnt_deleted_and_says_why() => UiThread.RunAsync(async () =>
    {
        var store = await AddStoreAsync("Branch 2");
        await using (var dbContext = CreateDbContext())
        {
            dbContext.ProductionOrders.Add(new ProductionOrder
            {
                Kind = OrderKind.Replenishment, StoreId = store.Id, OrderNumber = "R-1",
                ReceivedAt = new DateTime(2026, 11, 30, 9, 0, 0), NeededOn = new DateOnly(2026, 12, 1),
            });
            await dbContext.SaveChangesAsync(Cancellation);
        }

        var state = await LoadedStateAsync();
        using var answer = state.ConfirmDelete.RegisterHandler(context => context.SetOutput(true));
        await state.DeleteStoreAsync(state.Stores.Single());

        state.ErrorMessage.Should().StartWith("Branch 2 has orders in the register");
        state.Stores.Should().ContainSingle();
    });

    [Test]
    public Task The_cut_off_is_saved_and_cleared() => UiThread.RunAsync(async () =>
    {
        var state = await LoadedStateAsync();

        state.CutOffTime = new TimeOnly(15, 0);
        await state.SaveCutOffCommand.ExecuteAsync();
        var reopened = await LoadedStateAsync();
        reopened.CutOffTime.Should().Be(new TimeOnly(15, 0));

        reopened.CutOffTime = null;
        await reopened.SaveCutOffCommand.ExecuteAsync();

        reopened.SuccessMessage.Should().Be("There's no cut-off now.");
        (await LoadedStateAsync()).CutOffTime.Should().BeNull();
    });

    private async Task<OrderSettingsState> LoadedStateAsync()
    {
        var factory = CreateDbContextFactory();
        var state = new OrderSettingsState(new StoreRepository(factory), new OrderSettingsRepository(factory), new LoggerConfiguration().CreateLogger());
        await state.LoadCommand.ExecuteAsync();
        return state;
    }
}
