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
                    Remarks = "Rush", SupplierReference = "Q-77", LocationId = Location.WarehouseId,
                    Lines = [draft.Lines.Single() with { Discount = 10m, IsDiscountPercent = true, IsTaxable = true }],
                },
                draft.UpdatedAt),
            Cancellation);
        draft = await On<IPurchaseOrderQueries>(buyer).GetAsync(saved, Cancellation);
        var id = await On<IPurchaseOrderEditor>(buyer).SubmitAsync(new PurchaseOrderSaveRequest(draft, draft.UpdatedAt), Cancellation);
        (await On<IApprovalQueries>(manager).GetWaitingAsync(Cancellation)).Total.Should().Be(1);
        var submitted = await On<IPurchaseOrderQueries>(manager).GetAsync(id, Cancellation);
        (submitted.SupplierReference, submitted.LocationId, submitted.TaxRate).Should().Be(("Q-77", (int?)Location.WarehouseId, 12m));
        submitted.Lines.Single().Should().Match<PurchaseOrderLineDetail>(l => l.Discount == 10m && l.IsDiscountPercent && l.IsTaxable);
        await On<IPurchaseOrderEditor>(manager).ApproveAsync(new PurchaseOrderStep(id, submitted.UpdatedAt), Cancellation);
        var approved = await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await On<IPurchaseOrderEditor>(buyer).PlaceAsync(new PurchaseOrderStep(id, approved.UpdatedAt), Cancellation);
        var placed = await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        var oneSack = new ReceiptDetail(0, null, ReceiptStatus.Draft, placed.OrderedOn, mills, "DR-1", null, null, null, null,
            [new ReceiptLineDetail(flour, sack, 1m, string.Empty, null, Location.WarehouseId, string.Empty, null, false, null, PurchaseOrderLineId: placed.Lines.Single().Id)]);
        await On<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(id, oneSack, placed.UpdatedAt), Cancellation);
        var draftSaved = await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (await On<IPurchaseOrderStockEditor>(buyer).GetAsync(id, Cancellation)).ReceiveDraft!.Lines.Single().UnitPrice.Should().Be(1125m);
        var number = await On<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(new PurchaseOrderStockRequest(id, oneSack, draftSaved.UpdatedAt), Cancellation);
        number.Should().Be("RR-2026-0001");
        (await On<IPurchaseOrderStockEditor>(buyer).GetAsync(id, Cancellation)).Received.Single().Should().Match<ReceivedOrderLine>(l => l.Number == "RR-2026-0001" && l.Quantity == 1m);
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
        reopened.Status.Should().Be(PurchaseOrderStatus.PartlyReceived);
        await On<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(id, reopened.UpdatedAt, "Changed our mind"), Cancellation);

        (await On<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Single().Should().Match<PurchaseOrderSummary>(
            o => o.Number == "PO-2026-0001" && o.Status == PurchaseOrderStatus.ClosedShort && o.Total == 5040m);
        (await On<IApprovalQueries>(manager).GetWaitingAsync(Cancellation)).Total.Should().Be(0);

        var other = await On<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(draft with { Id = 0, Number = null, Lines = [new PurchaseOrderLineDetail(0, flour, sack, 1m, 1000m)] }, null), Cancellation);
        var otherDraft = await On<IPurchaseOrderQueries>(buyer).GetAsync(other, Cancellation);
        var otherId = await On<IPurchaseOrderEditor>(buyer).SubmitAsync(new PurchaseOrderSaveRequest(otherDraft, otherDraft.UpdatedAt), Cancellation);
        var otherSubmitted = await On<IPurchaseOrderQueries>(buyer).GetAsync(otherId, Cancellation);
        await On<IPurchaseOrderEditor>(manager).DeclineAsync(new PurchaseOrderStep(otherId, otherSubmitted.UpdatedAt, "No"), Cancellation);
        var declined = await On<IPurchaseOrderQueries>(buyer).GetAsync(otherId, Cancellation);
        await On<IPurchaseOrderEditor>(buyer).CancelAsync(new PurchaseOrderStep(otherId, declined.UpdatedAt, "Fine"), Cancellation);
        var third = await On<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(otherDraft with { Id = 0 }, null), Cancellation);
        await On<IPurchaseOrderEditor>(buyer).DeleteAsync(new PurchaseOrderStep(third, (await On<IPurchaseOrderQueries>(buyer).GetAsync(third, Cancellation)).UpdatedAt), Cancellation);
        (await On<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Should().HaveCount(2);

        // A numbered order is an administrator's to delete, and only while nothing has come against it.
        await SeedUserAsync("admin", isAdministrator: true);
        using var admin = NewPc();
        await On<ISignIn>(admin).SignInAsync(new SignInRequest("admin", TestPassword, "SERVER"), Cancellation);
        var cancelledAt = (await On<IPurchaseOrderQueries>(buyer).GetAsync(otherId, Cancellation)).UpdatedAt;
        var buyers = () => On<IPurchaseOrderEditor>(buyer).DeleteAsync(new PurchaseOrderStep(otherId, cancelledAt), Cancellation);
        await buyers.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0002 has been submitted, so it's kept: cancel it instead. Only an administrator can delete it.");
        var closedAt = (await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation)).UpdatedAt;
        var received = () => On<IPurchaseOrderEditor>(admin).DeleteAsync(new PurchaseOrderStep(id, closedAt), Cancellation);
        await received.Should().ThrowAsync<BusinessRuleException>().WithMessage("RR-2026-0001 came against PO-2026-0001, so it's kept.", "completed, there's nothing more to do with it");
        await On<IPurchaseOrderEditor>(admin).DeleteAsync(new PurchaseOrderStep(otherId, cancelledAt), Cancellation);
        (await On<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Select(o => o.Number).Should().Equal("PO-2026-0001");
    }

    [Test]
    public async Task A_return_to_the_supplier_goes_over_the_wire()
    {
        var (buyer, manager, flour, sack, mills) = await WorldAsync();
        using var _ = buyer;
        using var __ = manager;
        await On<IReceiptEditor>(buyer).PostAsync(new ReceiptSaveRequest(new ReceiptDetail(0, null, ReceiptStatus.Draft, new DateOnly(2026, 12, 9), mills, null, null, null, null, null,
            [new ReceiptLineDetail(flour, sack, 1m, "L1", null, Location.WarehouseId, string.Empty, null, false, null)]), null), Cancellation);
        var lot = (await On<ISupplierReturnQueries>(buyer).GetChoicesAsync(Cancellation)).Lots.Single();
        var request = new SupplierReturnSaveRequest(new SupplierReturnDetail(0, null, ReceiptStatus.Draft, new DateOnly(2026, 12, 9), mills, "Torn", null, null, null,
            [new SupplierReturnLineDetail(flour, lot.LotId, lot.LocationId, lot.Sublocation, 5m)]), null);

        var draft = await On<ISupplierReturnEditor>(buyer).SaveAsync(request, Cancellation);
        await On<ISupplierReturnEditor>(buyer).DeleteAsync(draft, Cancellation);
        var id = await On<ISupplierReturnEditor>(buyer).PostAsync(request, Cancellation);

        (await On<ISupplierReturnQueries>(buyer).ListAsync(Cancellation)).Single().Number.Should().Be("RTV-2026-0001");
        (await On<ISupplierReturnQueries>(buyer).GetAsync(id, Cancellation)).Lines.Single().Quantity.Should().Be(5m);
    }

    private async Task<(ServiceProvider Buyer, ServiceProvider Manager, int Flour, int Sack, int Mills)> WorldAsync()
    {
        await SeedUserAsync("buyer", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true),
            Right(AccessArea.Receiving, edit: true), Right(AccessArea.PurchaseOrders, edit: true),
        ]);
        await SeedUserAsync("manager", rights: [Right(AccessArea.PurchaseOrders, approve: true)]);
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
