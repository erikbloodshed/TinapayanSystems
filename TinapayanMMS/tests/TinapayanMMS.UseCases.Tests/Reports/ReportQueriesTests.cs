using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Reports;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.StockReturns;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Reports;

/// <summary>The reports against PLAN.md's scenario, its figures worked out by hand.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ReportQueriesTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);

    [Test]
    public async Task The_reports_match_the_scenario_worked_out_by_hand()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var manager = w.Manager;

        // Four sacks ordered, three received into Warehouse/A1 (75 kg), the rest completed short.
        var order = await UseCase<IPurchaseOrderEditor>(keeper).SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, Today, w.Mills, null, null, null, 0, null, null, [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]), null), Cancellation);
        var placed = await UseCase<IPurchaseOrderQueries>(keeper).GetAsync(order, Cancellation);
        await UseCase<IPurchaseOrderStockEditor>(keeper).SaveAsync(new PurchaseOrderStockRequest(
            order,
            [Came(w.Flour, w.Sack, 3m, Location.WarehouseId, "A1") with { PurchaseOrderLineId = placed.Lines.Single().Id, ReceivedOn = Today }],
            placed.UpdatedAt), Cancellation);
        var lowWhileOnOrder = await UseCase<IReportQueries>(keeper).LowStockAsync(Cancellation);
        await UseCase<IPurchaseOrderEditor>(keeper).CompleteAsync(new PurchaseOrderStep(order, await SavedAtAsync(keeper, order), "Out at the mill"), Cancellation);

        // 30 kg transferred to Production, and 2 kg of it back to storage.
        await UseCase<IMaterialTransferEditor>(keeper).TransferAsync(new MaterialTransferSaveRequest(new MaterialTransferDetail(
            0, string.Empty, MaterialTransferStatus.Draft, Today, w.Production, Location.WarehouseId, null, "Juan", null, 0, null, null,
            [new IssuedLineDetail(0, w.Flour, w.Kg, 30m, Location.WarehouseId, "A1", Today)]), null), Cancellation);
        var stillOut = (await UseCase<IStockReturnQueries>(keeper).SourcesAsync(ReturnDirection.ToStorage, w.Production, Cancellation)).Single();
        await UseCase<IStockReturnEditor>(keeper).ReturnAsync(new StockReturnSaveRequest(new StockReturnDetail(
            0, string.Empty, ReturnDirection.ToStorage, ReturnStatus.Draft, Today, null, w.Production, null, null, 0, null, null,
            [new StockReturnLineDetail(0, null, stillOut.SourceLineId, 2m, stillOut.LocationId, stillOut.Sublocation, Today, null)]), null), Cancellation);

        // 1 kg wasted, a count that finds 45.5 kg of the 46, and 10 kg moved to Chiller/B2.
        await UseCase<IStockAdjustmentEditor>(keeper).PostAsync(new StockAdjustmentSaveRequest(new StockAdjustmentDetail(
            0, AdjustmentKind.Wastage, null, AdjustmentStatus.Draft, Today, null, null, 0, null, null, null, null,
            [new StockAdjustmentLineDetail(w.Flour, Location.WarehouseId, "A1", 0m, -1m, WastageReason.Expired)]), null), Cancellation);
        var count = new CountSheetLineDetail(w.Flour, Location.WarehouseId, "A1", null, null);
        var sheet = new CountSheetDetail(0, null, CountSheetStatus.Open, Today, null, null, null, null, null, null, [count]);
        var started = await UseCase<ICountSheetEditor>(keeper).StartAsync(new CountSheetSaveRequest(sheet, null), Cancellation);
        await UseCase<ICountSheetEditor>(keeper).CompleteAsync(new CountSheetSaveRequest(
            sheet with { Id = started, Lines = [count with { Packs = 1m, Loose = 20.5m }] }, (await UseCase<ICountSheetQueries>(keeper).GetAsync(started, Cancellation)).UpdatedAt), Cancellation);
        await UseCase<IStockTransferEditor>(keeper).PostAsync(new StockTransferSaveRequest(new StockTransferDetail(0, null, ReceiptStatus.Draft, Today, null, null, null, null,
            [new StockTransferLineDetail(w.Flour, Location.WarehouseId, "A1", w.Chiller, "B2", 10m)]), null), Cancellation);

        var reports = UseCase<IReportQueries>(keeper);
        var onHand = await reports.StockOnHandAsync(Today, Cancellation);
        var yesterday = await reports.StockOnHandAsync(Today.AddDays(-1), Cancellation);
        var card = await reports.StockCardAsync(w.Flour, Today, Today, Cancellation);
        var consumed = await reports.ConsumptionAsync(Today, Today, Cancellation);
        var low = await reports.LowStockAsync(Cancellation);
        var orders = await reports.PurchaseOrderStatusAsync(Today, Today, Cancellation);
        var backwards = () => reports.StockCardAsync(w.Flour, Today, Today.AddDays(-1), Cancellation);
        var noRight = () => UseCase<IReportQueries>(manager).LowStockAsync(Cancellation);

        onHand.Select(r => (r.Item, r.Place, r.Quantity, r.Unit, r.InCountingUnit))
            .Should().BeEquivalentTo([("Flour", "Warehouse/A1", 35.5m, "kg", "1 sk + 10.5 kg"), ("Flour", "Chiller/B2", 10m, "kg", "10 kg")]);
        yesterday.Should().BeEmpty("nothing had come in yet");
        (card.Opening, card.Closing, card.Unit).Should().Be((0m, 45.5m, "kg"));
        card.Lines.Select(l => l.Department).Should().Equal(null, "Production", "Production", null, null, null);
        card.Lines.Select(l => (l.Type, l.Balance)).Should().Equal(
            (StockMovementType.Receipt, 75m), (StockMovementType.Release, 45m), (StockMovementType.StoresReturn, 47m), (StockMovementType.Wastage, 46m),
            (StockMovementType.Count, 45.5m), (StockMovementType.Transfer, 45.5m));
        consumed.Single().Should().Match<ConsumptionRow>(c => c.Department == "Production" && c.Released == 30m && c.Returned == 2m && c.Consumed == 28m);
        lowWhileOnOrder.Single().Should().Match<LowStockRow>(r => r.OnHand == 75m && r.OnOrder == 25m && r.ReorderPoint == 80m && r.Supplier == "Mills Co");
        low.Single().Should().Match<LowStockRow>(r => r.Item == "Flour" && r.OnHand == 45.5m && r.OnOrder == 0m, "45.5 kg is at or below the 80 kg reorder point");
        orders.Single().Should().Match<OrderStatusRow>(
            o => o.Number == $"PO-{Today.Year}-0001" && o.Status == PurchaseOrderStatus.ClosedShort && o.Ordered == 100m && o.Received == 75m && o.Remaining == 0m);
        await backwards.Should().ThrowAsync<BusinessRuleException>().WithMessage("The last day comes before the first: select the days again.");
        await noRight.Should().ThrowAsync<NoRightException>();
    }

    [Test]
    public async Task Purchase_Order_Status_shows_every_open_order_and_the_rest_ordered_between_the_days()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var manager = w.Manager;
        var (from, to) = (Today.AddDays(-30), Today.AddDays(-1));
        var stillOpen = await OrderAsync(w, Today.AddDays(-400));
        var completedBefore = await OrderAsync(w, from.AddDays(-1));
        var completedOnTheFirst = await OrderAsync(w, from);
        var cancelledOnTheLast = await OrderAsync(w, to);
        var completedAfter = await OrderAsync(w, Today);
        var editor = UseCase<IPurchaseOrderEditor>(keeper);
        foreach (var id in new[] { completedBefore, completedOnTheFirst, completedAfter })
        {
            await editor.CompleteAsync(new PurchaseOrderStep(id, await SavedAtAsync(keeper, id), "Out at the mill"), Cancellation);
        }

        await editor.CancelAsync(new PurchaseOrderStep(cancelledOnTheLast, await SavedAtAsync(keeper, cancelledOnTheLast), "Not needed"), Cancellation);
        var reports = UseCase<IReportQueries>(keeper);

        var shown = await reports.PurchaseOrderStatusAsync(from, to, Cancellation);
        var backwards = () => reports.PurchaseOrderStatusAsync(to, from, Cancellation);

        shown.Select(o => (o.PurchaseOrderId, o.Step)).Should().Equal((cancelledOnTheLast, "Cancelled"), (completedOnTheFirst, "Completed"), (stillOpen, "Open"));
        await backwards.Should().ThrowAsync<BusinessRuleException>().WithMessage("The last day comes before the first: select the days again.");
    }

    [Test]
    public async Task Consumption_counts_what_moved_from_the_first_day_to_the_end_of_the_last()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var manager = w.Manager;
        await using (var dbContext = CreateDbContext())
        {
            var first = Today.AddDays(-10).ToDateTime(TimeOnly.MinValue);
            var user = await dbContext.Users.Select(u => u.Id).FirstAsync(Cancellation);
            dbContext.StockMovements.AddRange(
                Issue(first.AddSeconds(-1), 1m), Issue(first, 10m), Issue(first.AddDays(3).AddSeconds(-1), 100m), Issue(first.AddDays(3), 1000m));
            await dbContext.SaveChangesAsync(Cancellation);

            StockMovement Issue(DateTime at, decimal kilos) => new()
            {
                OccurredAt = at, Type = StockMovementType.Release, ItemId = w.Flour, Quantity = kilos, FromLocationId = Location.WarehouseId, FromSublocation = "A1",
                FormType = "MT", FormId = 1, FormNumber = "MT-1", UserId = user, DepartmentId = w.Production,
            };
        }

        var consumed = await UseCase<IReportQueries>(keeper).ConsumptionAsync(Today.AddDays(-10), Today.AddDays(-8), Cancellation);

        consumed.Single().Should().Match<ConsumptionRow>(c => c.Department == "Production" && c.Released == 110m && c.Consumed == 110m);
    }

    private static Task<int> OrderAsync(World w, DateOnly orderedOn) => UseCase<IPurchaseOrderEditor>(w.Keeper).SaveAsync(
        new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, orderedOn, w.Mills, null, null, null, 0, null, null, [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]), null), Cancellation);

    private static async Task<DateTime?> SavedAtAsync(ServiceProvider user, int order) =>
        (await UseCase<IPurchaseOrderQueries>(user).GetAsync(order, Cancellation)).UpdatedAt;

    private sealed record World(ServiceProvider Keeper, ServiceProvider Manager, int Kg, int Sack, int Flour, int Mills, int Chiller, int Production);

    // The keeper does everything; the manager sees the forms, and has no right to the reports.
    private async Task<World> WorldAsync()
    {
        var keeperUser = await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.MaterialTransfers, edit: true),
            Right(AccessArea.Returns, edit: true), Right(AccessArea.StockControl, edit: true), Right(AccessArea.Reports),
        ]);
        var managerUser = await SeedUserAsync("manager", rights:
            [Right(AccessArea.PurchaseOrders), Right(AccessArea.MaterialTransfers), Right(AccessArea.StockControl)]);
        var keeper = UseCasesAs(keeperUser);
        var manager = UseCasesAs(managerUser);
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        await UseCase<ILocationEditor>(keeper).SaveAsync(new([new LocationDetail(0, "Chiller", true, ["B2"])], [], []), Cancellation);
        var chiller = (await UseCase<ILocationEditor>(keeper).GetAllAsync(Cancellation)).Single(l => l.Name == "Chiller").Id;
        var mills = await UseCase<ISupplierEditor>(keeper).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, sack, 25m, null, null, 80m, 100m, mills, null, Location.WarehouseId, "A1", null, true, null, null, [], CountsIn: CountedIn.PurchasingUnit), null), Cancellation);
        await SeedSupplierPriceAsync(flour, mills, 1250m);
        return new World(keeper, manager, kg, sack, flour, mills, chiller, await SeedDepartmentAsync("Production"));
    }
}
