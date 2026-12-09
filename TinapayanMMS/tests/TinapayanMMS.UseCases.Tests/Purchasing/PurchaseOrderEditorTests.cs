using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Purchasing;

/// <summary>Purchasing (docs/adr/0024): reorder → order → approval → placing → a partial receipt → closing short.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PurchaseOrderEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    public async Task Reorder_to_order_to_approval_to_placing_to_a_partial_receipt_to_closing_short()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var manager = w.Manager;

        var due = (await UseCase<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Single();
        (due.Name, due.Suggested, due.Unit, due.Supplier, due.UnitPrice).Should().Be(("Flour", 4m, "sk", "Mills Co", (decimal?)1250m));
        var id = (await UseCase<IPurchaseOrderEditor>(buyer).MakeOrdersAsync(
            new MakeOrdersRequest([new MakeOrderLine(due.ItemId, due.SupplierId!.Value, due.UnitId, due.Suggested, due.UnitPrice!.Value)]), Cancellation)).Single();
        var draft = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).SubmitAsync(new PurchaseOrderSaveRequest(draft, draft.UpdatedAt), Cancellation);
        var submitted = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (submitted.Number, submitted.Status).Should().Be(("PO-2026-0001", PurchaseOrderStatus.Submitted));
        (await UseCase<IApprovalQueries>(manager).GetWaitingAsync(Cancellation)).PurchaseOrders.Should().Be(1);

        var ownApproval = () => UseCase<IPurchaseOrderEditor>(buyer).ApproveAsync(new PurchaseOrderStep(id, submitted.UpdatedAt), Cancellation);
        await ownApproval.Should().ThrowAsync<BusinessRuleException>().WithMessage("You raised PO-2026-0001, so someone else approves it.");
        await UseCase<IPurchaseOrderEditor>(manager).ApproveAsync(new PurchaseOrderStep(id, submitted.UpdatedAt), Cancellation);
        var approved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).PlaceAsync(new PurchaseOrderStep(id, approved.UpdatedAt), Cancellation);

        await UseCase<IReceiptEditor>(buyer).PostAsync(new ReceiptSaveRequest(Receipt(w, id, approved.Lines.Single().Id, 3m), null), Cancellation);
        var partly = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (partly.Status, partly.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.PartlyReceived, 75m));
        (await UseCase<IReceiptQueries>(buyer).GetChoicesAsync(Cancellation)).OpenOrders.Single().Lines.Single().Remaining.Should().Be(1m);
        await UseCase<IPurchaseOrderEditor>(buyer).CloseShortAsync(new PurchaseOrderStep(id, partly.UpdatedAt, "Out of stock at the mill"), Cancellation);

        (await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation)).Status.Should().Be(PurchaseOrderStatus.ClosedShort);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(75m);
        (await UseCase<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Should().BeEmpty("75 kg is above the 50 kg reorder point");
    }

    [Test]
    public async Task A_price_confirmed_above_the_one_approved_goes_back_for_approval()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var manager = w.Manager;
        var id = await SubmittedAsync(w);
        var submitted = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(manager).ApproveAsync(new PurchaseOrderStep(id, submitted.UpdatedAt), Cancellation);
        var approved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);

        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(approved with { Lines = [approved.Lines.Single() with { UnitPrice = 1300m }] }, approved.UpdatedAt), Cancellation);

        var back = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (back.Status, back.Reason, back.Lines.Single().UnitPrice).Should().Be((PurchaseOrderStatus.Submitted, "A confirmed price is above the one approved.", 1300m));
    }

    [Test]
    public async Task A_declined_order_says_why_and_is_submitted_again_once_changed_and_one_nothing_came_against_is_cancelled()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var manager = w.Manager;
        var id = await SubmittedAsync(w);
        var submitted = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);

        var noReason = () => UseCase<IPurchaseOrderEditor>(manager).DeclineAsync(new PurchaseOrderStep(id, submitted.UpdatedAt), Cancellation);
        await noReason.Should().ThrowAsync<BusinessRuleException>().WithMessage("Type why it's declined.");
        await UseCase<IPurchaseOrderEditor>(manager).DeclineAsync(new PurchaseOrderStep(id, submitted.UpdatedAt, "Too many"), Cancellation);
        var declined = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).SubmitAsync(
            new PurchaseOrderSaveRequest(declined with { Lines = [declined.Lines.Single() with { Quantity = 2m }] }, declined.UpdatedAt), Cancellation);
        var again = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CancelAsync(new PurchaseOrderStep(id, again.UpdatedAt, "Bought elsewhere"), Cancellation);

        (declined.Status, declined.Reason).Should().Be((PurchaseOrderStatus.Declined, "Too many"));
        (again.Number, again.Status, again.Lines.Single().StandardQuantity).Should().Be(("PO-2026-0001", PurchaseOrderStatus.Submitted, 50m));
        (await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation)).Status.Should().Be(PurchaseOrderStatus.Cancelled);
        var deleting = () => UseCase<IPurchaseOrderEditor>(buyer).DeleteAsync(id, Cancellation);
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 has been submitted, so it's kept*");
    }

    [Test]
    public async Task A_return_to_the_supplier_takes_stock_out_of_its_lot_and_never_below_zero()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var _ = w.Manager;
        await UseCase<IReceiptEditor>(buyer).PostAsync(new ReceiptSaveRequest(Receipt(w, null, null, 2m), null), Cancellation);
        var lot = (await UseCase<ISupplierReturnQueries>(buyer).GetChoicesAsync(Cancellation)).Lots.Single();

        var tooMuch = () => UseCase<ISupplierReturnEditor>(buyer).PostAsync(Return(w, lot.LotId, 60m), Cancellation);
        await tooMuch.Should().ThrowAsync<BusinessRuleException>().WithMessage("Only 50 kg of Flour lot L1 is at Warehouse, short of the 60 kg it would take.");
        var id = await UseCase<ISupplierReturnEditor>(buyer).PostAsync(Return(w, lot.LotId, 20m), Cancellation);

        (await UseCase<ISupplierReturnQueries>(buyer).GetAsync(id, Cancellation)).Number.Should().Be("RTV-2026-0001");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(30m);
        (await UseCase<IStockQueries>(buyer).GetStockCardAsync(w.Flour, Cancellation))[^1].Should().Match<StockCardLine>(l => l.Out == 20m && l.FormNumber == "RTV-2026-0001");
    }

    private static SupplierReturnSaveRequest Return(World w, int lot, decimal quantity) => new(
        new SupplierReturnDetail(0, null, ReceiptStatus.Draft, Today, w.Mills, "Wet sacks", null, null, null,
            [new SupplierReturnLineDetail(w.Flour, lot, Location.WarehouseId, string.Empty, quantity)]),
        null);

    private static ReceiptDetail Receipt(World w, int? order, int? orderLine, decimal sacks) => new(
        0, null, ReceiptStatus.Draft, Today, w.Mills, null, null, null, null, null,
        [new ReceiptLineDetail(w.Flour, w.Sack, sacks, "L1", null, Location.WarehouseId, string.Empty, null, false, null, PurchaseOrderLineId: orderLine)],
        order);

    private static async Task<int> SubmittedAsync(World w)
    {
        var draft = new PurchaseOrderDetail(0, null, PurchaseOrderStatus.Draft, Today, w.Mills, null, null, null, 0, null, null, null, null,
            [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]);
        return await UseCase<IPurchaseOrderEditor>(w.Buyer).SubmitAsync(new PurchaseOrderSaveRequest(draft, null), Cancellation);
    }

    private sealed record World(ServiceProvider Buyer, ServiceProvider Manager, int Kg, int Sack, int Flour, int Mills);

    private async Task<World> WorldAsync()
    {
        var buyerUser = await SeedUserAsync("buyer", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true),
            Right(AccessArea.Receiving, edit: true), Right(AccessArea.PurchaseOrders, edit: true, approve: true),
        ]);
        var managerUser = await SeedUserAsync("manager", rights: [Right(AccessArea.PurchaseOrders, approve: true)]);
        var buyer = UseCasesAs(buyerUser);
        var manager = UseCasesAs(managerUser);
        await UseCase<IUnitOfMeasureEditor>(buyer).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        var mills = await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, sack, 25m, null, null, 50m, 100m, mills, null, null, string.Empty, false, null, null, true, null, null,
            [new CatalogEntry(mills, null, null, null, 1250m, null)]), null), Cancellation);
        return new World(buyer, manager, kg, sack, flour, mills);
    }
}
