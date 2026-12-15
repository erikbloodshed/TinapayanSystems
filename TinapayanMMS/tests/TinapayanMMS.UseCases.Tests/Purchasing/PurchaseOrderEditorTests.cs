using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Reports;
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

        var placed = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        var number = await UseCase<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(
            new PurchaseOrderStockRequest(id, Receipt(w, null, placed.Lines.Single().Id, 3m), placed.UpdatedAt), Cancellation);
        var partly = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (number, partly.Status, partly.Lines.Single().ReceivedStandardQuantity).Should().Be(("RR-2026-0001", PurchaseOrderStatus.PartlyReceived, 75m));
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(id, partly.UpdatedAt, "Out of stock at the mill"), Cancellation);

        (await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation)).Status.Should().Be(PurchaseOrderStatus.ClosedShort);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(75m);
        (await UseCase<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Should().BeEmpty("75 kg is above the 50 kg reorder point");
    }

    [Test]
    public async Task Goods_received_on_the_order_come_in_parts_each_an_RR()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var _ = w.Manager;
        var placed = await PlacedAsync(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m, Discount: 10m, IsDiscountPercent: true));
        var lineId = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        var rejected = new ReceiptLineDetail(w.Flour, w.Sack, 1m, "L2", null, Location.WarehouseId, string.Empty, null, true, "Torn", PurchaseOrderLineId: lineId);
        var twoAndATornOne = Receipt(w, null, lineId, 2m) with { Lines = [.. Receipt(w, null, lineId, 2m).Lines, rejected] };

        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, twoAndATornOne, placed.UpdatedAt), Cancellation);
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);
        var draft = (await stock.GetAsync(placed.Id, Cancellation)).ReceiveDraft;
        var stale = () => stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, twoAndATornOne, placed.UpdatedAt), Cancellation);
        await stale.Should().ThrowAsync<SavedSinceException>();
        var first = await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, twoAndATornOne with { Lines = [twoAndATornOne.Lines[0] with { Quantity = 3m }, rejected] }, saved.UpdatedAt), Cancellation);
        var partly = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);
        var second = await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, lineId, 1m) with { Reference = "DR-2" }, partly.UpdatedAt), Cancellation);
        var done = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);
        var received = await stock.GetAsync(placed.Id, Cancellation);

        draft!.Lines.Select(l => (l.Quantity, l.IsRejected, l.UnitPrice)).Should().Equal((2m, false, 1125m), (1m, true, 1125m));
        (first, partly.Status, partly.Lines.Single().ReceivedStandardQuantity).Should().Be(("RR-2026-0001", PurchaseOrderStatus.PartlyReceived, 75m), "a torn sack stays to come");
        (second, done.Status).Should().Be(("RR-2026-0002", PurchaseOrderStatus.Received));
        received.ReceiveDraft.Should().BeNull("each Receive leaves the tab empty");
        received.Received.Select(l => (l.Number, l.Quantity, l.IsRejected)).Should().Equal(("RR-2026-0001", 3m, false), ("RR-2026-0001", 1m, true), ("RR-2026-0002", 1m, false));
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(100m);
        var rr = await UseCase<IReceiptQueries>(buyer).GetAsync(received.Received[0].ReceiptId, Cancellation);
        (rr.PurchaseOrderNumber, rr.Lines[0].UnitPrice).Should().Be(("PO-2026-0001", (decimal?)1125m), "a sack at 1,250 less 10%");
    }

    [Test]
    public async Task More_than_was_ordered_comes_in_on_its_line_and_completes_the_order()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var _ = w.Manager;
        var placed = await PlacedAsync(w);

        await UseCase<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(
            new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, placed.Lines.Single().Id, 5m), placed.UpdatedAt), Cancellation);
        var order = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);

        (order.Status, order.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.Received, 125m), "5 sacks came of the 4 ordered");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(125m);
        (await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Single().ReceivedPercent.Should().Be(100m);
    }

    [Test]
    public async Task An_order_completed_short_asks_why_and_reopened_is_on_order_again_then_completes_in_full_by_itself()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var _ = w.Manager;
        var placed = await PlacedAsync(w);
        var lineId = placed.Lines.Single().Id;
        var editor = UseCase<IPurchaseOrderEditor>(buyer);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, lineId, 3m), placed.UpdatedAt), Cancellation);
        var partly = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);

        var noReason = () => editor.CompleteAsync(new PurchaseOrderStep(placed.Id, partly.UpdatedAt), Cancellation);
        await noReason.Should().ThrowAsync<BusinessRuleException>();
        await editor.CompleteAsync(new PurchaseOrderStep(placed.Id, partly.UpdatedAt, "Mill out of stock"), Cancellation);
        var completed = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);
        var receiveOnCompleted = () => stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, lineId, 1m), completed.UpdatedAt), Cancellation);
        await receiveOnCompleted.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 is completed: reopen it to receive more against it.");

        await editor.ReopenAsync(new PurchaseOrderStep(placed.Id, completed.UpdatedAt), Cancellation);
        var reopened = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);
        var reopenAgain = () => editor.ReopenAsync(new PurchaseOrderStep(placed.Id, reopened.UpdatedAt), Cancellation);
        await reopenAgain.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 is partly received, not completed.");
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, lineId, 1m), reopened.UpdatedAt), Cancellation);
        var full = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);

        (completed.Status, completed.Reason).Should().Be((PurchaseOrderStatus.ClosedShort, "Mill out of stock"));
        (reopened.Status, reopened.Reason).Should().Be((PurchaseOrderStatus.PartlyReceived, (string?)null));
        full.Status.Should().Be(PurchaseOrderStatus.Received, "the last sack came, so it completes by itself");

        // Reopened in full, it stays open until it's completed again, now with no reason asked.
        await editor.ReopenAsync(new PurchaseOrderStep(placed.Id, full.UpdatedAt), Cancellation);
        var open = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);
        await editor.CompleteAsync(new PurchaseOrderStep(placed.Id, open.UpdatedAt), Cancellation);
        (open.Status, (await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation)).Status)
            .Should().Be((PurchaseOrderStatus.PartlyReceived, PurchaseOrderStatus.Received));
    }

    [Test]
    public async Task Completing_an_order_short_lets_go_of_its_receive_draft_and_Receiving_leaves_an_orders_goods_to_it()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var _ = w.Manager;
        var placed = await PlacedAsync(w);
        var lineId = placed.Lines.Single().Id;
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, lineId, 1m), placed.UpdatedAt), Cancellation);
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);

        var onReceiving = () => UseCase<IReceiptEditor>(buyer).PostAsync(new ReceiptSaveRequest(Receipt(w, placed.Id, lineId, 1m), null), Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(placed.Id, saved.UpdatedAt, "Mill closed"), Cancellation);

        await onReceiving.Should().ThrowAsync<BusinessRuleException>().WithMessage(ReceiptEditor.OnTheOrderText);
        (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(placed.Id, Cancellation)).ReceiveDraft.Should().BeNull();
        (await UseCase<IReceiptQueries>(buyer).ListAsync(Cancellation)).Should().BeEmpty("an order's draft was never Receiving's");
    }

    [Test]
    public async Task Goods_all_rejected_leave_the_order_placed_and_drafts_made_on_Receiving_before_show_as_its_one_draft()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var _ = w.Manager;
        var placed = await PlacedAsync(w);
        var lineId = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        var torn = Receipt(w, null, lineId, 4m) with { Lines = [Receipt(w, null, lineId, 4m).Lines.Single() with { IsRejected = true, RejectReason = "Torn" }] };

        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, torn, placed.UpdatedAt), Cancellation);
        placed = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);
        placed.Status.Should().Be(PurchaseOrderStatus.Placed, "nothing has come in");

        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, lineId, 1m), placed.UpdatedAt), Cancellation);
        await using (var db = CreateDbContext())
        {
            var older = await db.Receipts.AsNoTracking().Include(r => r.Lines).SingleAsync(r => r.Status == ReceiptStatus.Draft, Cancellation);
            older.Id = 0;
            foreach (var line in older.Lines)
            {
                (line.Id, line.ReceiptId, line.Quantity, line.StandardQuantity) = (0, 0, 2m, 50m);
            }

            db.Receipts.Add(older);
            await db.SaveChangesAsync(Cancellation);
        }

        var draft = (await stock.GetAsync(placed.Id, Cancellation)).ReceiveDraft!;
        draft.Lines.Select(l => l.Quantity).Should().Equal(1m, 2m);
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, draft, saved.UpdatedAt), Cancellation);

        var after = await stock.GetAsync(placed.Id, Cancellation);
        (after.ReceiveDraft, after.Received.Where(l => !l.IsRejected).Sum(l => l.Quantity)).Should().Be((null, 3m));
        await using var check = CreateDbContext();
        (await check.Receipts.CountAsync(r => r.Status == ReceiptStatus.Draft, Cancellation)).Should().Be(0, "the older draft went with the one Save kept");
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
        (back.Status, back.Reason, back.Lines.Single().UnitPrice).Should().Be((PurchaseOrderStatus.Submitted, "A confirmed price after discount is above the one approved.", 1300m));
    }

    [Test]
    public async Task A_discount_cut_after_approval_goes_back_but_a_price_raised_and_discounted_more_doesnt()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var manager = w.Manager;
        var id = await SubmittedAsync(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m, Discount: 10m, IsDiscountPercent: true));
        var submitted = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(manager).ApproveAsync(new PurchaseOrderStep(id, submitted.UpdatedAt), Cancellation);
        var approved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);

        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(approved with { Lines = [approved.Lines.Single() with { UnitPrice = 1300m, Discount = 15m }] }, approved.UpdatedAt), Cancellation);
        var confirmed = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(confirmed with { Lines = [confirmed.Lines.Single() with { Discount = 5m }] }, confirmed.UpdatedAt), Cancellation);
        var back = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);

        approved.Lines.Single().ApprovedUnitPrice.Should().Be(1125m, "the price approved is the one after its 10% discount");
        (confirmed.Status, confirmed.Lines.Single().UnitPrice).Should().Be((PurchaseOrderStatus.Approved, 1300m), "1,300 less 15% is 1,105, below 1,125");
        (back.Status, back.Reason).Should().Be((PurchaseOrderStatus.Submitted, "A confirmed price after discount is above the one approved."));
    }

    [Test]
    public async Task An_orders_VAT_is_kept_at_the_rate_it_was_submitted_at_and_placing_keeps_the_price_before_discount()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var manager = w.Manager;
        var id = await SubmittedAsync(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1300m, Discount: 50m, IsTaxable: true));
        await UseCase<IStoresSettingsEditor>(buyer).SaveAsync(new StoresSettingsDetail(30, 10m), Cancellation);
        var submitted = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(manager).ApproveAsync(new PurchaseOrderStep(id, submitted.UpdatedAt), Cancellation);
        var approved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).PlaceAsync(new PurchaseOrderStep(id, approved.UpdatedAt), Cancellation);

        submitted.TaxRate.Should().Be(12m, "Settings → Stock and Purchasing reads 12% until it's saved");
        (await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Single().Total.Should().Be(5600m, "4 sacks at 1,250 after discount, and 12% VAT");
        var choices = await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation);
        choices.TaxRate.Should().Be(10m);
        choices.Prices.Single(p => p.SupplierId == w.Mills && p.ItemId == w.Flour).LastPrice.Should().Be(1300m, "the catalog keeps the price before discount");
        choices.LastPrices.Single(p => p.ItemId == w.Flour).StandardUnitPrice.Should().Be(52m, "1,300 a sack of 25 kg");
    }

    [Test]
    public async Task A_draft_is_listed_at_todays_VAT_rate_and_a_submitted_order_at_the_rate_it_kept()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var _ = w.Manager;
        var taxed = new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m, IsTaxable: true);
        var draft = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(Draft(w, taxed), null), Cancellation);
        var submitted = await SubmittedAsync(w, taxed);
        await UseCase<IStoresSettingsEditor>(buyer).SaveAsync(new StoresSettingsDetail(30, 10m), Cancellation);

        var list = await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation);

        list.Single(o => o.Id == draft).Total.Should().Be(5500m, "a draft's form shows it at today's 10%");
        list.Single(o => o.Id == submitted).Total.Should().Be(5600m, "a submitted order keeps the 12% it had");
    }

    [Test]
    public async Task An_inactive_location_and_a_delivery_expected_before_the_order_are_refused_even_once_approved()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var manager = w.Manager;
        await UseCase<ILocationEditor>(buyer).SaveAsync(new([new LocationDetail(0, "Old Room", false, [])], [], []), Cancellation);
        var oldRoom = (await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation)).Locations.Single(l => l.Name == "Old Room").Id;
        var id = await SubmittedAsync(w);
        var submitted = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(manager).ApproveAsync(new PurchaseOrderStep(id, submitted.UpdatedAt), Cancellation);
        var approved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);

        var intoOldRoom = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(Draft(w) with { LocationId = oldRoom }, null), Cancellation);
        var expectedEarly = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(approved with { ExpectedOn = Today.AddDays(-1) }, approved.UpdatedAt), Cancellation);

        await intoOldRoom.Should().ThrowAsync<BusinessRuleException>().WithMessage("That location isn't in use any more. Pick another to receive into.");
        await expectedEarly.Should().ThrowAsync<BusinessRuleException>().WithMessage("The delivery can't be expected before the order.");
    }

    [Test]
    public async Task Make_purchase_orders_taxes_a_VAT_registered_suppliers_lines()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var _ = w.Manager;
        var mills = (await UseCase<ISupplierEditor>(buyer).ListAsync(Cancellation)).Single();
        await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(mills with { IsVatRegistered = true }, mills.UpdatedAt), Cancellation);

        var id = (await UseCase<IPurchaseOrderEditor>(buyer).MakeOrdersAsync(
            new MakeOrdersRequest([new MakeOrderLine(w.Flour, w.Mills, w.Sack, 2m, 1250m)]), Cancellation)).Single();

        var made = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (made.TaxRate, made.Lines.Single().IsTaxable).Should().Be((12m, true));
        (await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation)).VatRegisteredSupplierIds.Should().Equal(w.Mills);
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
        var deleting = async () => await UseCase<IPurchaseOrderEditor>(buyer).DeleteAsync(new PurchaseOrderStep(id, await SavedAtAsync(buyer, id)), Cancellation);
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

    [Test]
    public async Task Goods_come_on_an_order_go_back_on_its_Return_tab_never_more_than_came_and_the_order_keeps_its_step()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var _ = w.Manager;
        var placed = await PlacedAsync(w);
        var lineId = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, lineId, 3m), placed.UpdatedAt), Cancellation);
        var received = await stock.GetAsync(placed.Id, Cancellation);
        var lot = received.Returnable.Single();
        (lot.ReceiptNumber, lot.LotNumber, lot.OnHand, lot.Left).Should().Be(("RR-2026-0001", "L1", 75m, 75m));

        var noReason = OnOrder(placed.Id, lot, 25m, reason: null);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), noReason), Cancellation);
        (await stock.GetAsync(placed.Id, Cancellation)).ReturnDraft!.Lines.Single().Should().Match<SupplierReturnLineDetail>(l => l.Quantity == 25m && l.ReceiptLineId == lot.ReceiptLineId);
        (await UseCase<ISupplierReturnQueries>(buyer).ListAsync(Cancellation)).Should().BeEmpty("an order's draft is its Return tab's");
        var unsaid = async () => await stock.ReturnAsync(new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), noReason), Cancellation);
        await unsaid.Should().ThrowAsync<BusinessRuleException>().WithMessage("*why it goes back*");
        var tooMuch = async () => await stock.SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), OnOrder(placed.Id, lot, 80m)), Cancellation);
        await tooMuch.Should().ThrowAsync<BusinessRuleException>().WithMessage("Only 75 kg of Flour lot L1 came on RR-2026-0001 and hasn't gone back.");

        var number = await stock.ReturnAsync(new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), OnOrder(placed.Id, lot, 25m)), Cancellation);

        number.Should().Be("RTV-2026-0001");
        var after = await stock.GetAsync(placed.Id, Cancellation);
        (after.ReturnDraft, after.Returned.Single().Quantity, after.Returned.Single().LotNumber, after.Returnable.Single().Left).Should().Be((null, 25m, "L1", 50m));
        var order = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);
        order.Status.Should().Be(PurchaseOrderStatus.PartlyReceived, "a return doesn't make the order still to come again");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(50m);
        var rtv = (await UseCase<ISupplierReturnQueries>(buyer).ListAsync(Cancellation)).Single();
        (await UseCase<ISupplierReturnQueries>(buyer).GetAsync(rtv.Id, Cancellation)).PurchaseOrderNumber.Should().Be("PO-2026-0001");
        (await UseCase<IReportQueries>(buyer).PurchaseOrderStatusAsync(Cancellation)).Single().Should().Match<OrderStatusRow>(r => r.Received == 75m && r.Returned == 25m && r.Remaining == 25m);
        var offTheOrder = () => UseCase<ISupplierReturnEditor>(buyer).PostAsync(Return(w, lot.LotId, 5m), Cancellation);
        await offTheOrder.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: that lot came on PO-2026-0001. Send it back on the order's Return tab.");

        // 10 kg of the lot went back with no order before orders had a Return tab: it can't go back again.
        await using (var db = CreateDbContext())
        {
            var made = await db.SupplierReturns.AsNoTracking().Include(r => r.Lines).SingleAsync(Cancellation);
            db.SupplierReturns.Add(new SupplierReturn
            {
                Number = "RTV-2026-0099", Status = ReceiptStatus.Posted, ReturnedOn = Today, SupplierId = w.Mills, Reason = "Old", CreatedByUserId = made.CreatedByUserId,
                Lines = [new SupplierReturnLine { SortOrder = 1, ItemId = w.Flour, LotId = lot.LotId, LocationId = lot.LocationId, Quantity = 10m }],
            });
            await db.SaveChangesAsync(Cancellation);
        }

        (await stock.GetAsync(placed.Id, Cancellation)).Returnable.Single().Left.Should().Be(40m);
    }

    [Test]
    public async Task An_administrator_deletes_a_numbered_order_at_any_step_while_no_receipt_has_been_posted_against_it()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var manager = w.Manager;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var editor = UseCase<IPurchaseOrderEditor>(admin);
        var approved = await SubmittedAsync(w);
        await UseCase<IPurchaseOrderEditor>(manager).ApproveAsync(new PurchaseOrderStep(approved, await SavedAtAsync(buyer, approved)), Cancellation);
        var placed = await PlacedAsync(w);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, placed.Lines.Single().Id, 1m), placed.UpdatedAt), Cancellation);
        var draftId = (await stock.GetAsync(placed.Id, Cancellation)).ReceiveDraft!.Id;
        var cancelled = await SubmittedAsync(w);
        await UseCase<IPurchaseOrderEditor>(buyer).CancelAsync(new PurchaseOrderStep(cancelled, await SavedAtAsync(buyer, cancelled), "Bought elsewhere"), Cancellation);
        var rejected = await PlacedAsync(w);
        var allRejected = Receipt(w, null, rejected.Lines.Single().Id, 1m) is var receipt
            ? receipt with { Lines = [receipt.Lines.Single() with { IsRejected = true, RejectReason = "Wet" }] }
            : null;
        (await stock.ReceiveAsync(new PurchaseOrderStockRequest(rejected.Id, allRejected, rejected.UpdatedAt), Cancellation)).Should().Be("RR-2026-0001");

        var buyers = async () => await UseCase<IPurchaseOrderEditor>(buyer).DeleteAsync(new PurchaseOrderStep(approved, await SavedAtAsync(buyer, approved)), Cancellation);
        await buyers.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("PO-2026-0001 has been submitted, so it's kept: cancel it instead. Only an administrator can delete it.");
        var stale = async () => await editor.DeleteAsync(new PurchaseOrderStep(placed.Id, placed.UpdatedAt), Cancellation);
        await stale.Should().ThrowAsync<BusinessRuleException>("its Receive tab was saved since it was opened");
        await editor.DeleteAsync(new PurchaseOrderStep(approved, await SavedAtAsync(buyer, approved)), Cancellation);
        await editor.DeleteAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await editor.DeleteAsync(new PurchaseOrderStep(cancelled, await SavedAtAsync(buyer, cancelled)), Cancellation);
        var received = async () => await editor.DeleteAsync(new PurchaseOrderStep(rejected.Id, await SavedAtAsync(buyer, rejected.Id)), Cancellation);

        await received.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("RR-2026-0001 came against PO-2026-0004, so it's kept: complete it or cancel it instead.", "a posted receipt never changes, rejected or not");
        (await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Select(o => o.Number).Should().Equal("PO-2026-0004");
        await using (var db = CreateDbContext())
        {
            (await db.Receipts.Select(r => r.Number).ToListAsync(Cancellation)).Should().Equal(["RR-2026-0001"], "the Receive tab's draft went with its order");
        }

        admin.GetRequiredService<RecordedChanges>().Published.Should().Contain([(ChangeArea.PurchaseOrders, placed.Id), (ChangeArea.Receiving, draftId)]);
    }

    private static SupplierReturnDetail OnOrder(int orderId, ReturnableLot lot, decimal quantity, string? reason = "Wet sacks") => new(
        0, null, ReceiptStatus.Draft, Today, 0, reason, null, null, null,
        [new SupplierReturnLineDetail(lot.ItemId, lot.LotId, lot.LocationId, lot.Sublocation, quantity, lot.ReceiptLineId)], orderId);

    private static async Task<DateTime?> SavedAtAsync(ServiceProvider user, int orderId) =>
        (await UseCase<IPurchaseOrderQueries>(user).GetAsync(orderId, Cancellation)).UpdatedAt;

    private static SupplierReturnSaveRequest Return(World w, int lot, decimal quantity) => new(
        new SupplierReturnDetail(0, null, ReceiptStatus.Draft, Today, w.Mills, "Wet sacks", null, null, null,
            [new SupplierReturnLineDetail(w.Flour, lot, Location.WarehouseId, string.Empty, quantity)]),
        null);

    private static ReceiptDetail Receipt(World w, int? order, int? orderLine, decimal sacks) => new(
        0, null, ReceiptStatus.Draft, Today, w.Mills, null, null, null, null, null,
        [new ReceiptLineDetail(w.Flour, w.Sack, sacks, "L1", null, Location.WarehouseId, string.Empty, null, false, null, PurchaseOrderLineId: orderLine)],
        order);

    private static async Task<int> SubmittedAsync(World w, PurchaseOrderLineDetail? line = null) =>
        await UseCase<IPurchaseOrderEditor>(w.Buyer).SubmitAsync(new PurchaseOrderSaveRequest(Draft(w, line), null), Cancellation);

    private static async Task<PurchaseOrderDetail> PlacedAsync(World w, PurchaseOrderLineDetail? line = null)
    {
        var id = await SubmittedAsync(w, line);
        var submitted = await UseCase<IPurchaseOrderQueries>(w.Buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(w.Manager).ApproveAsync(new PurchaseOrderStep(id, submitted.UpdatedAt), Cancellation);
        var approved = await UseCase<IPurchaseOrderQueries>(w.Buyer).GetAsync(id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(w.Buyer).PlaceAsync(new PurchaseOrderStep(id, approved.UpdatedAt), Cancellation);
        return await UseCase<IPurchaseOrderQueries>(w.Buyer).GetAsync(id, Cancellation);
    }

    private static PurchaseOrderDetail Draft(World w, PurchaseOrderLineDetail? line = null) =>
        new(0, null, PurchaseOrderStatus.Draft, Today, w.Mills, null, null, null, 0, null, null, null, null,
            [line ?? new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]);

    private sealed record World(ServiceProvider Buyer, ServiceProvider Manager, int Kg, int Sack, int Flour, int Mills);

    private async Task<World> WorldAsync()
    {
        var buyerUser = await SeedUserAsync("buyer", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true),
            Right(AccessArea.Receiving, edit: true), Right(AccessArea.PurchaseOrders, edit: true, approve: true), Right(AccessArea.Reports),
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
