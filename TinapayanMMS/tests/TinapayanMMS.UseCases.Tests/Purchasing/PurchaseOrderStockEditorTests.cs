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
using TinapayanMMS.UseCases.Reports;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Purchasing;

/// <summary>
/// A purchase order's Receive and Return tabs (docs/adr/0045): Save settles stock with what they say, under the order's own
/// number — a row added brings goods in, one raised, lowered, moved or taken off posts the difference, and stock that has
/// gone can't be taken back.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PurchaseOrderStockEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    public async Task Goods_come_in_on_the_order_in_parts_each_save_settling_stock_under_its_own_number()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m, Discount: 10m, IsDiscountPercent: true));
        var line = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);

        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, line, 2m), placed.UpdatedAt), Cancellation);
        var partly = await OrderAsync(w, placed.Id);
        var stale = () => stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, line, 2m), placed.UpdatedAt), Cancellation);
        await stale.Should().ThrowAsync<SavedSinceException>();
        var came = await stock.GetAsync(placed.Id, Cancellation);
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [.. came.Received, .. Sacks(w, line, 1m, lot: "L2")], partly.UpdatedAt), Cancellation);
        var both = await stock.GetAsync(placed.Id, Cancellation);

        (partly.Status, partly.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.PartlyReceived, 50m));
        came.Received.Single().Should().Match<ReceivedLineDetail>(l => l.LotNumber == "L1" && l.UnitPrice == 1125m, "a sack at 1,250 less 10%");
        both.Received.Select(l => (l.LotNumber, l.Quantity)).Should().Equal(("L1", 2m), ("L2", 1m));
        both.Received[0].Id.Should().Be(came.Received[0].Id, "the line that was saved before keeps its id");
        (await OrderAsync(w, placed.Id)).Lines.Single().ReceivedStandardQuantity.Should().Be(75m);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(75m);
        await using var db = CreateDbContext();
        (await db.StockMovements.AsNoTracking().OrderBy(m => m.Id).Select(m => new { m.FormType, m.FormNumber, m.FormId, m.Quantity }).ToListAsync(Cancellation))
            .Should().BeEquivalentTo(
                [new { FormType = "PO", FormNumber = "PO-2026-0001", FormId = (int?)placed.Id, Quantity = 50m }, new { FormType = "PO", FormNumber = "PO-2026-0001", FormId = (int?)placed.Id, Quantity = 25m }],
                o => o.WithStrictOrdering());
    }

    [Test]
    public async Task A_row_raised_lowered_or_taken_off_posts_the_difference_and_the_movements_stay_append_only()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var line = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, line, 2m), placed.UpdatedAt), Cancellation);
        var saved = (await stock.GetAsync(placed.Id, Cancellation)).Received.Single();

        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, [saved with { Quantity = 3m }], await SavedAtAsync(buyer, placed.Id)), Cancellation);
        var raised = (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total;
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, [saved with { Quantity = 1m }], await SavedAtAsync(buyer, placed.Id)), Cancellation);
        var lowered = (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total;
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, [], await SavedAtAsync(buyer, placed.Id)), Cancellation);

        (raised, lowered).Should().Be((75m, 25m));
        var order = await OrderAsync(w, placed.Id);
        (order.Status, order.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.Placed, 0m), "nothing came after all, so it's on order again");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(0m);
        (await stock.GetAsync(placed.Id, Cancellation)).Received.Should().BeEmpty();
        await using var db = CreateDbContext();
        (await db.StockMovements.AsNoTracking().OrderBy(m => m.Id).Select(m => new { m.Quantity, Out = m.FromLocationId != null, m.Remarks }).ToListAsync(Cancellation))
            .Should().BeEquivalentTo(
                [
                    new { Quantity = 50m, Out = false, Remarks = (string?)null },
                    new { Quantity = 25m, Out = false, Remarks = (string?)null },
                    new { Quantity = 50m, Out = true, Remarks = (string?)"What came in was corrected" },
                    new { Quantity = 25m, Out = true, Remarks = (string?)"What came in was corrected" },
                ],
                o => o.WithStrictOrdering());
    }

    [Test]
    public async Task A_row_whose_lot_or_place_changed_is_taken_back_where_it_was_and_put_where_it_is_now()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, placed.Lines.Single().Id, 2m), placed.UpdatedAt), Cancellation);
        var saved = (await stock.GetAsync(placed.Id, Cancellation)).Received.Single();

        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [saved with { LocationId = w.Chiller, Sublocation = "B2" }], await SavedAtAsync(buyer, placed.Id)), Cancellation);

        var where = await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation);
        where.Total.Should().Be(50m, "it's all still in, in another place");
        where.Lots.Should().ContainSingle().Which.Should().Match<StockLotLine>(l => l.Place == "Chiller/B2" && l.Quantity == 50m);
        await using var db = CreateDbContext();
        (await db.StockMovements.AsNoTracking().CountAsync(Cancellation)).Should().Be(3, "what came in, taken back out of the warehouse, and put into the chiller");
    }

    [Test]
    public async Task Stock_that_has_gone_cant_be_taken_back_and_the_save_writes_nothing()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, placed.Lines.Single().Id, 2m), placed.UpdatedAt), Cancellation);
        var saved = (await stock.GetAsync(placed.Id, Cancellation)).Received.Single();
        await using (var db = CreateDbContext())
        {
            // 25 kg of the 50 kg went to production since.
            await db.StockLevels.ExecuteUpdateAsync(set => set.SetProperty(l => l.Quantity, 25m), Cancellation);
        }

        var takeItBack = async () => await stock.SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, [], await SavedAtAsync(buyer, placed.Id)), Cancellation);

        await takeItBack.Should().ThrowAsync<BusinessRuleException>().WithMessage("*Flour*L1*");
        (await stock.GetAsync(placed.Id, Cancellation)).Received.Single().Id.Should().Be(saved.Id, "the row stays, nothing written");
        (await OrderAsync(w, placed.Id)).Lines.Single().ReceivedStandardQuantity.Should().Be(50m);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(25m);
    }

    [Test]
    public async Task A_lot_with_no_number_of_the_suppliers_is_named_after_the_order_and_its_row_and_keeps_that_name()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var line = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        var unnamed = Sacks(w, line, 1m, lot: string.Empty);

        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, [.. unnamed, .. Sacks(w, line, 2m, lot: string.Empty)], placed.UpdatedAt), Cancellation);
        var named = await stock.GetAsync(placed.Id, Cancellation);
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [named.Received[0] with { Quantity = 2m }, named.Received[1]], await SavedAtAsync(buyer, placed.Id)), Cancellation);

        named.Received.Select(l => l.LotNumber).Should().Equal("PO-2026-0001/1", "PO-2026-0001/2");
        (await stock.GetAsync(placed.Id, Cancellation)).Received.Select(l => (l.LotNumber, l.Quantity))
            .Should().Equal([("PO-2026-0001/1", 2m), ("PO-2026-0001/2", 2m)], "a row saved keeps the name it was saved under");
        await using var db = CreateDbContext();
        (await db.StockLots.AsNoTracking().CountAsync(Cancellation)).Should().Be(2);
    }

    [Test]
    public async Task Each_row_keeps_its_own_day_and_the_suppliers_delivery_receipt()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var line = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        var first = Sacks(w, line, 1m).Single() with { ReceivedOn = Today, Reference = "DR-7" };
        var second = Sacks(w, line, 1m, lot: "L2").Single() with { ReceivedOn = Today.AddDays(2), Reference = "DR-9" };

        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, [first, second], placed.UpdatedAt), Cancellation);

        (await stock.GetAsync(placed.Id, Cancellation)).Received.Select(l => (l.ReceivedOn, l.Reference))
            .Should().Equal((Today, (string?)"DR-7"), (Today.AddDays(2), (string?)"DR-9"));
    }

    [Test]
    public async Task What_went_back_is_settled_by_Save_too_never_more_than_came_and_the_order_keeps_its_step()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, placed.Lines.Single().Id, 3m), placed.UpdatedAt), Cancellation);
        var lot = (await stock.GetAsync(placed.Id, Cancellation)).Returnable.Single();
        (lot.LotNumber, lot.OnHand, lot.Came).Should().Be(("L1", 75m, 75m));

        var tooMuch = async () => await stock.SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), Back(lot, 80m)), Cancellation);
        await tooMuch.Should().ThrowAsync<BusinessRuleException>().WithMessage("Only 75 kg of Flour lot L1 came in on line 1: no more than that goes back.");
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), Back(lot, 25m)), Cancellation);
        var went = await stock.GetAsync(placed.Id, Cancellation);
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, null, await SavedAtAsync(buyer, placed.Id), [went.Returned.Single() with { Quantity = 10m }]), Cancellation);
        var lowered = await stock.GetAsync(placed.Id, Cancellation);

        went.Returned.Single().Should().Match<ReturnedLineDetail>(l => l.Quantity == 25m && l.ReceivedLineId == lot.ReceivedLineId && l.Reason == "Wet sacks");
        lowered.Returned.Single().Quantity.Should().Be(10m);
        var order = await OrderAsync(w, placed.Id);
        (order.Status, order.Lines.Single().ReceivedStandardQuantity).Should().Be(
            (PurchaseOrderStatus.PartlyReceived, 75m), "a return doesn't make the order still to come again");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(65m);
        (await UseCase<IReportQueries>(buyer).PurchaseOrderStatusAsync(Cancellation)).Single()
            .Should().Match<OrderStatusRow>(r => r.Received == 75m && r.Returned == 10m && r.Remaining == 25m);
    }

    [Test]
    public async Task A_row_whose_goods_have_gone_back_isnt_taken_off_without_its_return()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, placed.Lines.Single().Id, 3m), placed.UpdatedAt), Cancellation);
        var lot = (await stock.GetAsync(placed.Id, Cancellation)).Returnable.Single();
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), Back(lot, 25m)), Cancellation);

        var onlyTheRow = async () => await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, [], await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await onlyTheRow.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("Some of what came on line 1 has gone back to the supplier: take its line off the Return tab too, in this save.");

        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, [], await SavedAtAsync(buyer, placed.Id), []), Cancellation);

        var after = await stock.GetAsync(placed.Id, Cancellation);
        (after.Received.Count, after.Returned.Count).Should().Be((0, 0), "the delivery and its return are undone in one save");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(0m);
        (await OrderAsync(w, placed.Id)).Status.Should().Be(PurchaseOrderStatus.Placed);
    }

    [Test]
    public async Task Receive_Everything_completes_the_order_and_takes_Purchase_Orders_Edit_right_besides_Receivings()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var line = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        using var receiver = UseCasesAs(await SeedUserAsync("receiver", rights: [Right(AccessArea.PurchaseOrders), Right(AccessArea.Receiving, edit: true)]));
        using var clerk = UseCasesAs(await SeedUserAsync("clerk", rights: [Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.Receiving)]));

        var receivers = () => UseCase<IPurchaseOrderStockEditor>(receiver).SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, Sacks(w, line, 4m), placed.UpdatedAt, Completes: true), Cancellation);
        await receivers.Should().ThrowAsync<NoRightException>("completing it takes the order's own Edit right");
        var clerks = () => UseCase<IPurchaseOrderStockEditor>(clerk).SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, Sacks(w, line, 4m), placed.UpdatedAt), Cancellation);
        await clerks.Should().ThrowAsync<NoRightException>("what came takes Receiving's Edit right");
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, line, 4m), placed.UpdatedAt, Completes: true), Cancellation);

        var completed = await OrderAsync(w, placed.Id);
        (completed.Status, completed.Reason).Should().Be((PurchaseOrderStatus.Received, (string?)null));
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(100m);
    }

    [Test]
    public async Task A_completed_orders_Receive_tab_waits_for_a_reopening_while_what_came_in_can_still_go_back()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var line = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, line, 3m), placed.UpdatedAt), Cancellation);
        await UseCase<IPurchaseOrderEditor>(buyer).CompleteAsync(
            new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id), "Mill out of stock"), Cancellation);
        var came = await stock.GetAsync(placed.Id, Cancellation);

        var more = async () => await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [.. came.Received, .. Sacks(w, line, 1m, lot: "L2")], await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await more.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 is completed: reopen it for goods to come in on it again.");
        var asItIs = async () => await stock.SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, came.Received, await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await asItIs.Should().NotThrowAsync("a save that changes nothing of the tabs is let through");
        var lot = came.Returnable.Single();
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, null, await SavedAtAsync(buyer, placed.Id),
            [new ReturnedLineDetail(0, lot.ReceivedLineId, lot.LocationId, lot.Sublocation, 5m, Today, "Wet sacks")]), Cancellation);
        (await stock.GetAsync(placed.Id, Cancellation)).Returned.Single().Quantity.Should().Be(5m, "what came in can still go back once the order is completed");

        await UseCase<IPurchaseOrderEditor>(buyer).ReopenAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [.. came.Received, .. Sacks(w, line, 1m, lot: "L2")], await SavedAtAsync(buyer, placed.Id)), Cancellation);

        (await stock.GetAsync(placed.Id, Cancellation)).Received.Count.Should().Be(2);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(95m, "four sacks came in and 5 kg went back");
    }

    [Test]
    public async Task Nothing_goes_back_on_an_order_nothing_has_come_against()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);

        var tooEarly = () => stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, null, placed.UpdatedAt, [new ReturnedLineDetail(0, 0, Location.WarehouseId, string.Empty, 1m, Today, "Wet")]), Cancellation);

        await tooEarly.Should().ThrowAsync<BusinessRuleException>().WithMessage("Nothing has come in on PO-2026-0001: there's nothing of it to send back.");
    }

    [Test]
    public async Task What_came_in_publishes_the_order_stock_and_each_item_that_moved()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var changes = buyer.GetRequiredService<RecordedChanges>();
        var before = changes.Published.Count;

        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, Sacks(w, placed.Lines.Single().Id, 1m), placed.UpdatedAt), Cancellation);

        changes.Published.Skip(before).Should().Contain([(ChangeArea.PurchaseOrders, placed.Id), (ChangeArea.Stock, 0), (ChangeArea.Items, w.Flour)])
            .And.NotContain(c => c.Area == ChangeArea.Returns, "what goes back shows on the order, never on Stores Returns");
    }

    [Test]
    public async Task A_row_added_above_a_saved_one_is_named_after_a_place_no_other_row_holds()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var line = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);

        // A row with no lot number of the supplier's is named after the order and its place in the table; saved, it keeps
        // that name. A row added above it takes its place, but must not take its name: they're two lots.
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, line, 1m, lot: string.Empty), placed.UpdatedAt), Cancellation);
        var first = (await stock.GetAsync(placed.Id, Cancellation)).Received.Single();
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [.. Sacks(w, line, 2m, lot: string.Empty), first], await SavedAtAsync(buyer, placed.Id)), Cancellation);

        var came = (await stock.GetAsync(placed.Id, Cancellation)).Received;
        came.Select(l => (l.Quantity, l.LotNumber)).Should().Equal((2m, "PO-2026-0001/2"), (1m, "PO-2026-0001/1"));
        came.Select(l => l.LotId).Distinct().Should().HaveCount(2, "two names are two lots");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(75m);
    }

    [Test]
    public async Task A_delivery_moved_to_another_place_and_sent_back_from_it_goes_in_one_save()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, placed.Lines.Single().Id, 2m), placed.UpdatedAt), Cancellation);
        var came = await stock.GetAsync(placed.Id, Cancellation);
        var lot = came.Returnable.Single();

        // In one save the 50 kg are put away in the Chiller instead, and 25 of them go back from there. Both tabs are
        // settled before anything is posted, and what comes into a place goes in first, so the 25 don't ask for stock
        // that this same save brings there.
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id,
            [came.Received.Single() with { LocationId = w.Chiller, Sublocation = "B2" }],
            await SavedAtAsync(buyer, placed.Id),
            [new ReturnedLineDetail(0, lot.ReceivedLineId, w.Chiller, "B2", 25m, Today, "Wet sacks")]),
            Cancellation);

        var after = await stock.GetAsync(placed.Id, Cancellation);
        (after.Received.Single().LocationId, after.Returned.Single().Quantity).Should().Be((w.Chiller, 25m));
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(25m);
        (await UseCase<IReportQueries>(buyer).PurchaseOrderStatusAsync(Cancellation)).Single()
            .Should().Match<OrderStatusRow>(r => r.Received == 50m && r.Returned == 25m);
    }

    [Test]
    public async Task A_row_isnt_lowered_under_what_has_gone_back_of_it()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, placed.Lines.Single().Id, 4m), placed.UpdatedAt), Cancellation);
        var came = await stock.GetAsync(placed.Id, Cancellation);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, null, await SavedAtAsync(buyer, placed.Id), Back(came.Returnable.Single(), 50m)), Cancellation);

        var under = async () => await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [came.Received.Single() with { Quantity = 1m }], await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await under.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("Line 1 can't come down to less than what has gone back to the supplier of it: lower its lines on the Return tab first, in this save.");

        // Lowered to what's left of it, with the return as it stands, it's let through.
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [came.Received.Single() with { Quantity = 2m }], await SavedAtAsync(buyer, placed.Id)), Cancellation);

        var after = await stock.GetAsync(placed.Id, Cancellation);
        (after.Received.Single().Quantity, after.Returned.Single().Quantity).Should().Be((2m, 50m));
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(0m);
    }

    [Test]
    public async Task An_items_last_supplier_is_the_supplier_of_its_latest_delivery_whichever_row_was_saved_last()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var bakers = await UseCase<ISupplierEditor>(buyer).SaveAsync(
            new SupplierSaveRequest(new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        var early = await PlacedAsync(w);
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            early.Id, [.. Sacks(w, early.Lines.Single().Id, 1m, lot: "L1").Select(l => l with { ReceivedOn = Today.AddDays(-9) })], early.UpdatedAt), Cancellation);
        var late = await PlacedAsync(w, supplier: bakers);
        await stock.SaveAsync(new PurchaseOrderStockRequest(late.Id, Sacks(w, late.Lines.Single().Id, 1m, lot: "L2"), late.UpdatedAt), Cancellation);

        // The earlier order's delivery is raised afterwards: the latest delivery is still the later order's, and the
        // item's last supplier is that order's, whatever the goods that moved in this save.
        var came = await stock.GetAsync(early.Id, Cancellation);
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            early.Id, [came.Received.Single() with { Quantity = 2m }], await SavedAtAsync(buyer, early.Id)), Cancellation);

        await using var db = CreateDbContext();
        (await db.Items.AsNoTracking().SingleAsync(i => i.Id == w.Flour, Cancellation)).LastSupplierId.Should().Be(bakers);
    }

    [Test]
    public async Task A_non_stocked_item_comes_in_on_the_order_with_no_lot_and_no_stock_and_its_line_stays_so_when_the_item_is_stocked_after()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await TypeAsync(w, InventoryType.NonStocked);
        var placed = await PlacedAsync(w);
        var line = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);

        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [.. Sacks(w, line, 2m).Select(l => l with { ExpiryDate = Today.AddDays(90), Sublocation = "B2" })], placed.UpdatedAt), Cancellation);
        var came = await stock.GetAsync(placed.Id, Cancellation);

        came.Received.Single().Should().Match<ReceivedLineDetail>(l => l.LotId == null && l.LotNumber == "" && l.ExpiryDate == null && l.Sublocation == "" && l.UnitPrice == 1250m);
        came.Returnable.Should().BeEmpty("nothing of it is in stock to send back");
        (await OrderAsync(w, placed.Id)).Should().Match<PurchaseOrderDetail>(o => o.Status == PurchaseOrderStatus.PartlyReceived && o.Lines.Single().ReceivedStandardQuantity == 50m);
        await using (var db = CreateDbContext())
        {
            (await db.StockMovements.AsNoTracking().CountAsync(Cancellation)).Should().Be(0);
            (await db.Items.AsNoTracking().SingleAsync(i => i.Id == w.Flour, Cancellation)).LastSupplierId.Should().Be(w.Mills, "it still came from the order's supplier");
        }

        // Stocked from now on: the line saved before still brought nothing in, and a new one brings its lot in.
        await TypeAsync(w, InventoryType.Stocked);
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [came.Received.Single() with { Quantity = 3m }, .. Sacks(w, line, 1m, lot: "L2")], await SavedAtAsync(buyer, placed.Id)), Cancellation);

        (await stock.GetAsync(placed.Id, Cancellation)).Received.Select(l => (l.LotNumber, l.LotId is null)).Should().Equal((string.Empty, true), ("L2", false));
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(25m);
        (await OrderAsync(w, placed.Id)).Lines.Single().ReceivedStandardQuantity.Should().Be(100m);
    }

    // The flour made stocked or non-stocked on Items.
    private static async Task TypeAsync(World w, InventoryType type)
    {
        var item = await UseCase<IItemQueries>(w.Buyer).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(w.Buyer).SaveAsync(new ItemSaveRequest(item with { InventoryType = type }, item.UpdatedAt), Cancellation);
    }

    private static ReceivedLineDetail[] Sacks(World w, int orderLine, decimal sacks, string lot = "L1") =>
        [Came(w.Flour, w.Sack, sacks, lot) with { PurchaseOrderLineId = orderLine, ReceivedOn = Today }];

    private static ReturnedLineDetail[] Back(ReturnableLot lot, decimal quantity, string? reason = "Wet sacks") =>
        [new ReturnedLineDetail(0, lot.ReceivedLineId, lot.LocationId, lot.Sublocation, quantity, Today, reason)];

    private static async Task<DateTime?> SavedAtAsync(ServiceProvider user, int orderId) =>
        (await UseCase<IPurchaseOrderQueries>(user).GetAsync(orderId, Cancellation)).UpdatedAt;

    private static Task<PurchaseOrderDetail> OrderAsync(World w, int id) => UseCase<IPurchaseOrderQueries>(w.Buyer).GetAsync(id, Cancellation);

    private static async Task<PurchaseOrderDetail> PlacedAsync(World w, PurchaseOrderLineDetail? line = null, int? supplier = null)
    {
        var id = await UseCase<IPurchaseOrderEditor>(w.Buyer).SaveAsync(new PurchaseOrderSaveRequest(
            new(0, null, PurchaseOrderStatus.Placed, Today, supplier ?? w.Mills, null, null, null, 0, null, null,
                [line ?? new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)]),
            null), Cancellation);
        return await OrderAsync(w, id);
    }

    private sealed record World(ServiceProvider Buyer, int Kg, int Sack, int Flour, int Mills, int Chiller);

    private async Task<World> WorldAsync()
    {
        var buyerUser = await SeedUserAsync("buyer", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true),
            Right(AccessArea.Receiving, edit: true), Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.Reports), Right(AccessArea.StockControl),
        ]);
        var buyer = UseCasesAs(buyerUser);
        await UseCase<IUnitOfMeasureEditor>(buyer).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        await UseCase<ILocationEditor>(buyer).SaveAsync(new([new LocationDetail(0, "Chiller", true, ["B2"])], [], []), Cancellation);
        var chiller = (await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation)).Locations.Single(l => l.Name == "Chiller").Id;
        var mills = await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, sack, 25m, null, null, 50m, 100m, mills, null, null, string.Empty, false, null, null, true, null, null,
            [new CatalogEntry(mills, null, null, null, 1250m, null)]), null), Cancellation);
        return new World(buyer, kg, sack, flour, mills, chiller);
    }
}
