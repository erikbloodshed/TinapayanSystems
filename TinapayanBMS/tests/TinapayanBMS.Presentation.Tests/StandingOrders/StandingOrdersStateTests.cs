using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Presentation.StandingOrders;
using TinapayanBMS.Presentation.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Presentation.Tests.StandingOrders;

/// <summary>
/// The Standing Orders view: a store's regular replenishment saved with its days and products, and Generate making the
/// register's received orders from it, once a day; a Save over another PC's refused.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StandingOrdersStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    // Sunday 29 November 2026; the next Monday is the 30th.
    private static readonly DateTime Now = new(2026, 11, 29, 8, 0, 0);

    [Test]
    public Task A_standing_order_is_saved_with_its_days_and_products() => UiThread.RunAsync(async () =>
    {
        var view = await ShopAsync();
        await view.NewCommand.ExecuteAsync();
        var form = view.Form!;

        form.StartDate.Should().Be(new DateOnly(2026, 11, 29));
        form.Name = "Branch 2 bread";
        form.SetDay(DayOfWeek.Monday, true);
        form.SetDay(DayOfWeek.Thursday, true);
        form.ProductToAdd = view.Products.Single();
        form.QuantityToAdd = 100m;
        await form.AddLineCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.SuccessMessage, form.TabTitle, form.HasUnsavedChanges).Should().Be(("Branch 2 bread was saved.", "Branch 2 bread", false));
        view.List.Nodes.Should().ContainSingle().Which.DaysText.Should().Be("Mon, Thu");
        view.List.Rows.Single().Lines.Should().ContainSingle().Which.Quantity.Should().Be(100m);
    });

    [Test]
    public Task A_day_ticked_is_undone() => UiThread.RunAsync(async () =>
    {
        var view = await ShopAsync();
        await view.NewCommand.ExecuteAsync();
        var form = view.Form!;

        form.SetDay(DayOfWeek.Friday, true);
        form.IsOn(DayOfWeek.Friday).Should().BeTrue();
        await form.UndoCommand.ExecuteAsync();

        form.IsOn(DayOfWeek.Friday).Should().BeFalse();
    });

    [Test]
    public Task A_standing_order_with_no_days_is_refused_in_the_rules_words() => UiThread.RunAsync(async () =>
    {
        var view = await ShopAsync();
        await view.NewCommand.ExecuteAsync();
        var form = view.Form!;

        form.Name = "Branch 2 bread";
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be("Pick at least one day of the week.");
    });

    [Test]
    public Task Generate_makes_the_days_orders_once_and_says_so() => UiThread.RunAsync(async () =>
    {
        var view = await ShopAsync();
        await SavedAsync(view);

        (view.GenerateFrom, view.GenerateTo).Should().Be((new DateOnly(2026, 11, 30), new DateOnly(2026, 12, 6)));
        await view.GenerateCommand.ExecuteAsync();
        view.SuccessMessage.Should().Be("2 orders were made. They're on the Orders screen, to be checked and accepted.");

        await view.GenerateCommand.ExecuteAsync();
        view.SuccessMessage.Should().Be("There was nothing to make: every day in the range has its orders already.");
        (await new ProductionOrderRepository(CreateDbContextFactory()).GetSummariesAsync(Cancellation))
            .Select(o => (o.OrderNumber, o.Status)).Should().Equal(("Branch 2 bread 2026-11-30", OrderStatus.Received), ("Branch 2 bread 2026-12-03", OrderStatus.Received));
    });

    [Test]
    public Task A_range_too_long_is_refused() => UiThread.RunAsync(async () =>
    {
        var view = await ShopAsync();
        await SavedAsync(view);

        view.GenerateTo = view.GenerateFrom.AddDays(StandingOrderRules.MaxRangeDays);
        await view.GenerateCommand.ExecuteAsync();

        view.ErrorMessage.Should().Be("Generate orders for at most 92 days at a time.");
    });

    [Test]
    public Task A_save_over_another_pcs_is_refused() => UiThread.RunAsync(async () =>
    {
        var view = await ShopAsync();
        var form = await SavedAsync(view);
        var repository = new StandingOrderRepository(CreateDbContextFactory());
        var other = (await repository.GetAllAsync(Cancellation)).Single();
        other.Notes = "From the other PC";
        await repository.SaveAsync(other, Cancellation);

        ((IUndoRecorder)form).AsUndoStep(() => form.Notes = "Mine");
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().Be(SavedVersionRules.SavedSinceText("Branch 2 bread"));
    });

    private async Task<StandingOrdersState> ShopAsync()
    {
        await AddStoreAsync("Branch 2");
        await AddRecipeProductAsync(1, "Pandesal");
        var factory = CreateDbContextFactory();
        var view = new StandingOrdersState(
            new StandingOrderRepository(factory), new StoreRepository(factory), new RecipeCopyRepository(factory), new TestClock(Now), new LoggerConfiguration().CreateLogger());
        await view.LoadCommand.ExecuteAsync();
        return view;
    }

    private static async Task<StandingOrderForm> SavedAsync(StandingOrdersState view)
    {
        await view.NewCommand.ExecuteAsync();
        var form = view.Form!;
        form.Name = "Branch 2 bread";
        form.SetDay(DayOfWeek.Monday, true);
        form.SetDay(DayOfWeek.Thursday, true);
        form.ProductToAdd = view.Products.Single();
        form.QuantityToAdd = 100m;
        await form.AddLineCommand.ExecuteAsync();
        await form.SaveCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        return form;
    }
}
