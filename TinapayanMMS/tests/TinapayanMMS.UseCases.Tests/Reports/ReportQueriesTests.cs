using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Reports;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Returns;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockControl;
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
        var order = await UseCase<IPurchaseOrderEditor>(keeper).SubmitAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Draft, Today, w.Mills, null, null, null, 0, null, null, null, null, [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]), null), Cancellation);
        await UseCase<IPurchaseOrderEditor>(manager).ApproveAsync(new PurchaseOrderStep(order, await SavedAtAsync(keeper, order)), Cancellation);
        await UseCase<IPurchaseOrderEditor>(keeper).PlaceAsync(new PurchaseOrderStep(order, await SavedAtAsync(keeper, order)), Cancellation);
        var placed = await UseCase<IPurchaseOrderQueries>(keeper).GetAsync(order, Cancellation);
        await UseCase<IPurchaseOrderStockEditor>(keeper).ReceiveAsync(new PurchaseOrderStockRequest(order, new ReceiptDetail(0, null, ReceiptStatus.Draft, Today, w.Mills, null, null, null, null, null,
            [new ReceiptLineDetail(w.Flour, w.Sack, 3m, "L1", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", null, false, null, PurchaseOrderLineId: placed.Lines.Single().Id)]),
            placed.UpdatedAt), Cancellation);
        var lowWhileOnOrder = await UseCase<IReportQueries>(keeper).LowStockAsync(Cancellation);
        await UseCase<IPurchaseOrderEditor>(keeper).CompleteAsync(new PurchaseOrderStep(order, await SavedAtAsync(keeper, order), "Out at the mill"), Cancellation);
        var lot = (await UseCase<IStockControlQueries>(keeper).GetChoicesAsync(Cancellation)).Lots.Single().LotId;

        // 30 kg released to Production, and 2 kg of it back.
        var requisition = await UseCase<IRequisitionEditor>(keeper).SubmitAsync(new RequisitionSaveRequest(new RequisitionDetail(
            0, null, RequisitionStatus.Draft, Today, Today, w.Production, Location.WarehouseId, null, null, 0, null, null, null, null,
            [new RequisitionLineDetail(0, w.Flour, w.Kg, 30m)]), null), Cancellation);
        var submitted = await UseCase<IRequisitionQueries>(keeper).GetAsync(requisition, Cancellation);
        await UseCase<IRequisitionEditor>(manager).ApproveAsync(new RequisitionApproval(requisition, submitted.UpdatedAt, []), Cancellation);
        var plan = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(requisition, Cancellation);
        await UseCase<IReleaseEditor>(keeper).PostAsync(new ReleaseRequest(plan.RequisitionId, plan.SavedAt, Today, "Juan", null,
            [.. plan.Lines.Single().Proposed.Select(p => new ReleasePick(plan.Lines.Single().RequisitionLineId, p.LotId, p.LocationId, p.Sublocation, p.Quantity))]), Cancellation);
        var stillOut = (await UseCase<IStoresReturnQueries>(keeper).GetChoicesAsync(Cancellation)).Lines.Single();
        await UseCase<IStoresReturnEditor>(keeper).PostAsync(new StoresReturnSaveRequest(new StoresReturnDetail(
            0, null, ReceiptStatus.Draft, Today, w.Production, null, null, null, null, [new StoresReturnLineDetail(stillOut.ReleaseLineId, 2m)]), null), Cancellation);

        // 1 kg wasted, a count that finds 45.5 kg of the 46, and 10 kg moved to Chiller/B2.
        var wastage = await UseCase<IStockAdjustmentEditor>(keeper).SubmitAsync(new StockAdjustmentSaveRequest(new StockAdjustmentDetail(
            0, AdjustmentKind.Wastage, null, AdjustmentStatus.Draft, Today, null, null, 0, null, null, null, null,
            [new StockAdjustmentLineDetail(w.Flour, lot, "", null, Location.WarehouseId, "A1", 0m, -1m, WastageReason.Expired)]), null), Cancellation);
        await UseCase<IStockAdjustmentEditor>(manager).ApproveAsync(
            new StockAdjustmentStep(wastage, (await UseCase<IStockAdjustmentQueries>(keeper).GetAsync(wastage, Cancellation)).UpdatedAt), Cancellation);
        var count = new CountSheetLineDetail(w.Flour, lot, Location.WarehouseId, "A1", null, null);
        var sheet = new CountSheetDetail(0, null, CountSheetStatus.Open, Today, null, null, null, null, null, null, [count]);
        var started = await UseCase<ICountSheetEditor>(keeper).StartAsync(new CountSheetSaveRequest(sheet, null), Cancellation);
        await UseCase<ICountSheetEditor>(manager).CompleteAsync(new CountSheetSaveRequest(
            sheet with { Id = started, Lines = [count with { Counted = 45.5m }] }, (await UseCase<ICountSheetQueries>(keeper).GetAsync(started, Cancellation)).UpdatedAt), Cancellation);
        await UseCase<IStockTransferEditor>(keeper).PostAsync(new StockTransferSaveRequest(new StockTransferDetail(0, null, ReceiptStatus.Draft, Today, null, null, null, null,
            [new StockTransferLineDetail(w.Flour, lot, Location.WarehouseId, "A1", w.Chiller, "B2", 10m)]), null), Cancellation);

        var reports = UseCase<IReportQueries>(keeper);
        var onHand = await reports.StockOnHandAsync(Today, Cancellation);
        var yesterday = await reports.StockOnHandAsync(Today.AddDays(-1), Cancellation);
        var card = await reports.StockCardAsync(w.Flour, Today, Today, Cancellation);
        var consumed = await reports.ConsumptionAsync(Today, Today, Cancellation);
        var low = await reports.LowStockAsync(Cancellation);
        var orders = await reports.PurchaseOrderStatusAsync(Cancellation);
        var backwards = () => reports.StockCardAsync(w.Flour, Today, Today.AddDays(-1), Cancellation);
        var noRight = () => UseCase<IReportQueries>(manager).LowStockAsync(Cancellation);

        onHand.Select(r => (r.LotNumber, r.Place, r.Quantity, r.Unit, r.InPurchasingUnits))
            .Should().BeEquivalentTo([("L1", "Warehouse/A1", 35.5m, "kg", "1.42 sk"), ("L1", "Chiller/B2", 10m, "kg", "0.4 sk")]);
        yesterday.Should().BeEmpty("nothing had come in yet");
        (card.Opening, card.Closing, card.Unit).Should().Be((0m, 45.5m, "kg"));
        card.Lines.Select(l => l.Department).Should().Equal(null, "Production", "Production", null, null, null);
        card.Lines.Select(l => (l.Type, l.Balance)).Should().Equal(
            (StockMovementType.Receipt, 75m), (StockMovementType.Release, 45m), (StockMovementType.StoresReturn, 47m), (StockMovementType.Wastage, 46m),
            (StockMovementType.Count, 45.5m), (StockMovementType.Transfer, 45.5m));
        consumed.Single().Should().Match<ConsumptionRow>(c => c.Department == "Production" && c.Released == 30m && c.Returned == 2m && c.Consumed == 28m);
        lowWhileOnOrder.Single().Should().Match<LowStockRow>(r => r.OnHand == 75m && r.OnOrder == 25m && r.ReorderPoint == 80m && r.Supplier == "Mills Co");
        low.Single().Should().Match<LowStockRow>(r => r.Code == "F1" && r.OnHand == 45.5m && r.OnOrder == 0m, "45.5 kg is at or below the 80 kg reorder point");
        orders.Single().Should().Match<OrderStatusRow>(
            o => o.Number == $"PO-{Today.Year}-0001" && o.Status == PurchaseOrderStatus.ClosedShort && o.Ordered == 100m && o.Received == 75m && o.Remaining == 0m);
        (await reports.ExpiringAsync(Cancellation)).Should().BeEmpty("L1 keeps until March");
        await backwards.Should().ThrowAsync<BusinessRuleException>().WithMessage("The last day comes before the first: pick the days again.");
        await noRight.Should().ThrowAsync<NoRightException>();
    }

    [Test]
    public async Task Expiring_lists_the_lots_past_their_date_or_near_it_soonest_first()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var manager = w.Manager;
        await UseCase<IReceiptEditor>(keeper).PostAsync(new ReceiptSaveRequest(new ReceiptDetail(0, null, ReceiptStatus.Draft, Today, w.Mills, null, null, null, null, null,
            [
                new ReceiptLineDetail(w.Flour, w.Kg, 5m, "LATE", Today.AddDays(200), Location.WarehouseId, "A1", null, false, null),
                new ReceiptLineDetail(w.Flour, w.Kg, 6m, "SOON", Today.AddDays(3), Location.WarehouseId, "A1", null, false, null),
                new ReceiptLineDetail(w.Flour, w.Kg, 7m, "GONE", Today.AddDays(-2), w.Chiller, "B2", null, false, null),
            ], null), null), Cancellation);

        var expiring = await UseCase<IReportQueries>(keeper).ExpiringAsync(Cancellation);

        expiring.Select(e => (e.LotNumber, e.DaysLeft, e.Place, e.Quantity, e.State))
            .Should().Equal(("GONE", -2, "Chiller/B2", 7m, ExpiryState.Expired), ("SOON", 3, "Warehouse/A1", 6m, ExpiryState.Near));
    }

    private static async Task<DateTime?> SavedAtAsync(ServiceProvider user, int order) =>
        (await UseCase<IPurchaseOrderQueries>(user).GetAsync(order, Cancellation)).UpdatedAt;

    private sealed record World(ServiceProvider Keeper, ServiceProvider Manager, int Kg, int Sack, int Flour, int Mills, int Chiller, int Production);

    // The keeper raises everything; the manager approves it, and has no right to the reports.
    private async Task<World> WorldAsync()
    {
        var keeperUser = await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.Requisitions, edit: true), Right(AccessArea.Releases, edit: true),
            Right(AccessArea.Returns, edit: true), Right(AccessArea.StockControl, edit: true), Right(AccessArea.Reports),
        ]);
        var managerUser = await SeedUserAsync("manager", rights:
            [Right(AccessArea.PurchaseOrders, approve: true), Right(AccessArea.Requisitions, approve: true), Right(AccessArea.StockControl, approve: true)]);
        var keeper = UseCasesAs(keeperUser);
        var manager = UseCasesAs(managerUser);
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        await UseCase<ILocationEditor>(keeper).SaveAsync(new([new LocationDetail(0, "Chiller", true, ["B2"])], [], []), Cancellation);
        var chiller = (await UseCase<ILocationEditor>(keeper).GetAllAsync(Cancellation)).Single(l => l.Name == "Chiller").Id;
        var mills = await UseCase<ISupplierEditor>(keeper).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, sack, 25m, null, null, 80m, 100m, mills, null, Location.WarehouseId, "A1", true, null, null, true, null, null,
            [new CatalogEntry(mills, null, null, null, 1250m, null)]), null), Cancellation);
        return new World(keeper, manager, kg, sack, flour, mills, chiller, await SeedDepartmentAsync("Production"));
    }
}
