using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockReturns;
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

        var choices = await On<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation);
        choices.Prices.Single().LastPrice.Should().Be(1250m);
        choices.Figures!.Single().ItemId.Should().Be(flour, "what the item list tells of it goes over the wire too");
        var due = (await On<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Single();
        var made = await On<IPurchaseOrderEditor>(buyer).MakeOrdersAsync(new MakeOrdersRequest([new MakeOrderLine(flour, mills, sack, due.Suggested, 1250m)]), Cancellation);
        var draft = await On<IPurchaseOrderQueries>(buyer).GetAsync(made.Single(), Cancellation);
        var saved = await On<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(
                draft with
                {
                    Remarks = "Rush", SupplierReference = "Q-77", LocationId = Location.WarehouseId, TaxingSchemeId = TaxingScheme.VatId, VatType = VatType.Inclusive,
                    Lines = [draft.Lines.Single() with { Discount = 10m, IsDiscountPercent = true }],
                },
                draft.UpdatedAt),
            Cancellation);
        var id = saved;
        var placed = await On<IPurchaseOrderQueries>(manager).GetAsync(id, Cancellation);
        (draft.TaxingSchemeId, draft.TaxRate).Should().Be(((int?)null, 0m), "Reorder Stock's order for a supplier with no scheme names none");
        (placed.Number, placed.Status, placed.SupplierReference, placed.LocationId, placed.TaxName, placed.TaxRate, placed.VatType)
            .Should().Be(($"PO-{DateTime.Today.Year}-0001", PurchaseOrderStatus.Placed, "Q-77", (int?)Location.WarehouseId, "VAT", 12m, (VatType?)VatType.Inclusive));
        placed.Lines.Single().Should().Match<PurchaseOrderLineDetail>(l => l.Discount == 10m && l.IsDiscountPercent);
        var oneSack = Came(flour, sack, 1m, reference: "DR-1") with { PurchaseOrderLineId = placed.Lines.Single().Id, ReceivedOn = placed.OrderedOn };
        await On<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(id, [oneSack], placed.UpdatedAt), Cancellation);
        var came = await On<IPurchaseOrderStockEditor>(buyer).GetAsync(id, Cancellation);
        came.Received.Single().Should().Match<ReceivedLineDetail>(
            l => l.UnitPrice == 1125m && l.BringsStock && l.Reference == "DR-1", "a sack at 1,250 less 10%");
        var afterFirst = await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await On<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(
            id, [.. came.Received, oneSack with { Sublocation = "B2" }], afterFirst.UpdatedAt), Cancellation);
        var both = await On<IPurchaseOrderStockEditor>(buyer).GetAsync(id, Cancellation);
        both.Received.Select(l => l.Sublocation).Should().Equal("", "B2");
        var atB2 = both.Received.Single(l => l.Sublocation == "B2");
        var sources = await On<IStockReturnQueries>(buyer).SourcesAsync(ReturnDirection.ToSupplier, placed.SupplierId, Cancellation);
        sources.Select(r => (r.FormNumber, r.Quantity)).Should().Equal(($"PO-{DateTime.Today.Year}-0001", 25m), ($"PO-{DateTime.Today.Year}-0001", 25m));
        var returnId = await On<IStockReturnEditor>(buyer).ReturnAsync(new StockReturnSaveRequest(new StockReturnDetail(
            0, string.Empty, ReturnDirection.ToSupplier, ReturnStatus.Draft, placed.OrderedOn, placed.SupplierId, null, "RS-1", null, 0, null, null,
            [new StockReturnLineDetail(0, atB2.Id, null, 10m, atB2.LocationId, "B2", placed.OrderedOn, "Wet")]), null), Cancellation);
        var back = await On<IStockReturnQueries>(buyer).GetAsync(returnId, Cancellation);
        (back.Number, back.Status, back.Lines.Single().SettledStandardQuantity).Should().Be(($"RTN-{DateTime.Today.Year}-0001", ReturnStatus.Returned, 10m));
        (await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation)).Lines.Single().ReturnedStandardQuantity.Should().Be(10m);
        placed = await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await On<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(id, placed.UpdatedAt, "Changed our mind"), Cancellation);
        var completed = await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await On<IPurchaseOrderEditor>(buyer).ReopenAsync(new PurchaseOrderStep(id, completed.UpdatedAt), Cancellation);
        var reopened = await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        reopened.Status.Should().Be(PurchaseOrderStatus.PartlyReceived, "reopening leaves what came (docs/adr/0045)");
        await On<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(id, reopened.UpdatedAt, "Changed our mind"), Cancellation);

        (await On<ISupplierEditor>(buyer).GetOrdersAsync(placed.SupplierId, Cancellation)).Should().Contain(o => o.Id == placed.Id && o.Number == placed.Number && o.OrderedOn == placed.OrderedOn && o.Total == 4500m);
        (await On<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Single().Should().Match<PurchaseOrderSummary>(
            o => o.Number == $"PO-{DateTime.Today.Year}-0001" && o.Status == PurchaseOrderStatus.ClosedShort && !o.AllIn);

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
        await buyers.Should().ThrowAsync<BusinessRuleException>().WithMessage($"PO-{DateTime.Today.Year}-0002 is numbered, so it is kept: cancel it instead. Only an administrator can delete it.");
        var closedAt = (await On<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation)).UpdatedAt;
        var received = () => On<IPurchaseOrderEditor>(admin).DeleteAsync(new PurchaseOrderStep(id, closedAt), Cancellation);
        await received.Should().ThrowAsync<BusinessRuleException>().WithMessage($"Goods were received on PO-{DateTime.Today.Year}-0001, so it is kept.", "completed, there is nothing more to do with it");
        await On<IPurchaseOrderEditor>(admin).DeleteAsync(new PurchaseOrderStep(otherId, cancelledAt), Cancellation);
        (await On<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Select(o => o.Number).Should().Equal($"PO-{DateTime.Today.Year}-0001");

        // Receive Everything: the rows saved into stock and the order completed in one round trip.
        var thirdId = await On<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(draft with { Id = 0, Number = null, Lines = [new PurchaseOrderLineDetail(0, flour, sack, 1m, 1000m)] }, null), Cancellation);
        var third = await On<IPurchaseOrderQueries>(buyer).GetAsync(thirdId, Cancellation);
        var everything = oneSack with { PurchaseOrderLineId = third.Lines.Single().Id };
        await On<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(thirdId, [everything], third.UpdatedAt, Completes: true), Cancellation);
        (await On<IPurchaseOrderQueries>(buyer).GetAsync(thirdId, Cancellation)).Status.Should().Be(PurchaseOrderStatus.Received);
    }

    private async Task<(ServiceProvider Buyer, ServiceProvider Manager, int Flour, int Sack, int Mills)> WorldAsync()
    {
        await SeedUserAsync("buyer", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true),
            Right(AccessArea.Receiving, edit: true), Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.Returns, edit: true),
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
            0, "Flour", null, null, kg, sack, 25m, null, null, 50m, 100m, mills, null, null, string.Empty, null, true, null, null, []), null), Cancellation);
        await SeedSupplierPriceAsync(flour, mills, 1250m);
        return (buyer, manager, flour, sack, mills);
    }
}
