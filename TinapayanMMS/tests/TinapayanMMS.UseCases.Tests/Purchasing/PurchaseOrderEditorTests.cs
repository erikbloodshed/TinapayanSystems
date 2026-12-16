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
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Reports;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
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
        (made.Number, made.Status).Should().Be(("PO-2026-0001", PurchaseOrderStatus.Placed), "an order is open as it's made: no approval, nothing to place");
        (await UseCase<IPurchaseOrderQueries>(buyer).ReorderAsync(Cancellation)).Should().BeEmpty("4 sacks are on order");

        var number = await UseCase<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(
            new PurchaseOrderStockRequest(id, Receipt(w, null, made.Lines.Single().Id, 3m), made.UpdatedAt), Cancellation);
        var partly = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(id, Cancellation);
        (number, partly.Status, partly.Lines.Single().ReceivedStandardQuantity).Should().Be(("RR-2026-0001", PurchaseOrderStatus.PartlyReceived, 75m));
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
    public async Task Goods_received_on_the_order_come_in_parts_each_an_RR()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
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
        (second, done.Status).Should().Be(("RR-2026-0002", PurchaseOrderStatus.PartlyReceived), "all of it came, but only Complete Order completes it");
        received.ReceiveDraft.Should().BeNull("each Receive leaves the tab empty");
        received.Received.Select(l => (l.Number, l.Quantity, l.IsRejected)).Should().Equal(("RR-2026-0001", 3m, false), ("RR-2026-0001", 1m, true), ("RR-2026-0002", 1m, false));
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(100m);
        await using var db = CreateDbContext();
        var rr = await db.Receipts.AsNoTracking().Include(r => r.Lines).SingleAsync(r => r.Id == received.Received[0].ReceiptId, Cancellation);
        (rr.PurchaseOrderId, rr.Lines.OrderBy(l => l.SortOrder).First().UnitPrice).Should().Be(((int?)placed.Id, (decimal?)1125m), "a sack at 1,250 less 10%");
    }

    [Test]
    public async Task More_than_was_ordered_comes_in_on_its_line_and_the_order_stays_open_until_completed_with_no_reason()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);

        await UseCase<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(
            new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, placed.Lines.Single().Id, 5m), placed.UpdatedAt), Cancellation);
        var order = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(placed.Id, order.UpdatedAt), Cancellation);

        (order.Status, order.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.PartlyReceived, 125m), "5 sacks came of the 4 ordered");
        (await GetAsync(w, placed.Id)).Status.Should().Be(PurchaseOrderStatus.Received, "nothing is still to come, so it needs no reason");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(125m);
        (await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Single().ReceivedPercent.Should().Be(100m);
    }

    [Test]
    public async Task Receive_posts_the_rows_it_names_as_an_RR_of_their_own_and_keeps_the_rest_typed()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var lineId = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        var sack = Receipt(w, null, lineId, 1m).Lines.Single();
        var three = Receipt(w, null, lineId, 1m) with
        {
            Reference = "DR-7", Lines = [sack with { LotNumber = "A" }, sack with { LotNumber = string.Empty, Quantity = 2m }, sack with { LotNumber = "C" }],
        };

        var first = await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, three, placed.UpdatedAt, Posting: [1]), Cancellation);
        var afterFirst = await stock.GetAsync(placed.Id, Cancellation);
        var past = async () => await stock.ReceiveAsync(
            new PurchaseOrderStockRequest(placed.Id, afterFirst.ReceiveDraft, await SavedAtAsync(buyer, placed.Id), Posting: [2]), Cancellation);
        await past.Should().ThrowAsync<BusinessRuleException>().WithMessage("The tab has no line 3 to post. Open the order again.");
        var second = await stock.ReceiveAsync(
            new PurchaseOrderStockRequest(placed.Id, afterFirst.ReceiveDraft, await SavedAtAsync(buyer, placed.Id), Posting: [0, 1]), Cancellation);

        first.Should().Be("RR-2026-0001");
        afterFirst.ReceiveDraft!.Lines.Select(l => l.LotNumber).Should().Equal("A", "C");
        afterFirst.Received.Single().Should().Match<ReceivedOrderLine>(
            l => l.Number == "RR-2026-0001" && l.Quantity == 2m && l.LotNumber == "RR-2026-0001/1" && l.Reference == "DR-7", "a lot named after its own RR's only line");
        second.Should().Be("RR-2026-0002");
        var after = await stock.GetAsync(placed.Id, Cancellation);
        after.ReceiveDraft.Should().BeNull("nothing is left typed");
        after.Received.Select(l => (l.Number, l.LotNumber, l.Quantity))
            .Should().Equal(("RR-2026-0001", "RR-2026-0001/1", 2m), ("RR-2026-0002", "A", 1m), ("RR-2026-0002", "C", 1m));
        (await GetAsync(w, placed.Id)).Status.Should().Be(PurchaseOrderStatus.PartlyReceived, "all 4 sacks came, but only Complete Order completes it");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(100m);
    }

    [Test]
    public async Task Each_row_keeps_its_own_day_and_its_RR_or_RTV_takes_the_day_and_reason_of_the_row_posted()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var lineId = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        var sack = Receipt(w, null, lineId, 1m).Lines.Single();
        var twoDays = Receipt(w, null, lineId, 1m) with
        {
            Lines = [sack with { ReceivedOn = Today.AddDays(1) }, sack with { LotNumber = "L2", ReceivedOn = Today.AddDays(2) }],
        };

        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, twoDays, placed.UpdatedAt), Cancellation);
        var saved = (await stock.GetAsync(placed.Id, Cancellation)).ReceiveDraft!;
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, saved, await SavedAtAsync(buyer, placed.Id), Posting: [1]), Cancellation);
        var received = await stock.GetAsync(placed.Id, Cancellation);
        var lot = received.Returnable.Single();
        var going = OnOrder(placed.Id, lot, 5m).Lines.Single();
        var twoReasons = OnOrder(placed.Id, lot, 5m, reason: null) with
        {
            Lines = [going with { ReturnedOn = Today.AddDays(3), Reason = "Torn" }, going with { ReturnedOn = Today.AddDays(4), Reason = "Wet" }],
        };
        await stock.ReturnAsync(new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), twoReasons, Posting: [1]), Cancellation);
        var returned = await stock.GetAsync(placed.Id, Cancellation);

        saved.Lines.Select(l => l.ReceivedOn).Should().Equal(Today.AddDays(1), Today.AddDays(2));
        received.Received.Single().Should().Match<ReceivedOrderLine>(l => l.Number == "RR-2026-0001" && l.LotNumber == "L2" && l.ReceivedOn == Today.AddDays(2));
        received.ReceiveDraft!.Lines.Single().ReceivedOn.Should().Be(Today.AddDays(1), "the row left keeps its own day");
        returned.Returned.Single().Should().Match<ReturnedOrderLine>(l => l.Number == "RTV-2026-0001" && l.ReturnedOn == Today.AddDays(4) && l.Reason == "Wet");
        returned.ReturnDraft!.Lines.Single().Should().Match<SupplierReturnLineDetail>(l => l.ReturnedOn == Today.AddDays(3) && l.Reason == "Torn");
    }

    [Test]
    public async Task Receive_with_Completes_completes_the_order_once_nothing_is_to_come_and_takes_Purchase_Orders_Edit_right()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var lineId = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        using var receiver = UseCasesAs(await SeedUserAsync("receiver", rights: [Right(AccessArea.PurchaseOrders), Right(AccessArea.Receiving, edit: true)]));
        var sack = Receipt(w, null, lineId, 1m).Lines.Single();
        var threeAndATornOne = Receipt(w, null, lineId, 3m) with
        {
            Lines = [sack with { Quantity = 3m }, sack with { LotNumber = "L2", IsRejected = true, RejectReason = "Torn" }],
        };

        var receivers = () => UseCase<IPurchaseOrderStockEditor>(receiver).ReceiveAsync(
            new PurchaseOrderStockRequest(placed.Id, threeAndATornOne, placed.UpdatedAt, Completes: true), Cancellation);
        await receivers.Should().ThrowAsync<NoRightException>();
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, threeAndATornOne, placed.UpdatedAt, Completes: true), Cancellation);
        var partly = await GetAsync(w, placed.Id);
        var lastAndOneMore = Receipt(w, null, lineId, 1m) with { Lines = [sack with { LotNumber = "L3" }, sack with { LotNumber = "L4" }] };
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, lastAndOneMore, partly.UpdatedAt, Posting: [0], Completes: true), Cancellation);

        partly.Status.Should().Be(PurchaseOrderStatus.PartlyReceived, "the torn sack is still to come");
        var completed = await GetAsync(w, placed.Id);
        (completed.Status, completed.Reason).Should().Be((PurchaseOrderStatus.Received, (string?)null));
        (await stock.GetAsync(placed.Id, Cancellation)).ReceiveDraft.Should().BeNull("completing lets go of what's left typed, as Complete Order does");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(100m);
    }

    [Test]
    public async Task Return_posts_the_rows_it_names_as_an_RTV_of_their_own_with_its_reason_and_keeps_the_rest_typed()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var lineId = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        var sack = Receipt(w, null, lineId, 1m).Lines.Single();
        await stock.ReceiveAsync(
            new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, lineId, 1m) with { Lines = [sack, sack with { LotNumber = "L2" }] }, placed.UpdatedAt), Cancellation);
        var lots = (await stock.GetAsync(placed.Id, Cancellation)).Returnable;
        var (l1, l2) = (lots.Single(l => l.LotNumber == "L1"), lots.Single(l => l.LotNumber == "L2"));
        var both = OnOrder(placed.Id, l1, 10m, "Wet sacks") with { Lines = [.. OnOrder(placed.Id, l1, 10m).Lines, .. OnOrder(placed.Id, l2, 5m).Lines] };

        var first = await stock.ReturnAsync(
            new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), both with { Reason = "Torn" }, Posting: [1]), Cancellation);
        var afterFirst = await stock.GetAsync(placed.Id, Cancellation);
        var second = await stock.ReturnAsync(
            new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), afterFirst.ReturnDraft! with { Reason = "Wet sacks" }, Posting: [0]), Cancellation);

        (first, second).Should().Be(("RTV-2026-0001", "RTV-2026-0002"));
        afterFirst.ReturnDraft!.Lines.Single().Should().Match<SupplierReturnLineDetail>(l => l.Quantity == 10m && l.ReceiptLineId == l1.ReceiptLineId);
        var after = await stock.GetAsync(placed.Id, Cancellation);
        after.ReturnDraft.Should().BeNull();
        after.Returned.Select(l => (l.Number, l.LotNumber, l.Quantity, l.Reason))
            .Should().Equal(("RTV-2026-0001", "L2", 5m, (string?)"Torn"), ("RTV-2026-0002", "L1", 10m, (string?)"Wet sacks"));
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(35m, "50 kg came and 15 kg went back");
    }

    [Test]
    public async Task An_order_completed_short_asks_why_and_reopened_takes_back_what_came_then_takes_it_all_and_completes_with_no_reason()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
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
        await reopenAgain.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 is *, not completed.");

        (completed.Status, completed.Reason).Should().Be((PurchaseOrderStatus.ClosedShort, "Mill out of stock"));
        (reopened.Status, reopened.Reason, reopened.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.Placed, (string?)null, 0m), "reopening took back what came");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(0m);
        (await stock.GetAsync(placed.Id, Cancellation)).Received.Single().IsVoided.Should().BeTrue();

        // What a reopening voided holds none of its lines: the line changes as on an order nothing came against.
        await editor.SaveAsync(new PurchaseOrderSaveRequest(reopened with { Lines = [reopened.Lines.Single() with { UnitId = w.Kg, Quantity = 100m }] }, null), Cancellation);
        (await GetAsync(w, placed.Id)).Lines.Single().Should().Match<PurchaseOrderLineDetail>(l => l.UnitId == w.Kg && l.StandardQuantity == 100m);

        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, lineId, 4m), await SavedAtAsync(buyer, placed.Id)), Cancellation);
        var full = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);
        full.Status.Should().Be(PurchaseOrderStatus.PartlyReceived, "all 4 sacks came, but only Complete Order completes it");
        await editor.CompleteAsync(new PurchaseOrderStep(placed.Id, full.UpdatedAt), Cancellation);
        (await GetAsync(w, placed.Id)).Status.Should().Be(PurchaseOrderStatus.Received);
        (await stock.GetAsync(placed.Id, Cancellation)).Received.Select(l => (l.Number, l.IsVoided))
            .Should().Equal([("RR-2026-0001", true), ("RR-2026-0002", false)]);
        await using var db = CreateDbContext();
        (await db.Receipts.AsNoTracking().OrderBy(r => r.Id).Select(r => r.Status).ToListAsync(Cancellation))
            .Should().Equal([ReceiptStatus.Voided, ReceiptStatus.Posted]);
        (await db.StockMovements.AsNoTracking().Where(m => m.FormNumber == "RR-2026-0001").OrderBy(m => m.Id).Select(m => new { m.Quantity, Out = m.FromLocationId != null, m.Remarks }).ToListAsync(Cancellation))
            .Should().BeEquivalentTo([new { Quantity = 75m, Out = false, Remarks = (string?)null }, new { Quantity = 75m, Out = true, Remarks = (string?)"Voided: PO-2026-0001 reopened" }],
                o => o.WithStrictOrdering());
    }

    [Test]
    public async Task Reopening_undoes_receipts_so_it_takes_Receivings_Edit_right_too()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        await UseCase<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, placed.Lines.Single().Id, 4m), placed.UpdatedAt), Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);
        var ordersOnly = await SeedUserAsync("orders", rights: [Right(AccessArea.PurchaseOrders, edit: true)]);
        using var clerk = UseCasesAs(ordersOnly);

        var reopen = async () => await UseCase<IPurchaseOrderEditor>(clerk).ReopenAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);

        await reopen.Should().ThrowAsync<NoRightException>();
        (await GetAsync(w, placed.Id)).Status.Should().Be(PurchaseOrderStatus.Received);
    }

    [Test]
    public async Task Reopening_is_refused_once_some_of_what_came_has_been_used_and_changes_nothing()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, placed.Lines.Single().Id, 3m), placed.UpdatedAt), Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id), "Mill out of stock"), Cancellation);
        await using (var db = CreateDbContext())
        {
            // 25 kg of the 75 kg lot went to production since.
            await db.StockLevels.ExecuteUpdateAsync(set => set.SetProperty(l => l.Quantity, 50m), Cancellation);
        }

        var reopen = async () => await UseCase<IPurchaseOrderEditor>(buyer).ReopenAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);

        await reopen.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 can't be reopened: some of what came on it has been used or moved since. Only 50 kg of Flour lot L1*");
        var order = await GetAsync(w, placed.Id);
        (order.Status, order.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.ClosedShort, 75m));
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(50m);
        await using var after = CreateDbContext();
        (await after.Receipts.AsNoTracking().SingleAsync(Cancellation)).Status.Should().Be(ReceiptStatus.Posted);
    }

    [Test]
    public async Task Reopening_puts_back_what_went_back_before_taking_out_what_came_and_voids_both()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, placed.Lines.Single().Id, 3m), placed.UpdatedAt), Cancellation);
        var lot = (await stock.GetAsync(placed.Id, Cancellation)).Returnable.Single();
        await stock.ReturnAsync(new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), OnOrder(placed.Id, lot, 25m)), Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id), "Mill out of stock"), Cancellation);

        await UseCase<IPurchaseOrderEditor>(buyer).ReopenAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);

        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(0m, "50 kg was left: 25 kg came back from the supplier, then all 75 kg went out");
        var after = await stock.GetAsync(placed.Id, Cancellation);
        (after.Received.Single().IsVoided, after.Returned.Single().IsVoided, after.Returnable.Count).Should().Be((true, true, 0));
        var order = await GetAsync(w, placed.Id);
        (order.Status, order.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.Placed, 0m));
        (await UseCase<IReportQueries>(buyer).PurchaseOrderStatusAsync(Cancellation)).Single().Should().Match<OrderStatusRow>(r => r.Received == 0m && r.Returned == 0m && r.Remaining == 100m);
    }

    [Test]
    public async Task A_reopened_orders_lines_change_item_or_go_and_its_voided_RRs_and_RTVs_keep_what_came_on_them()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var sugar = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "S1", "Sugar", null, null, w.Kg, w.Sack, 50m, null, null, 50m, 100m, w.Mills, null, null, string.Empty, false, null, null, true, null, null,
            [new CatalogEntry(w.Mills, null, null, null, 2400m, null)]), null), Cancellation);
        var editor = UseCase<IPurchaseOrderEditor>(buyer);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        var placed = await GetAsync(w, await editor.SaveAsync(new PurchaseOrderSaveRequest(
            New(w) with { Lines = [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m), new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 2m, 1250m)] }, null), Cancellation));
        var (first, second) = (placed.Lines[0].Id, placed.Lines[1].Id);
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, first, 3m), placed.UpdatedAt), Cancellation);
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, second, 2m) with { Lines = [Receipt(w, null, second, 2m).Lines.Single() with { LotNumber = "L2" }] },
            await SavedAtAsync(buyer, placed.Id)), Cancellation);
        var lot = (await stock.GetAsync(placed.Id, Cancellation)).Returnable.First(l => l.PurchaseOrderLineId == second);
        await stock.ReturnAsync(new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), OnOrder(placed.Id, lot, 25m)), Cancellation);
        await editor.CompleteAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id), "Mill out of stock"), Cancellation);
        await editor.ReopenAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);
        var reopened = await GetAsync(w, placed.Id);
        var changes = buyer.GetRequiredService<RecordedChanges>();
        var publishedBefore = changes.Published.Count;

        await editor.SaveAsync(new PurchaseOrderSaveRequest(
            reopened with { Lines = [reopened.Lines[0] with { ItemId = sugar, Quantity = 1m, UnitPrice = 2400m }] }, reopened.UpdatedAt), Cancellation);

        var order = await GetAsync(w, placed.Id);
        order.Lines.Single().Should().Match<PurchaseOrderLineDetail>(l => l.Id == first && l.ItemId == sugar && l.StandardQuantity == 50m, "a sack is sugar's 50 kg now");
        var tabs = await stock.GetAsync(placed.Id, Cancellation);
        tabs.Received.OrderBy(l => l.Number).Select(l => (l.Number, l.PurchaseOrderLineId, l.ItemId, l.Quantity, l.IsVoided))
            .Should().Equal([("RR-2026-0001", 0, w.Flour, 3m, true), ("RR-2026-0002", 0, w.Flour, 2m, true)], "each voided RR keeps what came on it, naming no line now");
        tabs.Returned.Select(l => (l.Number, l.PurchaseOrderLineId, l.IsVoided)).Should().Equal([("RTV-2026-0001", 0, true)]);
        long[] receiptIds = [.. tabs.Received.Select(l => (long)l.ReceiptId)];
        changes.Published.Skip(publishedBefore).Where(c => c.Area == ChangeArea.Receiving).Select(c => c.Id).Should().BeEquivalentTo(receiptIds);

        var sack = Receipt(w, null, first, 1m) is var receipt ? receipt with { Lines = [receipt.Lines.Single() with { ItemId = sugar, LotNumber = "S1" }] } : null;
        (await stock.ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, sack, order.UpdatedAt), Cancellation)).Should().Be("RR-2026-0003", "the line takes sugar now");
        (await GetAsync(w, placed.Id)).Lines.Single().ReceivedStandardQuantity.Should().Be(50m);
    }

    [Test]
    public async Task Completing_an_order_short_lets_go_of_its_receive_draft()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var lineId = placed.Lines.Single().Id;
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, lineId, 1m), placed.UpdatedAt), Cancellation);
        var saved = await UseCase<IPurchaseOrderQueries>(buyer).GetAsync(placed.Id, Cancellation);

        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(new PurchaseOrderStep(placed.Id, saved.UpdatedAt, "Mill closed"), Cancellation);

        (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(placed.Id, Cancellation)).ReceiveDraft.Should().BeNull();
    }

    [Test]
    public async Task Goods_all_rejected_leave_the_order_placed_and_drafts_made_on_Receiving_before_show_as_its_one_draft()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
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
    public async Task A_partly_received_orders_line_changes_but_orders_no_less_than_came_and_what_came_takes_its_new_price()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var open = await GetAsync(w, await OpenAsync(w));
        await UseCase<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(
            new PurchaseOrderStockRequest(open.Id, Receipt(w, null, open.Lines.Single().Id, 1m), open.UpdatedAt), Cancellation);
        var received = await GetAsync(w, open.Id);
        var lessThanCame = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(received with { Lines = [received.Lines.Single() with { Quantity = 0.5m }] }, received.UpdatedAt), Cancellation);
        await lessThanCame.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: 1 of Flour came, so it can't order less than that.");
        var laterThanCame = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(received with { OrderedOn = Today.AddDays(3) }, received.UpdatedAt), Cancellation);
        await laterThanCame.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001's goods came on Dec 9, so it can't be dated after that.");
        DateTime? posted;
        await using (var before = CreateDbContext())
        {
            posted = (await before.Receipts.AsNoTracking().SingleAsync(Cancellation)).UpdatedAt;
        }

        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(received with { Remarks = "Price confirmed", Lines = [received.Lines.Single() with { Quantity = 9m, UnitPrice = 1300m, Discount = 100m }] }, received.UpdatedAt),
            Cancellation);

        var after = await GetAsync(w, open.Id);
        (after.Remarks, after.Lines.Single().Quantity, after.Lines.Single().UnitPrice, after.Lines.Single().ReceivedStandardQuantity, after.Status)
            .Should().Be(("Price confirmed", 9m, 1300m, 25m, PurchaseOrderStatus.PartlyReceived));
        await using var db = CreateDbContext();
        (await db.Set<ReceiptLine>().AsNoTracking().SingleAsync(Cancellation)).UnitPrice.Should().Be(1200m, "the sack that came is priced as the order now is, after its discount");
        ((await db.Receipts.AsNoTracking().SingleAsync(Cancellation)).UpdatedAt > posted).Should().BeTrue("its RR is changed now");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(25m, "the stock that came stays");
    }

    [Test]
    public async Task A_save_keeps_in_the_suppliers_catalog_only_a_price_it_typed_and_a_receive_line_goes_with_its_order_lines_item()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var older = await GetAsync(w, await OpenAsync(w));
        await OpenAsync(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1300m));
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(
            new PurchaseOrderStockRequest(older.Id, Receipt(w, null, older.Lines.Single().Id, 1m), older.UpdatedAt), Cancellation);
        var drafted = await GetAsync(w, older.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(drafted with { Remarks = "Call first" }, drafted.UpdatedAt), Cancellation);

        (await LastPriceAsync()).Should().Be(1300m, "saving the older order's remarks leaves the newer order's price");
        (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(older.Id, Cancellation)).ReceiveDraft.Should().NotBeNull("its line is still flour");

        var sugar = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "S1", "Sugar", null, null, w.Kg, w.Sack, 50m, null, null, null, null, w.Mills, null, null, string.Empty, false, null, null, true, null, null, []), null), Cancellation);
        var remarked = await GetAsync(w, older.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(remarked with { Lines = [remarked.Lines.Single() with { ItemId = sugar, UnitPrice = 2000m }] }, remarked.UpdatedAt), Cancellation);

        (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(older.Id, Cancellation)).ReceiveDraft.Should().BeNull("its flour line now orders sugar");
        (await LastPriceAsync()).Should().Be(1300m);
        (await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation)).Prices.Single(p => p.ItemId == sugar).LastPrice.Should().Be(2000m);

        async Task<decimal?> LastPriceAsync() =>
            (await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation)).Prices.Single(p => p.SupplierId == w.Mills && p.ItemId == w.Flour).LastPrice;
    }

    [Test]
    public async Task An_orders_tax_is_its_schemes_until_goods_come_then_the_one_it_kept_and_the_catalog_keeps_the_price_before_discount()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(New(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1300m, Discount: 50m)) with { TaxingSchemeId = TaxingScheme.VatId }, null),
            Cancellation);
        var open = await GetAsync(w, id);
        await UseCase<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(new PurchaseOrderStockRequest(id, Receipt(w, null, open.Lines.Single().Id, 1m), open.UpdatedAt), Cancellation);
        await RateVatAsync(buyer, 10m);
        var received = await GetAsync(w, id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(received with { Remarks = "Kept" }, received.UpdatedAt), Cancellation);
        var onAnother = () => UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(received with { TaxingSchemeId = TaxingScheme.NoTaxId }, received.UpdatedAt), Cancellation);

        (open.TaxingSchemeId, open.TaxName, open.TaxRate).Should().Be(((int?)TaxingScheme.VatId, "VAT", 12m), "the scheme's name and rate as it's saved");
        (await GetAsync(w, id)).TaxRate.Should().Be(12m, "received into, it keeps its rate");
        (await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Single().Total.Should().Be(5600m, "4 sacks at 1,250 after discount, and 12% VAT");
        await onAnother.Should().ThrowAsync<BusinessRuleException>("goods have come, so its taxing scheme stays");
        var choices = await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation);
        choices.TaxingSchemes.Single(t => t.Id == TaxingScheme.VatId).Rate.Should().Be(10m);
        choices.Prices.Single(p => p.SupplierId == w.Mills && p.ItemId == w.Flour).LastPrice.Should().Be(1300m, "the catalog keeps the price before discount");
        choices.LastPrices.Single(p => p.ItemId == w.Flour).StandardUnitPrice.Should().Be(52m, "1,300 a sack of 25 kg");
    }

    [Test]
    public async Task An_order_nothing_has_come_against_takes_its_schemes_rate_at_its_next_save()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(New(w) with { TaxingSchemeId = TaxingScheme.VatId }, null), Cancellation);
        await RateVatAsync(buyer, 10m);

        (await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Single().Total.Should().Be(5600m, "listed at the 12% it was saved at");
        var open = await GetAsync(w, id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(open, open.UpdatedAt), Cancellation);
        (await UseCase<IPurchaseOrderQueries>(buyer).ListAsync(Cancellation)).Single().Total.Should().Be(5500m, "saved again at the scheme's 10%");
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

        (plain.TaxingSchemeId, plain.TaxName, plain.TaxRate).Should().Be(((int?)null, "", 0m), "Mills Co had no scheme then, and No Tax, whatever its rate, isn't assumed");
        (theirs.TaxingSchemeId, theirs.TaxRate).Should().Be(((int?)TaxingScheme.VatId, 12m), "Mills Co's orders start on VAT");
        await onOld.Should().ThrowAsync<BusinessRuleException>().WithMessage("That taxing scheme isn't in use any more. Pick another.");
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

        await intoOldRoom.Should().ThrowAsync<BusinessRuleException>().WithMessage("That location isn't in use any more. Pick another to receive into.");
        await expectedEarly.Should().ThrowAsync<BusinessRuleException>().WithMessage("The delivery can't be expected before the order.");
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
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 is numbered, so it's kept*");
    }

    [Test]
    public async Task Goods_come_on_an_order_go_back_on_its_Return_tab_never_more_than_came_and_the_order_keeps_its_step()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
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
        await using (var db = CreateDbContext())
        {
            (await db.SupplierReturns.AsNoTracking().SingleAsync(Cancellation)).PurchaseOrderId.Should().Be(placed.Id);
        }

        (await UseCase<IReportQueries>(buyer).PurchaseOrderStatusAsync(Cancellation)).Single().Should().Match<OrderStatusRow>(r => r.Received == 75m && r.Returned == 25m && r.Remaining == 25m);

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
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        var editor = UseCase<IPurchaseOrderEditor>(admin);
        var approved = await OpenAsync(w);
        var placed = await PlacedAsync(w);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, placed.Lines.Single().Id, 1m), placed.UpdatedAt), Cancellation);
        var draftId = (await stock.GetAsync(placed.Id, Cancellation)).ReceiveDraft!.Id;
        var cancelled = await OpenAsync(w);
        await UseCase<IPurchaseOrderEditor>(buyer).CancelAsync(new PurchaseOrderStep(cancelled, await SavedAtAsync(buyer, cancelled), "Bought elsewhere"), Cancellation);
        var rejected = await PlacedAsync(w);
        var allRejected = Receipt(w, null, rejected.Lines.Single().Id, 1m) is var receipt
            ? receipt with { Lines = [receipt.Lines.Single() with { IsRejected = true, RejectReason = "Wet" }] }
            : null;
        (await stock.ReceiveAsync(new PurchaseOrderStockRequest(rejected.Id, allRejected, rejected.UpdatedAt), Cancellation)).Should().Be("RR-2026-0001");

        var buyers = async () => await UseCase<IPurchaseOrderEditor>(buyer).DeleteAsync(new PurchaseOrderStep(approved, await SavedAtAsync(buyer, approved)), Cancellation);
        await buyers.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("PO-2026-0001 is numbered, so it's kept: cancel it instead. Only an administrator can delete it.");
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

    [Test]
    public async Task A_partly_received_order_takes_new_lines_and_changes_or_loses_those_nothing_came_against_but_keeps_the_one_that_came()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await GetAsync(w, await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(
            New(w) with { Lines = [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m), new PurchaseOrderLineDetail(0, w.Flour, w.Kg, 10m, 50m)] }, null), Cancellation));
        await UseCase<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(
            new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, placed.Lines[0].Id, 1m), placed.UpdatedAt), Cancellation);
        var partly = await GetAsync(w, placed.Id);
        var editor = UseCase<IPurchaseOrderEditor>(buyer);

        var cameGone = () => editor.SaveAsync(new PurchaseOrderSaveRequest(partly with { Lines = [partly.Lines[1]] }, partly.UpdatedAt), Cancellation);
        await cameGone.Should().ThrowAsync<BusinessRuleException>().WithMessage("Goods have come against Flour on PO-2026-0001, so its line stays.");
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
        await UseCase<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(
            new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, placed.Lines.Single().Id, 4m), placed.UpdatedAt), Cancellation);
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
        (await db.Receipts.AsNoTracking().SingleAsync(Cancellation)).Status.Should().Be(ReceiptStatus.Posted, "nothing that came was undone");
        (await db.Set<ReceiptLine>().AsNoTracking().SingleAsync(Cancellation)).UnitPrice.Should().Be(1300m);
    }

    [Test]
    public async Task A_completed_order_more_came_on_is_corrected_leaving_the_catalog_and_the_prices_it_didnt_change()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var editor = UseCase<IPurchaseOrderEditor>(buyer);
        await UseCase<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(
            new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, placed.Lines.Single().Id, 5m), placed.UpdatedAt), Cancellation);
        await editor.CompleteAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await using (var db = CreateDbContext())
        {
            // Since the goods came: a sack of flour is 50 kg now, and the RR line was posted at an older price.
            await db.Items.Where(i => i.Id == w.Flour).ExecuteUpdateAsync(set => set.SetProperty(i => i.PurchasingFactor, (decimal?)50m), Cancellation);
            await db.Set<ReceiptLine>().ExecuteUpdateAsync(set => set.SetProperty(l => l.UnitPrice, (decimal?)1100m), Cancellation);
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
            .Should().Be(1250m, "a completed order corrected leaves the catalog to the orders since");

        async Task<decimal?> ReceiptPriceAsync()
        {
            await using var db = CreateDbContext();
            return (await db.Set<ReceiptLine>().AsNoTracking().SingleAsync(Cancellation)).UnitPrice;
        }
    }

    [Test]
    public async Task A_completed_short_orders_line_nothing_came_against_keeps_its_size_when_the_items_unit_changed_since()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await GetAsync(w, await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(
            New(w) with { Lines = [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m), new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 2m, 1250m)] }, null), Cancellation));
        await UseCase<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(
            new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, placed.Lines[0].Id, 4m), placed.UpdatedAt), Cancellation);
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
            "the 2 sacks that didn't come are still 50 kg short, not 100");
    }

    [Test]
    public async Task Another_supplier_takes_the_orders_receipts_returns_and_the_lots_only_it_brought_in()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var bakers = await UseCase<ISupplierEditor>(buyer).SaveAsync(
            new SupplierSaveRequest(new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        var first = await PlacedAsync(w);
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(first.Id, Receipt(w, null, first.Lines.Single().Id, 3m), first.UpdatedAt), Cancellation);
        var lot = (await stock.GetAsync(first.Id, Cancellation)).Returnable.Single();
        await stock.ReturnAsync(new PurchaseOrderStockRequest(first.Id, null, await SavedAtAsync(buyer, first.Id), OnOrder(first.Id, lot, 25m)), Cancellation);
        var received = await GetAsync(w, first.Id);
        DateTime? receiptChanged, returnChanged;
        await using (var db = CreateDbContext())
        {
            (receiptChanged, returnChanged) = ((await db.Receipts.AsNoTracking().SingleAsync(Cancellation)).UpdatedAt, (await db.SupplierReturns.AsNoTracking().SingleAsync(Cancellation)).UpdatedAt);
            (await db.Items.AsNoTracking().SingleAsync(i => i.Id == w.Flour, Cancellation)).LastSupplierId.Should().Be(w.Mills);
        }

        var changes = buyer.GetRequiredService<RecordedChanges>();
        var publishedBefore = changes.Published.Count;

        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(received with { SupplierId = bakers }, received.UpdatedAt), Cancellation);

        int receiptId;
        await using (var db = CreateDbContext())
        {
            var (receipt, supplierReturn) = (await db.Receipts.AsNoTracking().SingleAsync(Cancellation), await db.SupplierReturns.AsNoTracking().SingleAsync(Cancellation));
            receiptId = receipt.Id;
            (receipt.SupplierId, supplierReturn.SupplierId).Should().Be((bakers, bakers));
            (receipt.UpdatedAt > receiptChanged, supplierReturn.UpdatedAt > returnChanged).Should().Be((true, true), "each is changed now");
            (await db.StockLots.AsNoTracking().SingleAsync(Cancellation)).SupplierId.Should().Be(bakers, "only the order's receipt brought lot L1 in");
            (await db.Items.AsNoTracking().SingleAsync(i => i.Id == w.Flour, Cancellation)).LastSupplierId
                .Should().Be(bakers, "the order's receipt is flour's latest, so Reorder Stock turns to the supplier it came from");
        }

        changes.Published.Skip(publishedBefore).Should().Contain([(ChangeArea.PurchaseOrders, first.Id), (ChangeArea.Receiving, receiptId), (ChangeArea.Stock, 0), (ChangeArea.Items, w.Flour)])
            .And.NotContain(c => c.Area == ChangeArea.Returns, "its RTV shows on the order, never on Stores Returns");

        // A second order brings in more of lot L1: moved back, the first order leaves the lot as it is.
        var second = await PlacedAsync(w);
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(second.Id, Receipt(w, null, second.Lines.Single().Id, 1m), second.UpdatedAt), Cancellation);
        var moved = await GetAsync(w, first.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(moved with { SupplierId = w.Mills }, moved.UpdatedAt), Cancellation);

        await using var check = CreateDbContext();
        (await check.StockLots.AsNoTracking().SingleAsync(Cancellation)).SupplierId.Should().Be(bakers, "another order's receipt brought lot L1 in too");
        (await check.Receipts.AsNoTracking().Where(r => r.PurchaseOrderId == first.Id).SingleAsync(Cancellation)).SupplierId.Should().Be(w.Mills);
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
        await UseCase<IPurchaseOrderStockEditor>(buyer).ReceiveAsync(new PurchaseOrderStockRequest(placed.Id, Receipt(w, null, open.Lines.Single().Id, 1m), open.UpdatedAt), Cancellation);
        var partly = await GetAsync(w, placed.Id);

        var otherSupplier = () => editor.SaveAsync(new PurchaseOrderSaveRequest(partly with { SupplierId = w.Mills }, partly.UpdatedAt), Cancellation);
        var otherPrice = () => editor.SaveAsync(new PurchaseOrderSaveRequest(partly with { Lines = [partly.Lines.Single() with { UnitPrice = 1300m }] }, partly.UpdatedAt), Cancellation);

        await otherSupplier.Should().ThrowAsync<NoRightException>().WithMessage(
            "Goods have come on PO-2026-0001, so another supplier or price changes its RRs too, and you don't have the right to change Receiving. An administrator can give it in Settings → Users.");
        await otherPrice.Should().ThrowAsync<NoRightException>();
        await editor.SaveAsync(new PurchaseOrderSaveRequest(partly with { Remarks = "Rush the rest", Lines = [partly.Lines.Single() with { Quantity = 5m }] }, partly.UpdatedAt), Cancellation);
        var after = await GetAsync(w, placed.Id);
        (after.SupplierId, after.Remarks, after.Lines.Single().Quantity, after.Lines.Single().UnitPrice).Should().Be((bakers, (string?)"Rush the rest", 5m, 1250m),
            "what leaves what came as it came takes only the order's own right");
        await using var db = CreateDbContext();
        var receipt = await db.Receipts.AsNoTracking().Include(r => r.Lines).SingleAsync(Cancellation);
        (receipt.SupplierId, receipt.Lines.Single().UnitPrice).Should().Be((bakers, (decimal?)1250m), "what came stays as it came");
    }

    [Test]
    public async Task Another_supplier_leaves_an_items_last_supplier_to_the_receipt_that_accepted_it()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var bakers = await UseCase<ISupplierEditor>(buyer).SaveAsync(
            new SupplierSaveRequest(new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        var accepted = await PlacedAsync(w);
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(accepted.Id, Receipt(w, null, accepted.Lines.Single().Id, 1m), accepted.UpdatedAt), Cancellation);
        var rejected = await PlacedAsync(w);
        var torn = Receipt(w, null, rejected.Lines.Single().Id, 1m) is var receipt
            ? receipt with { Lines = [receipt.Lines.Single() with { LotNumber = "L2", IsRejected = true, RejectReason = "Torn" }] }
            : null;
        await stock.ReceiveAsync(new PurchaseOrderStockRequest(rejected.Id, torn, rejected.UpdatedAt), Cancellation);
        var turnedAway = await GetAsync(w, rejected.Id);

        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(turnedAway with { SupplierId = bakers }, turnedAway.UpdatedAt), Cancellation);

        (await ReceiptSupplierAsync(rejected.Id), await LastSupplierAsync()).Should().Be((bakers, (int?)w.Mills),
            "the later receipt only turned its sack away, so it never made its supplier flour's last");
        var cameFirst = await GetAsync(w, accepted.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(cameFirst with { SupplierId = bakers }, cameFirst.UpdatedAt), Cancellation);
        (await LastSupplierAsync()).Should().Be(bakers, "the first order's receipt is still the latest to accept flour");

        async Task<int> ReceiptSupplierAsync(int orderId)
        {
            await using var db = CreateDbContext();
            return (await db.Receipts.AsNoTracking().SingleAsync(r => r.PurchaseOrderId == orderId, Cancellation)).SupplierId;
        }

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

        await save.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 is cancelled, so it doesn't change.");
    }

    private static SupplierReturnDetail OnOrder(int orderId, ReturnableLot lot, decimal quantity, string? reason = "Wet sacks") => new(
        0, null, ReceiptStatus.Draft, Today, 0, reason, null, null, null,
        [new SupplierReturnLineDetail(lot.ItemId, lot.LotId, lot.LocationId, lot.Sublocation, quantity, lot.ReceiptLineId)], orderId);

    private static async Task<DateTime?> SavedAtAsync(ServiceProvider user, int orderId) =>
        (await UseCase<IPurchaseOrderQueries>(user).GetAsync(orderId, Cancellation)).UpdatedAt;

    private static ReceiptDetail Receipt(World w, int? order, int? orderLine, decimal sacks) => new(
        0, null, ReceiptStatus.Draft, Today, w.Mills, null, null, null, null, null,
        [new ReceiptLineDetail(w.Flour, w.Sack, sacks, "L1", null, Location.WarehouseId, string.Empty, null, false, null, PurchaseOrderLineId: orderLine)],
        order);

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

    private static PurchaseOrderDetail New(World w, PurchaseOrderLineDetail? line = null) =>
        new(0, null, PurchaseOrderStatus.Placed, Today, w.Mills, null, null, null, 0, null, null,
            [line ?? new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]);

    private sealed record World(ServiceProvider Buyer, int Kg, int Sack, int Flour, int Mills);

    private async Task<World> WorldAsync()
    {
        var buyerUser = await SeedUserAsync("buyer", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true),
            Right(AccessArea.Receiving, edit: true), Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.Reports),
        ]);
        var buyer = UseCasesAs(buyerUser);
        await UseCase<IUnitOfMeasureEditor>(buyer).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        var mills = await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, sack, 25m, null, null, 50m, 100m, mills, null, null, string.Empty, false, null, null, true, null, null,
            [new CatalogEntry(mills, null, null, null, 1250m, null)]), null), Cancellation);
        return new World(buyer, kg, sack, flour, mills);
    }
}
