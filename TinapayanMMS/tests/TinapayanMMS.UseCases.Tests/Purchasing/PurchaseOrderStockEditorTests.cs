using System.Globalization;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockReturns;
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
            placed.Id, [.. came.Received, .. Sacks(w, line, 1m)], partly.UpdatedAt), Cancellation);
        var both = await stock.GetAsync(placed.Id, Cancellation);

        (partly.Status, partly.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.PartlyReceived, 50m));
        came.Received.Single().Should().Match<ReceivedLineDetail>(l => l.Quantity == 2m && l.UnitPrice == 1125m, "a sack at 1,250 less 10%");
        both.Received.Select(l => l.Quantity).Should().Equal(2m, 1m);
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
        (order.Status, order.Lines.Single().ReceivedStandardQuantity).Should().Be((PurchaseOrderStatus.Placed, 0m), "nothing came after all, so it is on order again");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(0m);
        (await stock.GetAsync(placed.Id, Cancellation)).Received.Should().BeEmpty();
        await using var db = CreateDbContext();
        (await db.StockMovements.AsNoTracking().OrderBy(m => m.Id).Select(m => new { m.Quantity, Out = m.FromLocationId != null, m.Remarks }).ToListAsync(Cancellation))
            .Should().BeEquivalentTo(
                [
                    new { Quantity = 50m, Out = false, Remarks = (string?)null },
                    new { Quantity = 25m, Out = false, Remarks = (string?)null },
                    new { Quantity = 50m, Out = true, Remarks = (string?)"What was received was corrected" },
                    new { Quantity = 25m, Out = true, Remarks = (string?)"What was received was corrected" },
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
        where.Total.Should().Be(50m, "it is all still in, in another place");
        where.Places.Should().ContainSingle(p => p.Quantity != 0m).Which.Should().Match<StockPlaceLine>(p => p.Place == "Chiller/B2" && p.Quantity == 50m);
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

        await takeItBack.Should().ThrowAsync<BusinessRuleException>().WithMessage("Only 25 kg of Flour is at Warehouse, short of the 50 kg it would take.");
        (await stock.GetAsync(placed.Id, Cancellation)).Received.Single().Id.Should().Be(saved.Id, "the row stays, nothing written");
        (await OrderAsync(w, placed.Id)).Lines.Single().ReceivedStandardQuantity.Should().Be(50m);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(25m);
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
        var second = Sacks(w, line, 1m).Single() with { ReceivedOn = Today.AddDays(2), Reference = "DR-9" };

        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, [first, second], placed.UpdatedAt), Cancellation);

        (await stock.GetAsync(placed.Id, Cancellation)).Received.Select(l => (l.ReceivedOn, l.Reference))
            .Should().Equal((Today, (string?)"DR-7"), (Today.AddDays(2), (string?)"DR-9"));
    }

    [Test]
    public async Task Goods_arent_received_on_a_day_still_to_come()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var sack = Sacks(w, placed.Lines.Single().Id, 1m)[0];
        // Two days on, not one: a test that runs over midnight has the same answer.
        var ahead = DateOnly.FromDateTime(DateTime.Now).AddDays(2);

        var mistyped = () => ReceiveAsync(w, placed.Id, [sack, sack with { ReceivedOn = ahead }]);

        await mistyped.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage($"Line 2: Flour cannot have been received on {ahead.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)}: today is *.");
        (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(placed.Id, Cancellation)).Received.Should().BeEmpty("nothing of the save went in");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(0m);

        await ReceiveAsync(w, placed.Id, [sack with { ReceivedOn = DateOnly.FromDateTime(DateTime.Now) }]);

        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(25m);
    }

    [Test]
    public async Task A_row_saved_on_a_day_still_to_come_while_the_servers_clock_was_ahead_holds_nothing_and_is_put_right()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var sack = Sacks(w, placed.Lines.Single().Id, 1m)[0];
        await ReceiveAsync(w, placed.Id, [sack]);
        await using var db = CreateDbContext();
        await db.Set<ReceivedLine>().ExecuteUpdateAsync(set => set.SetProperty(l => l.ReceivedOn, DateOnly.FromDateTime(DateTime.Now).AddDays(20)), Cancellation);
        var came = (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(placed.Id, Cancellation)).Received.Single();

        await ReceiveAsync(w, placed.Id, [came, sack]);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(50m);

        await ReceiveAsync(w, placed.Id, [came with { ReceivedOn = Today }, sack]);
        (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(placed.Id, Cancellation)).Received.Should().OnlyContain(l => l.ReceivedOn == Today);
    }

    [Test]
    public async Task A_row_whose_goods_are_on_a_return_isnt_taken_off()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var placed = await PlacedAsync(w);
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);
        await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, Sacks(w, placed.Lines.Single().Id, 3m), placed.UpdatedAt), Cancellation);
        var came = (await stock.GetAsync(placed.Id, Cancellation)).Received.Single();
        await ReturnToMillsAsync(buyer, w, came.Id, 25m);

        var onlyTheRow = async () => await stock.SaveAsync(new PurchaseOrderStockRequest(placed.Id, [], await SavedAtAsync(buyer, placed.Id)), Cancellation);

        await onlyTheRow.Should().ThrowAsync<BusinessRuleException>().WithMessage("What was received on line 1 is on RTN-2026-0001: remove it there first.");
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(50m, "nothing of the save went in");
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
    public async Task A_completed_orders_Receive_tab_waits_for_a_reopening()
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
            placed.Id, [.. came.Received, .. Sacks(w, line, 1m)], await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await more.Should().ThrowAsync<BusinessRuleException>().WithMessage("PO-2026-0001 is completed: reopen it for goods to come in on it again.");
        var asItIs = async () => await stock.SaveAsync(
            new PurchaseOrderStockRequest(placed.Id, came.Received, await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await asItIs.Should().NotThrowAsync("a save that changes nothing of the tabs is let through");
        await ReturnToMillsAsync(buyer, w, came.Received.Single().Id, 5m);

        await UseCase<IPurchaseOrderEditor>(buyer).ReopenAsync(new PurchaseOrderStep(placed.Id, await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [.. came.Received, .. Sacks(w, line, 1m)], await SavedAtAsync(buyer, placed.Id)), Cancellation);

        (await stock.GetAsync(placed.Id, Cancellation)).Received.Count.Should().Be(2);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(95m, "four sacks came in and 5 kg went back");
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
            .And.NotContain(c => c.Area == ChangeArea.Returns, "no return changed");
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
        await ReturnToMillsAsync(buyer, w, came.Received.Single().Id, 50m);

        var under = async () => await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [came.Received.Single() with { Quantity = 1m }], await SavedAtAsync(buyer, placed.Id)), Cancellation);
        await under.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage("Line 1 cannot come down to less than was returned of it on RTN-2026-0001: lower the return first.");

        // Lowered to what's left of it, with the return as it stands, it's let through.
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [came.Received.Single() with { Quantity = 2m }], await SavedAtAsync(buyer, placed.Id)), Cancellation);

        var after = await stock.GetAsync(placed.Id, Cancellation);
        after.Received.Single().Quantity.Should().Be(2m);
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
            early.Id, [.. Sacks(w, early.Lines.Single().Id, 1m).Select(l => l with { ReceivedOn = Today.AddDays(-9) })], early.UpdatedAt), Cancellation);
        var late = await PlacedAsync(w, supplier: bakers);
        await stock.SaveAsync(new PurchaseOrderStockRequest(late.Id, Sacks(w, late.Lines.Single().Id, 1m), late.UpdatedAt), Cancellation);

        // The earlier order's delivery is raised afterwards: the latest delivery is still the later order's, and the
        // item's last supplier is that order's, whatever the goods that moved in this save.
        var came = await stock.GetAsync(early.Id, Cancellation);
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            early.Id, [came.Received.Single() with { Quantity = 2m }], await SavedAtAsync(buyer, early.Id)), Cancellation);

        await using var db = CreateDbContext();
        (await db.Items.AsNoTracking().SingleAsync(i => i.Id == w.Flour, Cancellation)).LastSupplierId.Should().Be(bakers);
    }

    [Test]
    public async Task A_non_stocked_item_comes_in_on_the_order_with_no_stock_and_its_line_stays_so_when_the_item_is_stocked_after()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await TypeAsync(w, InventoryType.NonStocked);
        var placed = await PlacedAsync(w);
        var line = placed.Lines.Single().Id;
        var stock = UseCase<IPurchaseOrderStockEditor>(buyer);

        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [.. Sacks(w, line, 2m).Select(l => l with { Sublocation = "B2" })], placed.UpdatedAt), Cancellation);
        var came = await stock.GetAsync(placed.Id, Cancellation);

        came.Received.Single().Should().Match<ReceivedLineDetail>(l => !l.BringsStock && l.Sublocation == "" && l.UnitPrice == 1250m);
        (await UseCase<IStockReturnQueries>(buyer).SourcesAsync(ReturnDirection.ToSupplier, w.Mills, Cancellation))
            .Should().BeEmpty("nothing of it is in stock to send back");
        (await OrderAsync(w, placed.Id)).Should().Match<PurchaseOrderDetail>(o => o.Status == PurchaseOrderStatus.PartlyReceived && o.Lines.Single().ReceivedStandardQuantity == 50m);
        await using (var db = CreateDbContext())
        {
            (await db.StockMovements.AsNoTracking().CountAsync(Cancellation)).Should().Be(0);
            (await db.Items.AsNoTracking().SingleAsync(i => i.Id == w.Flour, Cancellation)).LastSupplierId.Should().Be(w.Mills, "it still came from the order's supplier");
        }

        // Stocked from now on: the line saved before still brought nothing in, and a new one brings its stock in.
        await TypeAsync(w, InventoryType.Stocked);
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            placed.Id, [came.Received.Single() with { Quantity = 3m }, .. Sacks(w, line, 1m)], await SavedAtAsync(buyer, placed.Id)), Cancellation);

        (await stock.GetAsync(placed.Id, Cancellation)).Received.Select(l => l.BringsStock).Should().Equal(false, true);
        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(25m);
        (await OrderAsync(w, placed.Id)).Lines.Single().ReceivedStandardQuantity.Should().Be(100m);
    }

    // The flour made stocked or non-stocked on Items.
    private static async Task TypeAsync(World w, InventoryType type)
    {
        var item = await UseCase<IItemQueries>(w.Buyer).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(w.Buyer).SaveAsync(new ItemSaveRequest(item with { InventoryType = type }, item.UpdatedAt), Cancellation);
    }

    [Test]
    public async Task What_came_prices_its_item_at_what_is_paid_with_any_VAT_in_it_on_the_day_it_came()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        foreach (var (vat, price, paid) in new[] { (VatType.Exclusive, 1300m, 1456m), (VatType.Inclusive, 1500m, 1500m), (VatType.NoVat, 1350m, 1350m) })
        {
            var order = await PlacedAsync(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, price, Discount: 10m, IsDiscountPercent: true), vat: vat);
            await ReceiveAsync(w, order.Id, Sacks(w, order.Lines.Single().Id, 1m));

            (await PriceAsync(w, w.Mills)).Should().Be((paid, Today), $"{vat}, a part of it come, before discount");
        }
    }

    [Test]
    public async Task An_item_given_free_joins_its_supplier_with_no_price_and_leaves_the_one_there()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var other = await OtherSupplierAsync(buyer);
        var priced = await PlacedAsync(w);
        await ReceiveAsync(w, priced.Id, Sacks(w, priced.Lines.Single().Id, 1m));
        foreach (var supplier in new[] { w.Mills, other })
        {
            var free = await PlacedAsync(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 1m, 1500m, Discount: 100m, IsDiscountPercent: true), supplier);
            await ReceiveAsync(w, free.Id, Sacks(w, free.Lines.Single().Id, 1m));
        }

        (await PriceAsync(w, w.Mills)).Should().Be((1250m, Today));
        (await PriceAsync(w, other)).Should().Be((null, null));
    }

    [Test]
    public async Task A_price_follows_the_latest_delivery_and_goes_back_as_one_is_taken_off()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var newer = await PlacedAsync(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1400m));
        await ReceiveAsync(w, newer.Id, Sacks(w, newer.Lines.Single().Id, 1m));
        var older = await PlacedAsync(w, new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1200m));
        await ReceiveAsync(w, older.Id, [Sacks(w, older.Lines.Single().Id, 1m)[0] with { ReceivedOn = Today.AddDays(1) }]);
        (await PriceAsync(w, w.Mills)).Should().Be((1200m, Today.AddDays(1)));

        var came = (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(older.Id, Cancellation)).Received.Single();
        await ReceiveAsync(w, older.Id, [came with { ReceivedOn = Today }]);
        (await PriceAsync(w, w.Mills)).Should().Be((1200m, Today), "the last typed of a day's");
        await ReceiveAsync(w, older.Id, []);
        (await PriceAsync(w, w.Mills)).Should().Be((1400m, Today));

        await ReceiveAsync(w, newer.Id, []);
        (await UseCase<IItemQueries>(buyer).GetAsync(w.Flour, Cancellation)).Suppliers.Should().BeEmpty("nothing of it came from them after all");
    }

    [Test]
    public async Task Correcting_an_order_goods_came_on_corrects_the_price_even_once_its_completed()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var other = await OtherSupplierAsync(buyer);
        var editor = UseCase<IPurchaseOrderEditor>(buyer);
        var order = await PlacedAsync(w, vat: VatType.Exclusive);
        await UseCase<IPurchaseOrderStockEditor>(buyer).SaveAsync(
            new PurchaseOrderStockRequest(order.Id, Sacks(w, order.Lines.Single().Id, 4m), order.UpdatedAt, Completes: true), Cancellation);
        async Task CorrectAsync(Func<PurchaseOrderDetail, PurchaseOrderDetail> change)
        {
            var opened = await OrderAsync(w, order.Id);
            await editor.SaveAsync(new PurchaseOrderSaveRequest(change(opened), opened.UpdatedAt), Cancellation);
        }

        await CorrectAsync(o => o with { Lines = [o.Lines.Single() with { UnitPrice = 1300m }] });
        (await PriceAsync(w, w.Mills)).Should().Be((1456m, Today));
        await CorrectAsync(o => o with { VatType = VatType.Inclusive });
        (await PriceAsync(w, w.Mills)).Should().Be((1300m, Today), "the VAT was in it");
        await CorrectAsync(o => o with { SupplierId = other });

        (await UseCase<IItemQueries>(buyer).GetAsync(w.Flour, Cancellation)).Suppliers.Should().Equal([new CatalogEntry(other, 1300m)], "it never came from the first");
    }

    [Test]
    public async Task An_imported_price_gives_way_to_a_later_delivery_and_comes_back_as_its_taken_off()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        await ImportedAsync(1500m, Today);
        var order = await PlacedAsync(w);

        await ReceiveAsync(w, order.Id, [Sacks(w, order.Lines.Single().Id, 1m)[0] with { ReceivedOn = Today.AddDays(-3) }]);
        (await PriceAsync(w, w.Mills)).Should().Be((1500m, Today), "it came before the list did");
        var came = (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(order.Id, Cancellation)).Received.Single();
        await ReceiveAsync(w, order.Id, [came with { ReceivedOn = Today }]);
        (await PriceAsync(w, w.Mills)).Should().Be((1250m, Today));
        await ReceiveAsync(w, order.Id, []);
        (await PriceAsync(w, w.Mills)).Should().Be((1500m, Today));
    }

    [Test]
    [Arguments("Supplier,Item,Last Price\r\nMills Co,Flour,1250\r\n", 1250)]
    [Arguments("Supplier,Item\r\nMills Co,Flour\r\n", 1000)]
    public async Task An_import_of_the_price_there_is_keeps_it_as_its_delivery_is_taken_off(string file, int kept)
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await ImportedAsync(1000m, Today.AddDays(-30));
        var order = await PlacedAsync(w);
        await ReceiveAsync(w, order.Id, Sacks(w, order.Lines.Single().Id, 1m));

        (await UseCase<IDataTransfer>(admin).ImportAsync(new(DataKind.Catalog, file), Cancellation)).Problems.Should().BeEmpty();
        (await PriceAsync(w, w.Mills)).Should().Be((1250m, Today));
        foreach (var price in new[] { 1400m, 1250m })
        {
            var opened = await OrderAsync(w, order.Id);
            await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
                new PurchaseOrderSaveRequest(opened with { Lines = [opened.Lines.Single() with { UnitPrice = price }] }, opened.UpdatedAt), Cancellation);
            (await PriceAsync(w, w.Mills)).Should().Be((price, Today), "the delivery put right still says it");
        }

        await ReceiveAsync(w, order.Id, []);

        (await PriceAsync(w, w.Mills)).Item1.Should().Be(kept);
    }

    [Test]
    public async Task An_import_stays_over_the_days_earlier_delivery_as_an_older_order_is_corrected_and_gives_way_to_a_later_one()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await ImportPriceAsync(admin, 1000m);
        var importDay = (await PriceAsync(w, w.Mills)).Item2!.Value;
        var older = await PlacedAsync(w);
        var order = await PlacedAsync(w);
        async Task ComesAsync(PurchaseOrderDetail of, DateOnly on) => await ReceiveAsync(
            w, of.Id, [.. (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(of.Id, Cancellation)).Received, Sacks(w, of.Lines.Single().Id, 1m)[0] with { ReceivedOn = on }]);
        async Task CorrectAsync(decimal price)
        {
            var opened = await OrderAsync(w, older.Id);
            await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
                new PurchaseOrderSaveRequest(opened with { Lines = [opened.Lines.Single() with { UnitPrice = price }] }, opened.UpdatedAt), Cancellation);
        }

        await ComesAsync(older, importDay.AddDays(-1));
        await ComesAsync(order, importDay);
        (await PriceAsync(w, w.Mills)).Should().Be((1250m, importDay), "it came after the first import, on its day");
        await ImportPriceAsync(admin, 1300m);
        await CorrectAsync(1100m);
        (await PriceAsync(w, w.Mills)).Should().Be((1300m, importDay), "the import came after the day's delivery");

        await ComesAsync(order, importDay);
        (await PriceAsync(w, w.Mills)).Should().Be((1250m, importDay), "this one came after the import");
    }

    [Test]
    public async Task A_delivery_moved_to_an_earlier_day_still_says_the_price_its_import_repeated()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await ImportedAsync(1000m, Today.AddDays(-30));
        var order = await PlacedAsync(w);
        await ReceiveAsync(w, order.Id, Sacks(w, order.Lines.Single().Id, 1m));
        await ImportPriceAsync(admin, 1250m);

        var came = (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(order.Id, Cancellation)).Received.Single();
        await ReceiveAsync(w, order.Id, [came with { ReceivedOn = Today.AddDays(-2) }]);
        var opened = await OrderAsync(w, order.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(opened with { Lines = [opened.Lines.Single() with { UnitPrice = 1300m }] }, opened.UpdatedAt), Cancellation);

        (await PriceAsync(w, w.Mills)).Should().Be((1300m, Today.AddDays(-2)));
        await ReceiveAsync(w, order.Id, []);
        (await PriceAsync(w, w.Mills)).Item1.Should().Be(1250m, "the import is what is left");
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task An_import_repeating_a_delivery_stays_over_an_older_one_as_its_taken_off_or_was_free(bool free)
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await ImportPriceAsync(admin, 1000m);
        var importDay = (await PriceAsync(w, w.Mills)).Item2!.Value;
        var (older, order) = (await PlacedAsync(w), await PlacedAsync(w));
        var opened = await OrderAsync(w, older.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(opened with { Lines = [opened.Lines.Single() with { UnitPrice = 1100m }] }, opened.UpdatedAt), Cancellation);
        await ReceiveAsync(w, older.Id, [Sacks(w, older.Lines.Single().Id, 1m)[0] with { ReceivedOn = importDay }]);
        await ReceiveAsync(w, order.Id, [Sacks(w, order.Lines.Single().Id, 1m)[0] with { ReceivedOn = importDay }]);
        await ImportPriceAsync(admin, 1250m);

        if (free)
        {
            var given = await OrderAsync(w, order.Id);
            await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
                new PurchaseOrderSaveRequest(given with { Lines = [given.Lines.Single() with { UnitPrice = 0m }] }, given.UpdatedAt), Cancellation);
        }
        else
        {
            await ReceiveAsync(w, order.Id, []);
        }

        (await PriceAsync(w, w.Mills)).Should().Be((1250m, importDay));
    }

    [Test]
    public async Task An_import_repeating_a_delivery_gives_way_to_one_that_came_since_though_typed_in_after()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await ImportPriceAsync(admin, 1000m);
        var importDay = (await PriceAsync(w, w.Mills)).Item2!.Value;
        await ImportedAsync(1000m, importDay.AddDays(-30));
        var (first, second) = (await PlacedAsync(w), await PlacedAsync(w));
        await ReceiveAsync(w, first.Id, [Sacks(w, first.Lines.Single().Id, 1m)[0] with { ReceivedOn = importDay.AddDays(-2) }]);
        await ImportPriceAsync(admin, 1250m);
        var opened = await OrderAsync(w, second.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(opened with { Lines = [opened.Lines.Single() with { UnitPrice = 1300m }] }, opened.UpdatedAt), Cancellation);

        await ReceiveAsync(w, second.Id, [Sacks(w, second.Lines.Single().Id, 1m)[0] with { ReceivedOn = importDay.AddDays(-1) }]);

        (await PriceAsync(w, w.Mills)).Should().Be((1300m, importDay.AddDays(-1)));

        // The one repeated moved back, and the other to between where it was and is.
        foreach (var (id, back) in new[] { (first.Id, 5), (second.Id, 3) })
        {
            var came = (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(id, Cancellation)).Received.Single();
            await ReceiveAsync(w, id, [came with { ReceivedOn = importDay.AddDays(-back) }]);
        }

        (await PriceAsync(w, w.Mills)).Should().Be((1300m, importDay.AddDays(-3)), "it is still the last that came");
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task A_delivery_at_the_imported_price_taken_off_gives_the_day_back_too(bool isDayKnown)
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        DateOnly? on = isDayKnown ? Today.AddDays(-30) : null;
        await ImportedAsync(1250m, on);
        var order = await PlacedAsync(w);
        await ReceiveAsync(w, order.Id, Sacks(w, order.Lines.Single().Id, 1m));
        (await PriceAsync(w, w.Mills)).Should().Be((1250m, Today));

        await ReceiveAsync(w, order.Id, []);

        (await PriceAsync(w, w.Mills)).Should().Be((1250m, on));
    }

    [Test]
    public async Task An_import_repeating_a_delivery_moved_and_then_taken_off_is_of_its_own_day()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await ImportPriceAsync(admin, 1000m);
        var importDay = (await PriceAsync(w, w.Mills)).Item2!.Value;
        var order = await PlacedAsync(w);
        await ReceiveAsync(w, order.Id, Sacks(w, order.Lines.Single().Id, 1m));
        await ImportedAsync(null, null);
        var came = (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(order.Id, Cancellation)).Received.Single();
        await ReceiveAsync(w, order.Id, [came with { ReceivedOn = Today.AddDays(-1) }]);
        await ImportPriceAsync(admin, 1250m);
        await ReceiveAsync(w, order.Id, [came with { ReceivedOn = Today.AddDays(-4) }]);
        (await PriceAsync(w, w.Mills)).Should().Be((1250m, Today.AddDays(-4)));

        await ReceiveAsync(w, order.Id, []);

        (await PriceAsync(w, w.Mills)).Should().Be((1250m, importDay));
    }

    [Test]
    public async Task A_price_an_import_cleared_stays_cleared_as_an_older_order_is_corrected_until_a_later_delivery()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await ImportPriceAsync(admin, 1000m);
        var importDay = (await PriceAsync(w, w.Mills)).Item2!.Value;
        var (older, order) = (await PlacedAsync(w), await PlacedAsync(w));
        await ReceiveAsync(w, older.Id, [Sacks(w, older.Lines.Single().Id, 1m)[0] with { ReceivedOn = importDay }]);
        await ImportPriceAsync(admin, null);
        (await PriceAsync(w, w.Mills)).Should().Be((null, null));

        var opened = await OrderAsync(w, older.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(opened with { Lines = [opened.Lines.Single() with { UnitPrice = 1100m }] }, opened.UpdatedAt), Cancellation);
        (await PriceAsync(w, w.Mills)).Should().Be((null, null), "the import cleared it since");

        await ReceiveAsync(w, order.Id, [Sacks(w, order.Lines.Single().Id, 1m)[0] with { ReceivedOn = importDay }]);
        (await PriceAsync(w, w.Mills)).Should().Be((1250m, importDay), "it came after");
    }

    [Test]
    public async Task A_file_with_no_price_column_leaves_a_cleared_price_as_of_when_it_was_cleared()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await ImportPriceAsync(admin, 1000m);
        await ImportPriceAsync(admin, null);
        await using var db = CreateDbContext();
        await db.Set<SupplierItem>().ExecuteUpdateAsync(set => set.SetProperty(s => s.ImportedOn, Today.AddDays(-10)), Cancellation);

        (await UseCase<IDataTransfer>(admin).ImportAsync(new(DataKind.Catalog, "Supplier,Item\r\nMills Co,Flour\r\n"), Cancellation)).Problems.Should().BeEmpty();
        var order = await PlacedAsync(w);
        await ReceiveAsync(w, order.Id, [Sacks(w, order.Lines.Single().Id, 1m)[0] with { ReceivedOn = Today.AddDays(-5) }]);

        (await PriceAsync(w, w.Mills)).Should().Be((1250m, Today.AddDays(-5)));
    }

    [Test]
    public async Task A_price_imported_again_after_deliveries_said_another_is_of_the_later_import()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await ImportPriceAsync(admin, 1000m);
        var importDay = (await PriceAsync(w, w.Mills)).Item2!.Value;
        await ImportedAsync(1250m, Today.AddDays(-30));
        var (first, second) = (await PlacedAsync(w), await PlacedAsync(w));
        var opened = await OrderAsync(w, first.Id);
        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(opened with { Lines = [opened.Lines.Single() with { UnitPrice = 1300m }] }, opened.UpdatedAt), Cancellation);
        await ReceiveAsync(w, first.Id, [Sacks(w, first.Lines.Single().Id, 1m)[0] with { ReceivedOn = Today.AddDays(-20) }]);
        await ReceiveAsync(w, second.Id, [Sacks(w, second.Lines.Single().Id, 1m)[0] with { ReceivedOn = Today.AddDays(-10) }]);
        await ImportPriceAsync(admin, 1250m);
        await using var db = CreateDbContext();
        (await db.Set<SupplierItem>().Select(s => s.ImportedPricedOn).SingleAsync(Cancellation)).Should().Be(importDay);
        await db.Set<SupplierItem>().ExecuteUpdateAsync(set => set.SetProperty(s => s.ImportedPricedOn, Today.AddDays(-3)), Cancellation);
        await ImportPriceAsync(admin, 1250m);

        await ReceiveAsync(w, second.Id, []);

        // The import repeated the delivery taken off, as of its day, after the one at 1,300; the same file again changed nothing.
        (await PriceAsync(w, w.Mills)).Should().Be((1250m, Today.AddDays(-3)));
    }

    [Test]
    public async Task A_supplier_only_listed_with_no_price_takes_that_of_a_delivery_from_before()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await ImportedAsync(null, null);
        await ImportPriceAsync(admin, null);
        var order = await PlacedAsync(w);

        await ReceiveAsync(w, order.Id, [Sacks(w, order.Lines.Single().Id, 1m)[0] with { ReceivedOn = Today.AddDays(-20) }]);

        (await PriceAsync(w, w.Mills)).Should().Be((1250m, Today.AddDays(-20)));
        await ReceiveAsync(w, order.Id, []);
        (await PriceAsync(w, w.Mills)).Should().Be((null, null), "still listed");
    }

    [Test]
    public async Task A_price_imported_again_unchanged_is_as_of_the_later_import()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await ImportedAsync(1000m, Today.AddDays(-30));
        await ImportPriceAsync(admin, 1000m);
        await using var db = CreateDbContext();
        var importDay = (await db.Set<SupplierItem>().Select(s => s.ImportedOn).SingleAsync(Cancellation))!.Value;
        var order = await PlacedAsync(w);

        await ReceiveAsync(w, order.Id, [Sacks(w, order.Lines.Single().Id, 1m)[0] with { ReceivedOn = importDay.AddDays(-1) }]);

        importDay.Should().BeAfter(Today.AddDays(-30));
        (await PriceAsync(w, w.Mills)).Should().Be((1000m, Today.AddDays(-30)), "the delivery typed in later came before it, and it has been the price since");
    }

    private static async Task ImportPriceAsync(ServiceProvider admin, decimal? price) =>
        (await UseCase<IDataTransfer>(admin).ImportAsync(new(DataKind.Catalog, $"Supplier,Item,Last Price\r\nMills Co,Flour,{price:0}\r\n"), Cancellation))
            .Problems.Should().BeEmpty();

    [Test]
    public async Task An_import_waits_for_a_save_of_its_item_and_prices_the_unit_it_was_given()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await using var db = CreateDbContext();
        await using var saving = await db.Database.BeginTransactionAsync(Cancellation);
        await db.Items.Where(i => i.Id == w.Flour).ExecuteUpdateAsync(
            set => set.SetProperty(i => i.PurchasingUnitId, (int?)null).SetProperty(i => i.PurchasingFactor, (decimal?)null), Cancellation);

        var import = Task.Run(() => UseCase<IDataTransfer>(admin).ImportAsync(
            new(DataKind.Catalog, "Supplier,Item,Pack Factor,Last Price\r\nMills Co,Flour,25,1400\r\n"), Cancellation));
        (await Task.WhenAny(import, Task.Delay(1000, Cancellation))).Should().NotBeSameAs(import, "the item is being saved");
        await saving.CommitAsync(Cancellation);

        (await import).Problems.Should().BeEmpty();
        (await PriceAsync(w, w.Mills)).Item1.Should().Be(56m, "it is purchased by the kilo now");
    }

    [Test]
    public async Task A_price_corrected_away_goes()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var order = await PlacedAsync(w);
        await ReceiveAsync(w, order.Id, Sacks(w, order.Lines.Single().Id, 1m));
        var opened = await OrderAsync(w, order.Id);

        await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(
            new PurchaseOrderSaveRequest(opened with { Lines = [opened.Lines.Single() with { Discount = 100m, IsDiscountPercent = true }] }, opened.UpdatedAt), Cancellation);

        (await PriceAsync(w, w.Mills)).Should().Be((null, null), "it was free after all");
    }

    [Test]
    public async Task Deliveries_saved_at_once_that_price_each_others_items_wait_and_are_all_saved()
    {
        var w = await WorldAsync();
        using var buyer = w.Buyer;
        var sugar = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "Sugar", null, null, w.Kg, w.Sack, 50m, null, null, null, null, null, null, null, string.Empty, null, true, null, null, []), null), Cancellation);
        List<(int Order, List<ReceivedLineDetail> Then)> saves = [];
        foreach (var (posted, dated) in new[] { (w.Flour, sugar), (sugar, w.Flour), (w.Flour, sugar), (sugar, w.Flour) })
        {
            var id = await UseCase<IPurchaseOrderEditor>(buyer).SaveAsync(new PurchaseOrderSaveRequest(new(
                0, null, PurchaseOrderStatus.Placed, Today, w.Mills, null, null, null, 0, null, null,
                [new PurchaseOrderLineDetail(0, posted, w.Sack, 9m, 100m), new PurchaseOrderLineDetail(0, dated, w.Sack, 9m, 100m)]), null), Cancellation);
            var lines = (await OrderAsync(w, id)).Lines;
            ReceivedLineDetail Of(int item) => Came(item, w.Sack, 1m) with { PurchaseOrderLineId = lines.Single(l => l.ItemId == item).Id, ReceivedOn = Today };
            await ReceiveAsync(w, id, [Of(dated)]);
            var came = (await UseCase<IPurchaseOrderStockEditor>(buyer).GetAsync(id, Cancellation)).Received.Single();
            saves.Add((id, [came with { ReceivedOn = Today.AddDays(1) }, Of(posted)]));
        }

        await Task.WhenAll(saves.Select(s => Task.Run(() => ReceiveAsync(w, s.Order, [.. s.Then]))));

        (await UseCase<IStockQueries>(buyer).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(100m, "four sacks");
    }

    private async Task ImportedAsync(decimal? price, DateOnly? on)
    {
        await using var db = CreateDbContext();
        await db.Set<SupplierItem>().ExecuteUpdateAsync(set => set
            .SetProperty(s => s.LastPrice, price).SetProperty(s => s.PricedOn, on).SetProperty(s => s.ImportedPrice, price)
            .SetProperty(s => s.ImportedOn, on).SetProperty(s => s.ImportedPricedOn, on), Cancellation);
    }

    private static async Task ReceiveAsync(World w, int orderId, ReceivedLineDetail[] lines) =>
        await UseCase<IPurchaseOrderStockEditor>(w.Buyer).SaveAsync(new PurchaseOrderStockRequest(orderId, lines, await SavedAtAsync(w.Buyer, orderId)), Cancellation);

    private static async Task<(decimal?, DateOnly?)> PriceAsync(World w, int supplier) =>
        (await UseCase<IItemQueries>(w.Buyer).GetCatalogAsync(supplier, Cancellation)).Where(p => p.ItemId == w.Flour).Select(p => (p.LastPrice, p.PricedOn)).Single();

    private static Task<int> OtherSupplierAsync(ServiceProvider user) => UseCase<ISupplierEditor>(user).SaveAsync(
        new SupplierSaveRequest(new(0, "Other Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);

    private static ReceivedLineDetail[] Sacks(World w, int orderLine, decimal sacks) =>
        [Came(w.Flour, w.Sack, sacks) with { PurchaseOrderLineId = orderLine, ReceivedOn = Today }];

    // A return to the supplier (docs/adr/0050) of what came on a received line, from the Warehouse, as Return moves it.
    private static Task<int> ReturnToMillsAsync(ServiceProvider user, World w, int receivedLineId, decimal quantity) =>
        UseCase<IStockReturnEditor>(user).ReturnAsync(new StockReturnSaveRequest(new StockReturnDetail(
            0, string.Empty, ReturnDirection.ToSupplier, ReturnStatus.Draft, Today, w.Mills, null, null, null, 0, null, null,
            [new StockReturnLineDetail(0, receivedLineId, null, quantity, Location.WarehouseId, string.Empty, Today, "Wet sacks")]), null), Cancellation);

    private static async Task<DateTime?> SavedAtAsync(ServiceProvider user, int orderId) =>
        (await UseCase<IPurchaseOrderQueries>(user).GetAsync(orderId, Cancellation)).UpdatedAt;

    private static Task<PurchaseOrderDetail> OrderAsync(World w, int id) => UseCase<IPurchaseOrderQueries>(w.Buyer).GetAsync(id, Cancellation);

    private static async Task<PurchaseOrderDetail> PlacedAsync(World w, PurchaseOrderLineDetail? line = null, int? supplier = null, VatType vat = VatType.NoVat)
    {
        var id = await UseCase<IPurchaseOrderEditor>(w.Buyer).SaveAsync(new PurchaseOrderSaveRequest(
            new(0, null, PurchaseOrderStatus.Placed, Today, supplier ?? w.Mills, null, null, null, 0, null, null,
                [line ?? new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 4m, 1250m)])
            {
                VatType = vat, TaxingSchemeId = vat == VatType.NoVat ? null : TaxingScheme.VatId,
            },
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
            Right(AccessArea.Returns, edit: true),
        ]);
        var buyer = UseCasesAs(buyerUser);
        await UseCase<IUnitOfMeasureEditor>(buyer).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(buyer).GetAllAsync(Cancellation);
        var (kg, sack) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "sk").Id);
        await UseCase<ILocationEditor>(buyer).SaveAsync(new([new LocationDetail(0, "Chiller", true, ["B2"])], [], []), Cancellation);
        var chiller = (await UseCase<IPurchaseOrderQueries>(buyer).GetChoicesAsync(Cancellation)).Locations.Single(l => l.Name == "Chiller").Id;
        var mills = await UseCase<ISupplierEditor>(buyer).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(buyer).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, sack, 25m, null, null, 50m, 100m, mills, null, null, string.Empty, null, true, null, null, []), null), Cancellation);
        await SeedSupplierPriceAsync(flour, mills, 1250m);
        return new World(buyer, kg, sack, flour, mills, chiller);
    }
}
