using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockReturns;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Purchasing;

/// <summary>Purchasing (docs/adr/0024, 0027, 0041): reorder → an open order → a partial receipt → completing short.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PurchaseOrderEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    public async Task Reorder_to_an_open_order_to_a_partial_receipt_to_completing_short()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;

        var due = (await UseCase<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Single();
        (due.Name, due.Suggested, due.Unit, due.Supplier, due.UnitPrice).Should().Be(("Flour", 4m, "sk", "Mills Co", (decimal?)1250m));
        var id = (await UseCase<IPurchaseOrderEditor>(buyer).MakeOrdersAsync(
            new MakeOrdersRequest([new MakeOrderLine(due.ItemId, due.SupplierId!.Value, due.UnitId, due.Suggested, due.UnitPrice!.Value)]), Cancellation)).Single();
        var made = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (made.Number, made.Status).Should().Be(($"PO-{DateTime.Today.Year}-0001", PurchaseOrderStatus.Placed), "an order is open as it is made: no approval, nothing to place");
        (await UseCase<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Should().BeEmpty("4 sacks are on order");

        await SettleAsync(buyer, id, made.UpdatedAt, Receipt(w, made.Lines.Single().Id, 3m));
        var partly = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (partly.Status, partly.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.PartlyReceived, 75m));
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(id, partly.UpdatedAt, "Out of stock at the mill"), Cancellation);

        (await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation)).Status.Should().Be(PurchaseOrderStatus.ClosedShort);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(75m);
        (await UseCase<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Should().BeEmpty("75 kg is above the 50 kg reorder point");
    }

    [Test]
    public async Task An_order_saved_a_first_time_is_numbered_and_open_and_one_from_before_that_waited_for_approval_reads_as_open()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await OpenAsync(w);
        await using (var db = CreateDbContext())
        {
            var waiting = await db.PurchaseOrders.SingleAsync(o => o.Id == id, Cancellation);
            waiting.Status = PurchaseOrderStatus.Submitted;
            await db.SaveChangesAsync(Cancellation);
        }

        var order = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (order.Number, order.Status).Should().Be(("PO-2026-0001", PurchaseOrderStatus.Placed));
        (await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Single().Status.Should().Be(PurchaseOrderStatus.Placed);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(order with { Remarks = "Rush" }, order.UpdatedAt), Cancellation);
        await using var check = CreateDbContext();
        (await check.PurchaseOrders.AsNoTracking().SingleAsync(Cancellation)).Status.Should().Be(PurchaseOrderStatus.Placed, "stored as open at its next save");
    }

    [Test]
    public async Task More_than_was_ordered_comes_in_on_its_line_and_the_order_stays_open_until_completed_with_no_reason()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);

        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, Receipt(w, placed.Lines.Single().Id, 5m), placed.UpdatedAt), Cancellation);
        var order = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(placed.Id, order.UpdatedAt), Cancellation);

        (order.Status, order.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.PartlyReceived, 125m), "5 sacks came of the 4 ordered");
        (await GetAsync(w, placed.Id)).Status.Should().Be(PurchaseOrderStatus.Received, "nothing is still to come, so it needs no reason");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(125m);
        (await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Single().ReceivedPercent.Should().Be(100m);
    }

    [Test]
    public async Task The_list_says_how_much_of_an_order_has_come_and_more_on_one_line_doesnt_make_up_for_another()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var queries = UseCase<IPurchaseOrderQueries>(buyer);
        var line = new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m);
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(New(w) with { Lines = [line, line] }, null), Cancellation);
        var placed = await GetAsync(w, id);
        async Task<(decimal, bool)> ListedAsync()
        {
            var listed = (await queries.ListAsync(Cancellation)).Single();
            return (listed.ReceivedPercent, listed.AllIn);
        }

        (await ListedAsync()).Should().Be((0m, false));

        await SettleAsync(buyer, id, placed.UpdatedAt, Receipt(w, placed.Lines[0].Id, 8m));
        (await ListedAsync()).Should().Be((50m, false), "8 sacks came, all on the first line's 4");

        var received = await GetAsync(w, id);
        await SettleAsync(buyer, id, received.UpdatedAt, [.. Receipt(w, placed.Lines[0].Id, 4m), .. Receipt(w, placed.Lines[1].Id, 4m)]);
        (await ListedAsync()).Should().Be((100m, true));
    }

    [Test]
    public async Task An_order_completed_short_asks_why_and_reopened_keeps_what_came_and_takes_the_rest()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var lineId = placed.Lines.Single().Id;
        var editor = UseCase<IPurchaseOrderEditor>(buyer);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await SettleAsync(buyer, placed.Id, placed.UpdatedAt, Receipt(w, lineId, 3m));
        var partly = await GetAsync(w, placed.Id);

        var noReason = () => editor.CompleteAsync(new PurchaseOrderStep(placed.Id, partly.UpdatedAt), Cancellation);
        await noReason.Should().ThrowAsync<BusinessRuleException>();
        await editor.CompleteAsync(new PurchaseOrderStep(placed.Id, partly.UpdatedAt, "Mill out of stock"), Cancellation);
        var completed = await GetAsync(w, placed.Id);
        var moreOnCompleted = async () => await SettleAsync(buyer, placed.Id, completed.UpdatedAt, Receipt(w, lineId, 1m));
        await moreOnCompleted.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 is completed: reopen it for goods to come in on it again.");

        await editor.ReopenAsync(new PurchaseOrderStep(placed.Id, completed.UpdatedAt), Cancellation);
        var reopened = await GetAsync(w, placed.Id);
        var reopenAgain = () => editor.ReopenAsync(new PurchaseOrderStep(placed.Id, reopened.UpdatedAt), Cancellation);
        await reopenAgain.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 is partly received, not completed or cancelled.");

        (completed.Status, completed.Reason).Should().Be((PurchaseOrderStatus.ClosedShort, "Mill out of stock"));
        (reopened.Status, reopened.Reason, reopened.Lines.Single().ReceivedStandardQuantity).Should().Be(
            (PurchaseOrderStatus.PartlyReceived, (string?)null, 75m), "reopening leaves what came in stock and on the order (docs/adr/0045)");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(75m);

        var came = (await stock.GetAsync(placed.Id, Cancellation)).Received;
        await SettleAsync(buyer, placed.Id, await SavedAtAsync(buyer, placed.Id), [.. came, .. Receipt(w, lineId, 1m)]);
        var full = await GetAsync(w, placed.Id);
        full.Status.Should().Be(PurchaseOrderStatus.PartlyReceived, "all 4 sacks came, but only Complete Order completes it");
        await editor.CompleteAsync(new PurchaseOrderStep(placed.Id, full.UpdatedAt), Cancellation);
        (await GetAsync(w, placed.Id)).Status.Should().Be(PurchaseOrderStatus.Received);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(100m);
    }

    [Test]
    public async Task A_reopened_orders_line_nothing_came_on_changes_item_or_goes_and_the_one_that_came_stays()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var sugar = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "Sugar", null, null, w.Kg, w.Sack, 50m, null, null, 50m, 100m, w.Mills, null, null, string.Empty, null, true, null, null, []), null), Cancellation);
        await SeedSupplierPriceAsync(sugar, w.Mills, 2400m);
        var editor = UseCase<IPurchaseOrderEditor>(buyer);
        var placed = await GetAsync(w, await editor.SaveAsync(new PurchaseOrderSaveRequest(
            New(w) with { Lines = [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m), new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 2m, 1250m)] }, null), Cancellation));
        var (first, second) = (placed.Lines[0].Id, placed.Lines[1].Id);
        await SettleAsync(buyer, placed.Id, placed.UpdatedAt, Receipt(w, first, 3m));
        await editor.CompleteAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id), "Mill out of stock"), Cancellation);
        await editor.ReopenAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);
        var reopened = await GetAsync(w, placed.Id);

        var cameGone = () => editor.SaveAsync(new PurchaseOrderSaveRequest(reopened with { Lines = [reopened.Lines[1]] }, reopened.UpdatedAt), Cancellation);
        await cameGone.Should().ThrowAsync<BusinessRuleException>().WithMessage("Goods have been received against Flour on PO-2026-0001, so its line stays.");
        await editor.SaveAsync(new PurchaseOrderSaveRequest(
            reopened with { Lines = [reopened.Lines[0], reopened.Lines[1] with { ItemId = sugar, Quantity = 1m, UnitPrice = 2400m }] }, reopened.UpdatedAt), Cancellation);

        var order = await GetAsync(w, placed.Id);
        order.Lines.Select(l => (l.Id == first, l.ItemId, l.StandardQuantity, l.ReceivedStandardQuantity))
            .Should().Equal([(true, w.Flour, 100m, 75m), (false, sugar, 50m, 0m)], "the line nothing came on orders sugar now, at a sack of 50 kg");
        (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(placed.Id, Cancellation)).Received.Single()
            .Should().Match<ReceivedLineDetail>(l => l.PurchaseOrderLineId == first && l.ItemId == w.Flour && l.Quantity == 3m);
    }

    [Test]
    public async Task A_partly_received_orders_line_changes_but_orders_no_less_than_came_and_what_came_takes_its_new_price()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var open = await GetAsync(w, await OpenAsync(w));
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(
            new PurchaseOrderStockRequest(open.Id, Receipt(w, open.Lines.Single().Id, 1m), open.UpdatedAt), Cancellation);
        var received = await GetAsync(w, open.Id);
        var lessThanCame = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(received with { Lines = [received.Lines.Single() with { Quantity = 0.5m }] }, received.UpdatedAt), Cancellation);
        await lessThanCame.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: 1 of Flour was received, so it cannot order less than that.");
        var laterThanCame = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(received with { OrderedOn = Today.AddDays(3) }, received.UpdatedAt), Cancellation);
        await laterThanCame.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001's goods were received on Dec 9, so it cannot be dated after that.");
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(received with { Remarks = "Price confirmed", Lines = [received.Lines.Single() with { Quantity = 9m, UnitPrice = 1300m, Discount = 100m }] }, received.UpdatedAt),
            Cancellation);

        var after = await GetAsync(w, open.Id);
        (after.Remarks, after.Lines.Single().Quantity, after.Lines.Single().UnitPrice, after.Lines.Single().ReceivedStandardQuantity, after.Status)
            .Should().Be(("Price confirmed", 9m, 1300m, 25m, PurchaseOrderStatus.PartlyReceived));
        await using var db = CreateDbContext();
        (await db.ReceivedLines.AsNoTracking().SingleAsync(Cancellation)).UnitPrice.Should().Be(1200m, "the sack that came is priced as the order now is, after its discount");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(25m, "the stock that came stays");
    }

    [Test]
    public async Task A_save_leaves_the_suppliers_price_as_it_came_and_a_line_goods_came_on_keeps_its_item()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var older = await GetAsync(w, await OpenAsync(w));
        await OpenAsync(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1300m));
        await SettleAsync(buyer, older.Id, older.UpdatedAt, Receipt(w, older.Lines.Single().Id, 1m));
        var received = await GetAsync(w, older.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(received with { Remarks = "Call first" }, received.UpdatedAt), Cancellation);

        (await LastPriceAsync()).Should().Be(1250m, "the newer order, at 1,300, has not come");

        var sugar = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "Sugar", null, null, w.Kg, w.Sack, 50m, null, null, null, null, w.Mills, null, null, string.Empty, null, true, null, null, []), null), Cancellation);
        var remarked = await GetAsync(w, older.Id);
        var toSugar = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(remarked with { Lines = [remarked.Lines.Single() with { ItemId = sugar, UnitPrice = 2000m }] }, remarked.UpdatedAt), Cancellation);

        await toSugar.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: goods have been received against it, so it stays Flour in its unit.");
        (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(older.Id, Cancellation)).Received.Single().ItemId.Should().Be(w.Flour);
        (await LastPriceAsync()).Should().Be(1250m);
        (await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation)).Prices.Should().NotContain(p => p.ItemId == sugar, "the save was refused whole");

        async Task<decimal?> LastPriceAsync() =>
            (await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation)).Prices.Single(p => p.SupplierId == w.Mills && p.ItemId == w.Flour).LastPrice;
    }

    [Test]
    public async Task An_orders_tax_is_its_schemes_until_goods_come_then_the_one_it_kept_and_the_suppliers_price_is_before_discount_with_VAT()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(New(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1300m, Discount: 50m)) with { TaxingSchemeId = TaxingScheme.VatId }, null),
            Cancellation);
        var open = await GetAsync(w, id);
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(id, Receipt(w, open.Lines.Single().Id, 1m), open.UpdatedAt), Cancellation);
        await RateVatAsync(buyer, 10m);
        var received = await GetAsync(w, id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(received with { Remarks = "Kept" }, received.UpdatedAt), Cancellation);
        var onAnother = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(received with { TaxingSchemeId = TaxingScheme.NoTaxId }, received.UpdatedAt), Cancellation);

        (open.TaxingSchemeId, open.TaxName, open.TaxRate).Should().Be(((int?)TaxingScheme.VatId, "VAT", 12m), "the scheme's name and rate as it is saved");
        (await GetAsync(w, id)).TaxRate.Should().Be(12m, "received into, it keeps its rate");
        (await UseCase<ISupplierEditor>(buyer).GetOrdersAsync(w.Mills, Cancellation)).Single().Total.Should().Be(5600m, "4 sacks at 1,250 after discount, and 12% VAT");
        await onAnother.Should().ThrowAsync<BusinessRuleException>("goods have come, so its taxing scheme stays");
        var choices = await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation);
        choices.TaxingSchemes.Single(t => t.Id == TaxingScheme.VatId).Rate.Should().Be(10m);
        choices.Prices.Single(p => p.SupplierId == w.Mills && p.ItemId == w.Flour).LastPrice.Should().Be(1456m, "1,300 before discount, and the 12% it came at");
        choices.LastPrices.Single(p => p.ItemId == w.Flour).StandardUnitPrice.Should().Be(52m, "1,300 a sack of 25 kg");
    }

    [Test]
    public async Task An_order_nothing_has_come_against_takes_its_schemes_rate_at_its_next_save()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(New(w) with { TaxingSchemeId = TaxingScheme.VatId }, null), Cancellation);
        await RateVatAsync(buyer, 10m);

        (await UseCase<ISupplierEditor>(buyer).GetOrdersAsync(w.Mills, Cancellation)).Single().Total.Should().Be(5600m, "listed at the 12% it was saved at");
        var open = await GetAsync(w, id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(open, open.UpdatedAt), Cancellation);
        (await UseCase<ISupplierEditor>(buyer).GetOrdersAsync(w.Mills, Cancellation)).Single().Total.Should().Be(5500m, "saved again at the scheme's 10%");
    }

    [Test]
    public async Task An_order_with_no_scheme_picked_takes_its_suppliers_else_none_and_an_inactive_one_is_refused()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var noTax = (await UseCase<ITaxingSchemeEditor>(buyer).GetAllAsync(Cancellation)).Single(t => t.Id == TaxingScheme.NoTaxId);
        await UseCase<ITaxingSchemeEditor>(buyer).SaveAsync(new([], [noTax with { Rate = 5m }], []), Cancellation);
        var plain = await GetAsync(w, await OpenAsync(w));
        var mills = (await UseCase<ISupplierEditor>(buyer).ListAsync(Cancellation)).Single();
        await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(mills with { TaxingSchemeId = TaxingScheme.VatId }, mills.UpdatedAt), Cancellation);
        var theirs = await GetAsync(w, await OpenAsync(w));
        var schemes = UseCase<ITaxingSchemeEditor>(buyer);
        await schemes.SaveAsync(new([new TaxingSchemeDetail(0, "Old VAT", "VAT", 10m, false)], [], []), Cancellation);
        var old = (await schemes.GetAllAsync(Cancellation)).Single(t => t.Name == "Old VAT").Id;
        var onOld = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(New(w) with { TaxingSchemeId = old }, null), Cancellation);

        (plain.TaxingSchemeId, plain.TaxName, plain.TaxRate).Should().Be(((int?)null, "", 0m), "Mills Co had no scheme then, and No Tax, whatever its rate, is not assumed");
        (theirs.TaxingSchemeId, theirs.TaxRate).Should().Be(((int?)TaxingScheme.VatId, 12m), "Mills Co's orders start on VAT");
        await onOld.Should().ThrowAsync<BusinessRuleException>().WithMessage("That taxing scheme is no longer in use. Select another.");
    }

    [Test]
    public async Task An_inactive_location_and_a_delivery_expected_before_the_order_are_refused()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await UseCase<ILocationEditor>(buyer).SaveAsync(new([new LocationDetail(0, "Old Room", false, [])], [], []), Cancellation);
        var oldRoom = (await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation)).Locations.Single(l => l.Name == "Old Room").Id;
        var open = await GetAsync(w, await OpenAsync(w));

        var intoOldRoom = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(New(w) with { LocationId = oldRoom }, null), Cancellation);
        var expectedEarly = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(open with { ExpectedOn = Today.AddDays(-1) }, open.UpdatedAt), Cancellation);

        await intoOldRoom.Should().ThrowAsync<BusinessRuleException>().WithMessage("That location is no longer in use. Select another to receive into.");
        await expectedEarly.Should().ThrowAsync<BusinessRuleException>().WithMessage("The delivery cannot be expected before the order.");
    }

    [Test]
    public async Task Make_purchase_orders_puts_each_order_on_its_suppliers_taxing_scheme()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var mills = (await UseCase<ISupplierEditor>(buyer).ListAsync(Cancellation)).Single();
        await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(mills with { TaxingSchemeId = TaxingScheme.VatId }, mills.UpdatedAt), Cancellation);

        var id = (await UseCase<IPurchaseOrderEditor>(buyer).MakeOrdersAsync(
            new MakeOrdersRequest([new MakeOrderLine(w.Flour, w.Mills, w.Sack, 2m, 1250m)]), Cancellation)).Single();

        var made = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (made.TaxingSchemeId, made.TaxName, made.TaxRate).Should().Be(((int?)TaxingScheme.VatId, "VAT", 12m));
        var choices = await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation);
        choices.SupplierSchemes.Should().Equal(new SupplierTaxingScheme(w.Mills, TaxingScheme.VatId));
        choices.TaxingSchemes.Select(t => t.Name).Should().Equal("No Tax", "VAT");
    }

    [Test]
    public async Task An_order_nothing_came_against_is_cancelled_with_why_and_kept()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await OpenAsync(w);

        var noReason = async () => await UseCase<IPurchaseOrderEditor>(buyer).CancelAsync(new PurchaseOrderStep(id, await SavedAtAsync(buyer, id)), Cancellation);
        await noReason.Should().ThrowAsync<BusinessRuleException>();
        await UseCase<IPurchaseOrderEditor>(buyer).CancelAsync(new PurchaseOrderStep(id, await SavedAtAsync(buyer, id), "Bought elsewhere"), Cancellation);

        var cancelled = await GetAsync(w, id);
        (cancelled.Status, cancelled.Reason).Should().Be((PurchaseOrderStatus.Cancelled, "Bought elsewhere"));
        var deleting = async () => await UseCase<IPurchaseOrderEditor>(buyer).DeleteAsync(new PurchaseOrderStep(id, await SavedAtAsync(buyer, id)), Cancellation);
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 is numbered, so it is kept*");
    }

    [Test]
    public async Task An_administrator_deletes_a_numbered_order_at_any_step_while_nothing_has_come_in_on_it()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var editor = UseCase<IPurchaseOrderEditor>(admin);
        var approved = await OpenAsync(w);
        var placed = await PlacedAsync(w);
        var cancelled = await OpenAsync(w);
        await UseCase<IPurchaseOrderEditor>(buyer).CancelAsync(new PurchaseOrderStep(cancelled, await SavedAtAsync(buyer, cancelled), "Bought elsewhere"), Cancellation);
        var came = await PlacedAsync(w);
        await SettleAsync(buyer, came.Id, came.UpdatedAt, Receipt(w, came.Lines.Single().Id, 1m));

        var buyers = async () => await UseCase<IPurchaseOrderEditor>(buyer).DeleteAsync(new PurchaseOrderStep(approved, await SavedAtAsync(buyer, approved)), Cancellation);
        await buyers.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("PO-2026-0001 is numbered, so it is kept: cancel it instead. Only an administrator can delete it.");
        var stale = async () => await editor.DeleteAsync(new PurchaseOrderStep(came.Id, came.UpdatedAt), Cancellation);
        await stale.Should().ThrowAsync<BusinessRuleException>("its Receive tab was saved since it was opened");
        await editor.DeleteAsync(new PurchaseOrderStep(approved, await SavedAtAsync(buyer, approved)), Cancellation);
        await editor.DeleteAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await editor.DeleteAsync(new PurchaseOrderStep(cancelled, await SavedAtAsync(buyer, cancelled)), Cancellation);
        var received = async () => await editor.DeleteAsync(new PurchaseOrderStep(came.Id, await SavedAtAsync(buyer, came.Id)), Cancellation);

        await received.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("Goods were received on PO-2026-0004, so it is kept: complete it instead.", "what came stays with the order it came on");
        (await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Select(o => o.Number).Should().Equal("PO-2026-0004");
        await using (var db = CreateDbContext())
        {
            (await db.ReceivedLines.CountAsync(Cancellation)).Should().Be(1, "the orders deleted had nothing come in on them");
        }

        admin.GetRequiredService<RecordedChanges>().Published.Should().Contain([(ChangeArea.PurchaseOrders, placed.Id)]);
    }

    [Test]
    public async Task A_partly_received_order_takes_new_lines_and_changes_or_loses_those_nothing_came_against_but_keeps_the_one_that_came()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await GetAsync(w, await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(
            New(w) with { Lines = [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m), new PurchaseOrderLineDetail(0, w.Flour, w.Kg, 10m, 50m)] }, null), Cancellation));
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, Receipt(w, placed.Lines[0].Id, 1m), placed.UpdatedAt), Cancellation);
        var partly = await GetAsync(w, placed.Id);
        var editor = UseCase<IPurchaseOrderEditor>(buyer);

        var cameGone = () => editor.SaveAsync(new PurchaseOrderSaveRequest(partly with { Lines = [partly.Lines[1]] }, partly.UpdatedAt), Cancellation);
        await cameGone.Should().ThrowAsync<BusinessRuleException>().WithMessage("Goods have been received against Flour on PO-2026-0001, so its line stays.");
        await editor.SaveAsync(new PurchaseOrderSaveRequest(
            partly with { OrderedOn = Today.AddDays(-1), Lines = [partly.Lines[0] with { Quantity = 5m }, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 2m, 1250m)] },
            partly.UpdatedAt), Cancellation);

        var after = await GetAsync(w, placed.Id);
        (after.OrderedOn, after.Status).Should().Be((Today.AddDays(-1), PurchaseOrderStatus.PartlyReceived));
        after.Lines.Select(l => (l.Id == partly.Lines[0].Id, l.Quantity, l.UnitId, l.ReceivedStandardQuantity))
            .Should().Equal((true, 5m, w.Sack, 25m), (false, 2m, w.Sack, 0m));
    }

    [Test]
    public async Task A_completed_order_is_edited_without_undoing_what_came_and_is_open_again_once_more_is_to_come()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var editor = UseCase<IPurchaseOrderEditor>(buyer);
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, Receipt(w, placed.Lines.Single().Id, 4m), placed.UpdatedAt), Cancellation);
        await editor.CompleteAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);
        var completed = await GetAsync(w, placed.Id);

        await editor.SaveAsync(new PurchaseOrderSaveRequest(completed with { SupplierReference = "INV-88", Lines = [completed.Lines.Single() with { UnitPrice = 1300m }] }, completed.UpdatedAt), Cancellation);
        var repriced = await GetAsync(w, placed.Id);
        await editor.SaveAsync(new PurchaseOrderSaveRequest(repriced with { Lines = [repriced.Lines.Single() with { Quantity = 6m }] }, repriced.UpdatedAt), Cancellation);
        var more = await GetAsync(w, placed.Id);

        (completed.Status, repriced.Status, repriced.SupplierReference, repriced.Lines.Single().UnitPrice).Should().Be(
            (PurchaseOrderStatus.Received, PurchaseOrderStatus.Received, "INV-88", 1300m), "a price corrected leaves it completed");
        (more.Status, more.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.PartlyReceived, 100m), "2 sacks more are to come");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(100m);
        await using var db = CreateDbContext();
        (await db.ReceivedLines.AsNoTracking().SingleAsync(Cancellation)).Should().Match<ReceivedLine>(
            l => l.Quantity == 4m && l.UnitPrice == 1300m, "what came stays, at the price the order now gives it");
    }

    [Test]
    public async Task A_completed_order_more_came_on_is_corrected_leaving_the_prices_it_didnt_change()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var editor = UseCase<IPurchaseOrderEditor>(buyer);
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, Receipt(w, placed.Lines.Single().Id, 5m), placed.UpdatedAt), Cancellation);
        await editor.CompleteAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await using (var db = CreateDbContext())
        {
            // Since the goods came: a sack of flour is 50 kg now, and the RR line was posted at an older price.
            await db.Items.Where(i => i.Id == w.Flour).ExecuteUpdateAsync(set => set.SetProperty(i => i.PurchasingFactor, (decimal?)50m), Cancellation);
            await db.ReceivedLines.ExecuteUpdateAsync(set => set.SetProperty(l => l.UnitPrice, (decimal?)1100m), Cancellation);
        }

        var completed = await GetAsync(w, placed.Id);
        await editor.SaveAsync(new PurchaseOrderSaveRequest(completed with { Remarks = "Invoice checked" }, completed.UpdatedAt), Cancellation);
        var remarked = await GetAsync(w, placed.Id);
        (remarked.Status, remarked.Lines.Single().StandardQuantity).Should().Be((PurchaseOrderStatus.Received, 100m),
            "5 sacks came on 4 ordered, and the sacks ordered stay 25 kg each");
        (await ReceiptPriceAsync()).Should().Be(1100m, "the save changed no price");

        await editor.SaveAsync(new PurchaseOrderSaveRequest(remarked with { Lines = [remarked.Lines.Single() with { UnitPrice = 1300m }] }, remarked.UpdatedAt), Cancellation);
        (await ReceiptPriceAsync()).Should().Be(1300m);
        (await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation)).Prices.Single(p => p.SupplierId == w.Mills && p.ItemId == w.Flour).LastPrice
            .Should().Be(1300m, "the latest that came of it, a sack costing what it did whatever it holds now");

        async Task<decimal?> ReceiptPriceAsync()
        {
            await using var db = CreateDbContext();
            return (await db.ReceivedLines.AsNoTracking().SingleAsync(Cancellation)).UnitPrice;
        }
    }

    [Test]
    public async Task A_completed_short_orders_line_nothing_came_against_keeps_its_size_when_the_items_unit_changed_since()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await GetAsync(w, await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(
            New(w) with { Lines = [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m), new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 2m, 1250m)] }, null), Cancellation));
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, Receipt(w, placed.Lines[0].Id, 4m), placed.UpdatedAt), Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id), "Mill out of stock"), Cancellation);
        await using (var db = CreateDbContext())
        {
            // A sack of flour is 50 kg since.
            await db.Items.Where(i => i.Id == w.Flour).ExecuteUpdateAsync(set => set.SetProperty(i => i.PurchasingFactor, (decimal?)50m), Cancellation);
        }

        var completed = await GetAsync(w, placed.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(completed with { Remarks = "Invoice checked" }, completed.UpdatedAt), Cancellation);

        var after = await GetAsync(w, placed.Id);
        (after.Status, after.Reason, after.Lines[1].StandardQuantity).Should().Be((PurchaseOrderStatus.ClosedShort, (string?)"Mill out of stock", 50m),
            "the 2 sacks that did not come are still 50 kg short, not 100");
    }

    [Test]
    public async Task Another_supplier_for_what_came_becomes_the_items_last_supplier()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var bakers = await UseCase<ISupplierEditor>(buyer).SaveAsync(
            new SupplierSaveRequest(new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        var first = await PlacedAsync(w);
        await SettleAsync(buyer, first.Id, first.UpdatedAt, Receipt(w, first.Lines.Single().Id, 3m));
        var received = await GetAsync(w, first.Id);
        await using (var db = CreateDbContext())
        {
            (await db.Items.AsNoTracking().SingleAsync(i => i.Id == w.Flour, Cancellation)).LastSupplierId.Should().Be(w.Mills);
        }

        var changes = buyer.GetRequiredService<RecordedChanges>();
        var publishedBefore = changes.Published.Count;

        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(received with { SupplierId = bakers }, received.UpdatedAt), Cancellation);

        await using (var db = CreateDbContext())
        {
            (await db.Items.AsNoTracking().SingleAsync(i => i.Id == w.Flour, Cancellation)).LastSupplierId
                .Should().Be(bakers, "the order holds flour's latest delivery, so Reorder Stock turns to the supplier it came from");
        }

        changes.Published.Skip(publishedBefore).Should().Contain([(ChangeArea.PurchaseOrders, first.Id), (ChangeArea.Stock, 0), (ChangeArea.Items, w.Flour)])
            .And.NotContain(c => c.Area == ChangeArea.Returns, "no return changed");
    }

    [Test]
    public async Task An_orders_supplier_stays_while_some_of_what_came_on_it_is_on_a_return_to_that_supplier()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var bakers = await UseCase<ISupplierEditor>(buyer).SaveAsync(
            new SupplierSaveRequest(new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var placed = await PlacedAsync(w);
        await SettleAsync(buyer, placed.Id, placed.UpdatedAt, Receipt(w, placed.Lines.Single().Id, 3m));
        var came = (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(placed.Id, Cancellation)).Received.Single();
        await ReturnToMillsAsync(buyer, w, came.Id, 25m);
        var received = await GetAsync(w, placed.Id);

        var moved = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(received with { SupplierId = bakers }, received.UpdatedAt), Cancellation);

        await moved.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("Some of what was received on PO-2026-0001 is on RTN-2026-0001, a return to its supplier, so its supplier stays.");
    }

    [Test]
    public async Task A_completed_order_nothing_came_against_keeps_the_tax_it_was_saved_at()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await GetAsync(w, await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(New(w) with { TaxingSchemeId = TaxingScheme.VatId }, null), Cancellation));
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(placed.Id, placed.UpdatedAt, "Not needed after all"), Cancellation);
        await RateVatAsync(buyer, 10m);

        var completed = await GetAsync(w, placed.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(completed with { Remarks = "Checked" }, completed.UpdatedAt), Cancellation);

        var after = await GetAsync(w, placed.Id);
        (after.Status, after.TaxName, after.TaxRate).Should().Be((PurchaseOrderStatus.ClosedShort, "VAT", 12m), "a completed order is settled at the rate it was saved at");
    }

    [Test]
    public async Task Another_supplier_or_price_for_what_came_takes_Receivings_Edit_right_too()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var bakers = await UseCase<ISupplierEditor>(buyer).SaveAsync(
            new SupplierSaveRequest(new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        using var clerk = UseCasesAs(await SeedUserAsync("orders", rights: [Right(AccessArea.PurchaseOrders, edit: true)]));
        var editor = UseCase<IPurchaseOrderEditor>(clerk);
        var placed = await PlacedAsync(w);
        await editor.SaveAsync(new PurchaseOrderSaveRequest(placed with { SupplierId = bakers }, placed.UpdatedAt), Cancellation);
        var open = await GetAsync(w, placed.Id);
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, open.Lines.Single().Id, 1m), open.UpdatedAt), Cancellation);
        var partly = await GetAsync(w, placed.Id);

        var otherSupplier = () => editor.SaveAsync(new PurchaseOrderSaveRequest(partly with { SupplierId = w.Mills }, partly.UpdatedAt), Cancellation);
        var otherPrice = () => editor.SaveAsync(new PurchaseOrderSaveRequest(partly with { Lines = [partly.Lines.Single() with { UnitPrice = 1300m }] }, partly.UpdatedAt), Cancellation);

        await otherSupplier.Should().ThrowAsync<NoRightException>().WithMessage(
            "Goods were received on PO-2026-0001, so another supplier or price changes what was received too, and you do not have the right to change Receiving. "
            + "An administrator can give it in Settings → Users.");
        await otherPrice.Should().ThrowAsync<NoRightException>();
        await editor.SaveAsync(new PurchaseOrderSaveRequest(partly with { Remarks = "Rush the rest", Lines = [partly.Lines.Single() with { Quantity = 5m }] }, partly.UpdatedAt), Cancellation);
        var after = await GetAsync(w, placed.Id);
        (after.SupplierId, after.Remarks, after.Lines.Single().Quantity, after.Lines.Single().UnitPrice).Should().Be((bakers, (string?)"Rush the rest", 5m, 1250m),
            "what leaves what came as it came takes only the order's own right");
        await using var db = CreateDbContext();
        (await db.ReceivedLines.AsNoTracking().SingleAsync(Cancellation)).UnitPrice.Should().Be(1250m, "what came stays at the price it came at");
    }

    [Test]
    public async Task Another_supplier_leaves_an_items_last_supplier_to_the_order_its_latest_delivery_came_on()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var bakers = await UseCase<ISupplierEditor>(buyer).SaveAsync(
            new SupplierSaveRequest(new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var earlier = await PlacedAsync(w);
        await SettleAsync(buyer, earlier.Id, earlier.UpdatedAt, Receipt(w, earlier.Lines.Single().Id, 1m));
        var later = await PlacedAsync(w);
        await SettleAsync(buyer, later.Id, later.UpdatedAt, Receipt(w, later.Lines.Single().Id, 1m));
        var first = await GetAsync(w, earlier.Id);

        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(first with { SupplierId = bakers }, first.UpdatedAt), Cancellation);

        (await LastSupplierAsync()).Should().Be(w.Mills, "the later order holds flour's latest delivery, and it still names Mills Co");
        var second = await GetAsync(w, later.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(second with { SupplierId = bakers }, second.UpdatedAt), Cancellation);
        (await LastSupplierAsync()).Should().Be(bakers);

        async Task<int?> LastSupplierAsync()
        {
            await using var db = CreateDbContext();
            return (await db.Items.AsNoTracking().SingleAsync(i => i.Id == w.Flour, Cancellation)).LastSupplierId;
        }
    }

    [Test]
    public async Task A_cancelled_order_doesnt_change()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        await UseCase<IPurchaseOrderEditor>(buyer).CancelAsync(new PurchaseOrderStep(placed.Id, placed.UpdatedAt, "Not needed"), Cancellation);
        var cancelled = await GetAsync(w, placed.Id);

        var save = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(cancelled with { Remarks = "Again" }, cancelled.UpdatedAt), Cancellation);

        await save.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 is cancelled, so it does not change.");
    }

    [Test]
    public async Task A_cancelled_order_reopened_is_open_again_its_reason_gone_and_takes_changes_and_goods()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var editor = UseCase<IPurchaseOrderEditor>(buyer);
        var placed = await PlacedAsync(w);
        var notYet = () => editor.ReopenAsync(new PurchaseOrderStep(placed.Id, placed.UpdatedAt), Cancellation);
        await notYet.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 is open, not completed or cancelled.");
        await editor.CancelAsync(new PurchaseOrderStep(placed.Id, placed.UpdatedAt, "Not needed"), Cancellation);
        var cancelled = await GetAsync(w, placed.Id);

        await editor.ReopenAsync(new PurchaseOrderStep(placed.Id, cancelled.UpdatedAt), Cancellation);

        var reopened = await GetAsync(w, placed.Id);
        (reopened.Number, reopened.Status, reopened.Reason).Should().Be(("PO-2026-0001", PurchaseOrderStatus.Placed, (string?)null), "it keeps its number");
        buyer.GetRequiredService<RecordedChanges>().Published[^1].Should().Be((ChangeArea.PurchaseOrders, (long)placed.Id));
        await editor.SaveAsync(new PurchaseOrderSaveRequest(reopened with { Remarks = "Wanted after all" }, reopened.UpdatedAt), Cancellation);
        await SettleAsync(buyer, placed.Id, await SavedAtAsync(buyer, placed.Id), Receipt(w, placed.Lines.Single().Id, 1m));
        var order = await GetAsync(w, placed.Id);
        (order.Status, order.Remarks, order.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.PartlyReceived, "Wanted after all", 25m));
    }

    // A return to the supplier (docs/adr/0050) of what came on a received line, from the Warehouse, as Return moves it.
    private static Task<int> ReturnToMillsAsync(ServiceProvider user, World w, int receivedLineId, decimal quantity) =>
        UseCase<IStockReturnEditor>(user).ReturnAsync(new StockReturnSaveRequest(new StockReturnDetail(
            0, string.Empty, ReturnDirection.ToSupplier, ReturnStatus.Draft, Today, w.Mills, null, null, null, 0, null, null,
            [new StockReturnLineDetail(0, receivedLineId, null, quantity, Location.WarehouseId, string.Empty, Today, "Wet sacks")]), null), Cancellation);

    private static async Task<DateTime?> SavedAtAsync(ServiceProvider user, int orderId) =>
        (await UseCase<IPurchaseOrderQueries>(user).GetAsync(orderId, Cancellation)).UpdatedAt;

    // What came in on one of the order's lines, as its Receive tab sends it.
    private static ReceivedLineDetail[] Receipt(World w, int orderLine, decimal sacks) =>
        [Came(w.Flour, w.Sack, sacks) with { PurchaseOrderLineId = orderLine, ReceivedOn = Today }];

    // The Receive tab saved as it stands, which settles stock with it (docs/adr/0045).
    private static Task SettleAsync(
        ServiceProvider user, int orderId, DateTime? savedAt, IReadOnlyList<ReceivedLineDetail>? received) =>
        UseCase<IPurchaseOrderStockEditor>(user).SaveAsync(new PurchaseOrderStockRequest(orderId, received, savedAt), Cancellation);

    private static async Task<int> OpenAsync(World w, PurchaseOrderLineDetail? line = null) =>
        await UseCase<IPurchaseOrderEditor>(w.Buyer).SaveAsync(new PurchaseOrderSaveRequest(New(w, line), null), Cancellation);

    private static async Task<PurchaseOrderDetail> PlacedAsync(World w, PurchaseOrderLineDetail? line = null) => await GetAsync(w, await OpenAsync(w, line));

    private static Task<PurchaseOrderDetail> GetAsync(World w, int id) => UseCase<IPurchaseOrderQueries>(w.Buyer).GetAsync(id, Cancellation);

    // Settings → Taxing Schemes' VAT at another rate.
    private static async Task RateVatAsync(ServiceProvider services, decimal rate)
    {
        var schemes = UseCase<ITaxingSchemeEditor>(services);
        var vat = (await schemes.GetAllAsync(Cancellation)).Single(t => t.Id == TaxingScheme.VatId);
        await schemes.SaveAsync(new([], [vat with { Rate = rate }], []), Cancellation);
    }

    [Test]
    public async Task An_order_saved_prices_nothing_until_its_goods_come()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var sugar = await PlainItemAsync(w, "Sugar");

        await OpenAsync(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1300m));
        await OpenAsync(w, new PurchaseOrderLineDetail(0, sugar, w.Kg, 10m, 48m));

        (await UseCase<IItemQueries>(buyer).GetCatalogAsync(w.Mills, Cancellation)).Select(p => (p.ItemName, p.LastPrice)).Should().Equal(("Flour", (decimal?)1250m));
    }

    [Test]
    public async Task An_order_with_VAT_in_its_prices_totals_them_as_they_are_and_its_suppliers_next_orders_start_so()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await PutOnVatAsync(buyer);
        var queries = UseCase<IPurchaseOrderQueries>(buyer);

        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(New(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1120m)) with { VatType = VatType.Inclusive }, null), Cancellation);

        var order = await GetAsync(w, id);
        (order.TaxingSchemeId, order.TaxRate, order.VatType).Should().Be(((int?)TaxingScheme.VatId, 12m, (VatType?)VatType.Inclusive));
        (await UseCase<ISupplierEditor>(buyer).GetOrdersAsync(w.Mills, Cancellation)).Single().Total.Should().Be(4480m);
        (await queries.GetChoicesAsync(Cancellation)).SupplierSchemes.Should().Equal(new SupplierTaxingScheme(w.Mills, TaxingScheme.VatId, VatType.Inclusive));
        var made = (await UseCase<IPurchaseOrderEditor>(buyer).MakeOrdersAsync(
            new MakeOrdersRequest([new MakeOrderLine(w.Flour, w.Mills, w.Sack, 1m, 1120m)]), Cancellation)).Single();
        var next = await GetAsync(w, made);
        (next.VatType, next.Lines.Single().UnitPrice).Should().Be(((VatType?)VatType.Inclusive, 1120m), "Reorder Stock's order starts as their last");

        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(order with { VatType = VatType.Exclusive }, order.UpdatedAt), Cancellation);
        (await queries.GetChoicesAsync(Cancellation)).SupplierSchemes.Single().VatType.Should().Be(VatType.Inclusive, "a later order says otherwise");
    }

    [Test]
    public async Task An_order_with_no_VAT_names_no_scheme_with_a_rate()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await PutOnVatAsync(buyer);

        var order = await GetAsync(w, await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(New(w) with { VatType = VatType.NoVat }, null), Cancellation));

        (order.TaxingSchemeId, order.TaxRate, order.VatType).Should().Be(((int?)null, 0m, (VatType?)VatType.NoVat));
    }

    [Test]
    public async Task An_order_goods_came_on_keeps_its_rate_when_its_prices_are_said_to_have_the_VAT_in_them()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await PutOnVatAsync(buyer);
        var id = await OpenAsync(w);
        await SettleAsync(buyer, id, await SavedAtAsync(buyer, id), Receipt(w, (await GetAsync(w, id)).Lines.Single().Id, 1m));
        await RateVatAsync(buyer, 10m);
        var came = await GetAsync(w, id);

        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(came with { VatType = VatType.Inclusive }, came.UpdatedAt), Cancellation);

        var saved = await GetAsync(w, id);
        (saved.VatType, saved.TaxRate).Should().Be(((VatType?)VatType.Inclusive, 12m));
    }

    [Test]
    public async Task A_supplier_with_no_scheme_is_told_with_how_their_last_orders_prices_stood_to_VAT()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;

        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(New(w) with { TaxingSchemeId = TaxingScheme.VatId, VatType = VatType.Inclusive }, null), Cancellation);

        (await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation)).SupplierSchemes.Should().Equal(new SupplierTaxingScheme(w.Mills, null, VatType.Inclusive));
    }

    [Test]
    public async Task Prices_with_VAT_in_them_need_a_scheme_that_says_its_rate()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;

        var save = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(New(w) with { VatType = VatType.Inclusive }, null), Cancellation);

        await save.Should().ThrowAsync<BusinessRuleException>().WithMessage("VAT-inclusive prices need a taxing scheme that says its rate. Select one.");
    }

    // Mills Co registered for VAT.
    private static async Task PutOnVatAsync(ServiceProvider services)
    {
        var mills = (await UseCase<ISupplierEditor>(services).ListAsync(Cancellation)).Single();
        await UseCase<ISupplierEditor>(services).SaveAsync(new SupplierSaveRequest(mills with { TaxingSchemeId = TaxingScheme.VatId }, mills.UpdatedAt), Cancellation);
    }

    [Test]
    public async Task Two_deliveries_at_once_of_an_item_new_to_their_supplier_are_both_saved()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var (one, two) = (await PlainItemAsync(w, "Sugar"), await PlainItemAsync(w, "Yeast"));
        List<PurchaseOrderDetail> placed = [];
        foreach (var items in new[] { (one, two), (two, one), (one, two), (two, one) })
        {
            placed.Add(await GetAsync(w, await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(New(w) with
            {
                Lines = [new PurchaseOrderLineDetail(0, items.Item1, w.Kg, 1m, 48m), new PurchaseOrderLineDetail(0, items.Item2, w.Kg, 1m, 0m)],
            }, null), Cancellation)));
        }

        await Task.WhenAll(placed.Select(o => Task.Run(() => SettleAsync(
            buyer, o.Id, o.UpdatedAt, [.. o.Lines.Select(l => Came(l.ItemId, w.Kg, 1m) with { PurchaseOrderLineId = l.Id, ReceivedOn = Today })]))));

        (await UseCase<IItemQueries>(buyer).GetCatalogAsync(w.Mills, Cancellation)).Where(p => p.ItemId != w.Flour).Select(p => (p.ItemName, p.LastPrice))
            .Should().Equal(("Sugar", (decimal?)48m), ("Yeast", (decimal?)48m));
    }

    [Test]
    public async Task A_suppliers_order_history_lists_its_orders_alone_oldest_first_to_who_may_view_orders()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var editor = UseCase<ISupplierEditor>(buyer);
        var other = await editor.SaveAsync(new SupplierSaveRequest(new(0, "Other Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var later = await OpenAsync(w);
        var earlier = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(New(w) with { OrderedOn = Today.AddDays(-3), ExpectedOn = Today }, null), Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(New(w) with { SupplierId = other }, null), Cancellation);
        var open = await GetAsync(w, later);
        await SettleAsync(buyer, later, open.UpdatedAt, Receipt(w, open.Lines.Single().Id, 1m));

        (await editor.GetOrdersAsync(w.Mills, Cancellation)).Select(o => (o.Id, o.OrderedOn, o.ExpectedOn, o.Status, o.ReceivedPercent, o.Total)).Should().Equal(
            (earlier, Today.AddDays(-3), (DateOnly?)Today, "Open", 0m, 5000m), (later, Today, (DateOnly?)null, "Partly received", 25m, 5000m));

        using var clerk = UseCasesAs(await SeedUserAsync("clerk", rights: [Right(AccessArea.Suppliers)]));
        (await UseCase<ISupplierEditor>(clerk).GetOrdersAsync(w.Mills, Cancellation)).Should().BeEmpty("a clerk may not view purchase orders");
    }

    private static async Task<int> PlainItemAsync(World w, string name) =>
        await UseCase<IItemEditor>(w.Buyer).SaveAsync(new ItemSaveRequest(new(
            0, name, null, null, w.Kg, null, null, null, null, null, null, null, null, null, string.Empty, null, true, null, null, []), null), Cancellation);

    private static PurchaseOrderDetail New(World w, PurchaseOrderLineDetail? line = null) =>
        new(0, null, PurchaseOrderStatus.Placed, Today, w.Mills, null, null, null, 0, null, null,
            [line ?? new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]);

    [Test]
    public async Task Reorder_stock_leaves_out_a_non_stocked_item_whatever_its_reorder_point()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var flour = await UseCase<IItemQueries>(buyer).GetAsync(w.Flour, Cancellation);

        await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(flour with { InventoryType = InventoryType.NonStocked }, flour.UpdatedAt), Cancellation);

        (await UseCase<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Should().BeEmpty("nothing of it is kept to run low");
    }

    [Test]
    public async Task Reorder_stock_shows_what_is_paid_and_orders_at_it_whatever_VAT_the_supplier_is_put_on_meanwhile()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var queries = UseCase<IPurchaseOrderQueries>(buyer);
        var shown = (await queries.ReorderAsync(Cancellation)).Single();

        await PutOnVatAsync(buyer);

        (await queries.ReorderAsync(Cancellation)).Single().UnitPrice.Should().Be(1250m, "any VAT is in it, as on the item's Suppliers tab").And.Be(shown.UnitPrice);
        var made = await UseCase<IPurchaseOrderEditor>(buyer).MakeOrdersAsync(
            new MakeOrdersRequest([new MakeOrderLine(shown.ItemId, shown.SupplierId!.Value, shown.UnitId, shown.Suggested, shown.UnitPrice!.Value)]), Cancellation);
        var order = await GetAsync(w, made.Single());
        (order.VatType, order.TaxRate, order.Lines.Single().UnitPrice).Should().Be(((VatType?)VatType.Exclusive, 12m, 1116.0714m), "1,250 is paid for it");
    }

    [Test]
    public async Task Reorder_stock_takes_a_suppliers_price_of_0_for_none()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await using (var db = CreateDbContext())
        {
            await db.Set<SupplierItem>().ExecuteUpdateAsync(set => set.SetProperty(s => s.LastPrice, 0m), Cancellation);
        }

        (await UseCase<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Single().UnitPrice.Should().BeNull("it was never ordered either");
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(New(w, new PurchaseOrderLineDetail(0, w.Flour, w.Kg, 1m, 56m)), null), Cancellation);
        (await UseCase<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Single().UnitPrice.Should().Be(1400m);
    }

    [Test]
    [Arguments(VatType.Inclusive, 1400)]
    [Arguments(VatType.Exclusive, 1568)]
    public async Task Reorder_stock_starts_at_the_price_last_ordered_at_while_the_supplier_has_none_of_their_own(VatType had, int paid)
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var other = await UseCase<ISupplierEditor>(buyer).SaveAsync(
            new SupplierSaveRequest(new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null) { TaxingSchemeId = TaxingScheme.VatId }, null), Cancellation);
        var flour = await UseCase<IItemQueries>(buyer).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(flour with { PreferredSupplierId = other }, flour.UpdatedAt), Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(
            New(w, new PurchaseOrderLineDetail(0, w.Flour, w.Kg, 1m, 56m)) with { SupplierId = other, TaxingSchemeId = TaxingScheme.VatId, VatType = had }, null), Cancellation);

        var due = (await UseCase<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Single();

        (due.Supplier, due.Unit, due.UnitPrice).Should().Be(("Bakers Supply", "sk", (decimal?)paid), "25 kg at 56, any VAT on top added, though none has come yet");
        var made = (await UseCase<IPurchaseOrderEditor>(buyer).MakeOrdersAsync(
            new MakeOrdersRequest([new MakeOrderLine(due.ItemId, other, due.UnitId, due.Suggested, due.UnitPrice!.Value)]), Cancellation)).Single();
        var order = await GetAsync(w, made);
        (order.VatType, order.Lines.Single().UnitPrice).Should().Be(((VatType?)had, 1400m), "the order has it as their last did");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Reorder_stock_shows_what_was_last_paid_to_another_supplier_where_only_one_of_the_two_has_VAT(bool lastHadVat)
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var preferred = await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(
            new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null) { TaxingSchemeId = lastHadVat ? null : TaxingScheme.VatId }, null), Cancellation);
        var flour = await UseCase<IItemQueries>(buyer).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(flour with { PreferredSupplierId = preferred }, flour.UpdatedAt), Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(New(w, new PurchaseOrderLineDetail(0, w.Flour, w.Kg, 1m, 40m)) with
        {
            TaxingSchemeId = lastHadVat ? TaxingScheme.VatId : null, VatType = lastHadVat ? VatType.Exclusive : VatType.NoVat,
        }, null), Cancellation);

        var due = (await UseCase<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Single();

        (due.Supplier, due.UnitPrice).Should().Be(("Bakers Supply", (decimal?)(lastHadVat ? 1120m : 1000m)), "25 kg at 40 were paid, with 12% on top of it or none, whatever this supplier adds");
        var made = (await UseCase<IPurchaseOrderEditor>(buyer).MakeOrdersAsync(
            new MakeOrdersRequest([new MakeOrderLine(due.ItemId, preferred, due.UnitId, due.Suggested, due.UnitPrice!.Value)]), Cancellation)).Single();
        var order = await GetAsync(w, made);
        (order.VatType, order.Lines.Single().UnitPrice).Should().Be(lastHadVat ? ((VatType?)VatType.NoVat, 1120m) : (VatType.Exclusive, 892.8571m), "it comes to the same with this order's VAT");
    }

    private sealed record World(ServiceProvider Buyer, int Kg, int Sack, int Flour, int Mills);

    private async Task<World> WorldAsync()
    {
        var buyerUser = await SeedUserAsync("buyer", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true),
            Right(AccessArea.Receiving, edit: true), Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.Reports), Right(AccessArea.Returns, edit: true),
        ]);
        var buyer = UseCasesAs(buyerUser);
        await UseCase<IUnitOfMeasureEditor>(buyer).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        var mills = await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, sack, 25m, null, null, 50m, 100m, mills, null, null, string.Empty, null, true, null, null, []), null), Cancellation);
        await SeedSupplierPriceAsync(flour, mills, 1250m);
        return new World(buyer, kg, sack, flour, mills);
    }
}
