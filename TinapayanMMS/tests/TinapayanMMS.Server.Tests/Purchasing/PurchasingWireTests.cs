using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Server.Tests.Purchasing;

/// <summary>Purchasing over the wire: each method's round trip, the buyer and the manager on PCs of their own.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PurchasingWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    public async Task A_purchase_order_goes_over_the_wire_through_its_steps()
    {
        var (buyer, manager, flour, sack, mills) = await WorldAsync();
        using var _ = buyer;
        using var __ = manager;

        (await On<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation)).Prices.Single().LastPrice.Should().Be(1250m);
        var due = (await On<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Single();
        var made = await On<IPurchaseOrderEditor>(buyer).MakeOrdersAsync(new MakeOrdersRequest([new MakeOrderLine(flour, mills, sack, due.Suggested, 1250m)]), Cancellation);
        var draft = await On<IPurchaseOrderQueries>(buyer).GetAsync(made.Single(), Cancellation);
        var saved = await On<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(
                draft with
                {
                    Remarks = "Rush", SupplierReference = "Q-77", LocationId = Location.WarehouseId, TaxingSchemeId = TaxingScheme.VatId,
                    Lines = [draft.Lines.Single() with { Discount = 10m, IsDiscountPercent = true }],
                },
                draft.UpdatedAt),
            Cancellation);
        var id = saved;
        var placed = await On<IPurchaseOrderQueries>(manager).GetAsync(id, Cancellation);
        (draft.TaxingSchemeId, draft.TaxRate).Should().Be(((int?)null, 0m), "Reorder Stock's order for a supplier with no scheme names none");
        (placed.Number, placed.Status, placed.SupplierReference, placed.LocationId, placed.TaxName, placed.TaxRate)
            .Should().Be(("PO-2026-0001", PurchaseOrderStatus.Placed, "Q-77", (int?)Location.WarehouseId, "VAT", 12m));
        placed.Lines.Single().Should().Match<PurchaseOrderLineDetail>(l => l.Discount == 10m && l.IsDiscountPercent);
        var oneSack = new ReceiptDetail(0, null, ReceiptStatus.Draft, placed.OrderedOn, mills, "DR-1", null, null, null, null,
            [new ReceiptLineDetail(flour, sack, 1m, string.Empty, null, Location.WarehouseId, string.Empty, null, false, null, PurchaseOrderLineId: placed.Lines.Single().Id)]);
        await On<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(id, oneSack, placed.UpdatedAt), Cancellation);
        var draftSaved = await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (await On<IPurchaseOrderStockEditor>(buyer).GetAsync(id, Cancellation)).ReceiveDraft!.Lines.Single().UnitPrice.Should().Be(1125m);
        var twoRows = oneSack with { Lines = [oneSack.Lines.Single() with { LotNumber = "L2" }, .. oneSack.Lines] };
        var number = await On<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(new PurchaseOrderStockRequest(id, twoRows, draftSaved.UpdatedAt, Posting: [1]), Cancellation);
        number.Should().Be("RR-2026-0001");
        var afterRow = await On<IPurchaseOrderStockEditor>(buyer).GetAsync(id, Cancellation);
        afterRow.Received.Single().Should().Match<ReceivedOrderLine>(l => l.Number == "RR-2026-0001" && l.Quantity == 1m && l.LotNumber == "RR-2026-0001/1");
        afterRow.ReceiveDraft!.Lines.Single().LotNumber.Should().Be("L2", "the row not posted stays typed");
        var lot = (await On<IPurchaseOrderStockEditor>(buyer).GetAsync(id, Cancellation)).Returnable.Single();
        var back = new SupplierReturnDetail(0, null, ReceiptStatus.Draft, placed.OrderedOn, mills, "Wet", null, null, null,
            [new SupplierReturnLineDetail(lot.ItemId, lot.LotId, lot.LocationId, lot.Sublocation, 10m, lot.ReceiptLineId)], id);
        var afterReceipt = await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (await On<IPurchaseOrderStockEditor>(buyer).ReturnAsync(new PurchaseOrderStockRequest(id, null, afterReceipt.UpdatedAt, back), Cancellation)).Should().Be("RTV-2026-0001");
        (await On<IPurchaseOrderStockEditor>(buyer).GetAsync(id, Cancellation)).Returned.Single().Quantity.Should().Be(10m);
        placed = await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await On<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(id, placed.UpdatedAt, "Changed our mind"), Cancellation);
        var completed = await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await On<IPurchaseOrderEditor>(buyer).ReopenAsync(new PurchaseOrderStep(id, completed.UpdatedAt), Cancellation);
        var reopened = await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        reopened.Status.Should().Be(PurchaseOrderStatus.Placed, "reopening took back what came");
        var undone = await On<IPurchaseOrderStockEditor>(buyer).GetAsync(id, Cancellation);
        (undone.Received.All(l => l.IsVoided), undone.Returned.Single().IsVoided).Should().Be((true, true));
        await On<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(id, reopened.UpdatedAt, "Changed our mind"), Cancellation);

        (await On<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Single().Should().Match<PurchaseOrderSummary>(
            o => o.Number == "PO-2026-0001" && o.Status == PurchaseOrderStatus.ClosedShort && o.Total == 5040m);

        var otherId = await On<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(draft with { Id = 0, Number = null, Lines = [new PurchaseOrderLineDetail(0, flour, sack, 1m, 1000m)] }, null), Cancellation);
        var other = await On<IPurchaseOrderQueries>(buyer).GetAsync(otherId, Cancellation);
        await On<IPurchaseOrderEditor>(buyer).CancelAsync(new PurchaseOrderStep(otherId, other.UpdatedAt, "Fine"), Cancellation);
        (await On<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Should().HaveCount(2);

        // A numbered order is an administrator's to delete, and only while nothing has come against it.
        await SeedUserAsync("admin", isAdministrator: true);
        using var admin = NewPc();
        await On<ISignIn>(admin).SignInAsync(new SignInRequest("admin", TestPassword, "SERVER"), Cancellation);
        var cancelledAt = (await On<IPurchaseOrderQueries>(buyer).GetAsync(otherId, Cancellation)).UpdatedAt;
        var buyers = () => On<IPurchaseOrderEditor>(buyer).DeleteAsync(new PurchaseOrderStep(otherId, cancelledAt), Cancellation);
        await buyers.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0002 is numbered, so it's kept: cancel it instead. Only an administrator can delete it.");
        var closedAt = (await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation)).UpdatedAt;
        var received = () => On<IPurchaseOrderEditor>(admin).DeleteAsync(new PurchaseOrderStep(id, closedAt), Cancellation);
        await received.Should().ThrowAsync<BusinessRuleException>().WithMessage("RR-2026-0001 came against PO-2026-0001, so it's kept.", "completed, there's nothing more to do with it");
        await On<IPurchaseOrderEditor>(admin).DeleteAsync(new PurchaseOrderStep(otherId, cancelledAt), Cancellation);
        (await On<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Select(o => o.Number).Should().Equal("PO-2026-0001");

        // Receive Everything: the rows posted and the order completed in one round trip.
        var thirdId = await On<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(draft with { Id = 0, Number = null, Lines = [new PurchaseOrderLineDetail(0, flour, sack, 1m, 1000m)] }, null), Cancellation);
        var third = await On<IPurchaseOrderQueries>(buyer).GetAsync(thirdId, Cancellation);
        var everything = oneSack with { Lines = [oneSack.Lines.Single() with { PurchaseOrderLineId = third.Lines.Single().Id }] };
        (await On<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(new PurchaseOrderStockRequest(thirdId, everything, third.UpdatedAt, Completes: true), Cancellation))
            .Should().Be("RR-2026-0002");
        (await On<IPurchaseOrderQueries>(buyer).GetAsync(thirdId, Cancellation)).Status.Should().Be(PurchaseOrderStatus.Received);
    }

    private async Task<(ServiceProvider Buyer, ServiceProvider Manager, int Flour, int Sack, int Mills)> WorldAsync()
    {
        await SeedUserAsync("buyer", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true),
            Right(AccessArea.Receiving, edit: true), Right(AccessArea.PurchaseOrders, edit: true),
        ]);
        await SeedUserAsync("manager", rights: [Right(AccessArea.PurchaseOrders)]);
        var buyer = NewPc();
        await On<ISignIn>(buyer).SignInAsync(new SignInRequest("buyer", TestPassword, "OFFICE"), Cancellation);
        var manager = NewPc();
        await On<ISignIn>(manager).SignInAsync(new SignInRequest("manager", TestPassword, "MANAGER"), Cancellation);
        await On<IUnitOfMeasureEditor>(buyer).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await On<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        var mills = await On<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await On<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, sack, 25m, null, null, 50m, 100m, mills, null, null, string.Empty, false, null, null, true, null, null,
            [new CatalogEntry(mills, null, null, null, 1250m, null)]), null), Cancellation);
        return (buyer, manager, flour, sack, mills);
    }
}
