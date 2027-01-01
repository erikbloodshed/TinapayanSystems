using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Reports;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Reports;

namespace TinapayanMMS.Presentation.Tests.Reports;

/// <summary>The reports' state, over the use cases in process.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ReportsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 15);
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    [Test]
    public Task Purchase_Order_Status_starts_with_the_last_30_days_and_reads_again_for_other_days() => UiThread.RunAsync(async () =>
    {
        await SeedOrdersAsync(("PO-OPEN", PurchaseOrderStatus.Placed, Today.AddDays(-400)), ("PO-OLD", PurchaseOrderStatus.Received, Today.AddDays(-31)),
            ("PO-NEW", PurchaseOrderStatus.Received, Today.AddDays(-30)));
        using var services = UseCasesAs(await SeedUserAsync("clerk", rights: [Right(AccessArea.Reports)]));
        using var state = new ReportsState(UseCase<IReportQueries>(services), new TestClock(Today.ToDateTime(new TimeOnly(9, 0))), Logger);

        await state.LoadOf(ReportsState.OrderStatusTitle).ExecuteAsync();
        await Settle.UntilAsync(state, () => state.OrderStatus.Count == 2);
        var (atFirst, days) = (state.OrderStatus.Select(o => o.Number).ToList(), state.OrderStatusDays);
        state.OrdersFrom = Today.AddDays(-31);
        await Settle.UntilAsync(state, () => state.OrderStatus.Count == 3);
        var (widened, noError) = (state.OrderStatus.Select(o => o.Number).ToList(), state.ErrorMessage);
        state.OrdersFrom = Today.AddDays(1);
        await Settle.UntilAsync(state, () => state.ErrorMessage is not null);

        atFirst.Should().Equal("PO-NEW", "PO-OPEN");
        days.Should().Be((Today.AddDays(-30), Today));
        (widened.Count, noError).Should().Be((3, null));
        widened.Should().Equal("PO-NEW", "PO-OLD", "PO-OPEN");
        state.ErrorMessage.Should().Be("The last day comes before the first: select the days again.");
        (state.OrderStatus.Count, state.OrderStatusDays).Should().Be((3, (Today.AddDays(-31), Today)), "what is printed says the days its rows are of");
    });

    [Test]
    public Task Left_open_overnight_Purchase_Order_Status_moves_on_with_the_day_but_for_a_day_picked() => UiThread.RunAsync(async () =>
    {
        await SeedOrdersAsync(("PO-TOMORROW", PurchaseOrderStatus.Received, Today.AddDays(1)));
        using var services = UseCasesAs(await SeedUserAsync("clerk", rights: [Right(AccessArea.Reports)]));
        var clock = new TestClock(Today.ToDateTime(new TimeOnly(9, 0)));
        using var state = new ReportsState(UseCase<IReportQueries>(services), clock, Logger);
        state.OrdersFrom = Today.AddDays(-5);
        await Settle.UntilAsync(state, () => state.OrderStatusDays is not null);

        clock.Advance(TimeSpan.FromDays(1));
        await state.LoadOf(ReportsState.OrderStatusTitle).ExecuteAsync();
        await Settle.UntilAsync(state, () => state.OrderStatus.Count == 1);

        state.OrderStatusDays.Should().Be((Today.AddDays(-5), Today.AddDays(1)));
    });

    private async Task SeedOrdersAsync(params (string Number, PurchaseOrderStatus Status, DateOnly OrderedOn)[] orders)
    {
        var user = await SeedUserAsync("buyer");
        await using var dbContext = CreateDbContext();
        var kg = new UnitOfMeasure { Name = "kilogram", Abbreviation = "kg" };
        var mills = new Supplier { Name = "Mills Co", IsActive = true };
        dbContext.AddRange(kg, mills);
        await dbContext.SaveChangesAsync(Cancellation);
        var flour = new Item { Name = "Flour", StandardUnitId = kg.Id, IsActive = true };
        dbContext.Add(flour);
        await dbContext.SaveChangesAsync(Cancellation);
        dbContext.AddRange(orders.Select(o => new PurchaseOrder
        {
            Number = o.Number, Status = o.Status, OrderedOn = o.OrderedOn, SupplierId = mills.Id, CreatedByUserId = user.Id,
            Lines = [new PurchaseOrderLine { SortOrder = 1, ItemId = flour.Id, UnitId = kg.Id, UomFactor = 1m, Quantity = 5m, StandardQuantity = 5m }],
        }));
        await dbContext.SaveChangesAsync(Cancellation);
    }
}
