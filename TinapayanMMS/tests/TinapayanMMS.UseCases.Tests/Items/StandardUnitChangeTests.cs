using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Items;

/// <summary>An item's standard unit changed with a conversion: its stock, its stock card and its forms' lines with it (docs/adr/0044).</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StandardUnitChangeTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    public async Task Kilograms_become_grams_everywhere_each_posted_line_keeps_what_was_typed_and_a_draft_s_takes_grams()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(keeper), w.Mills, Today, Receipt(w, (w.Sack, 2m), (w.Kg, 12.5m)));
        await DraftTransferAsync(w, 30m);
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);

        await UseCase<IItemEditor>(keeper).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = w.Gram, PurchasingFactor = 25_000m, ReorderPoint = 20_000m }, flour.UpdatedAt, new UnitConversionAnswer(w.Kg, 1000m)), Cancellation);

        var saved = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);
        (saved.StandardUnitId, saved.PurchasingFactor, saved.ReorderPoint).Should().Be((w.Gram, (decimal?)25_000m, (decimal?)20_000m));
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(62_500m);
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation)).Select(l => (l.In, l.Balance))
            .Should().Equal((50_000m, 50_000m), (12_500m, 62_500m));

        await using var db = CreateDbContext();
        (await db.ReceivedLines.AsNoTracking().OrderBy(l => l.SortOrder).Select(l => new { l.UnitId, l.Quantity, l.UomFactor, l.StandardQuantity }).ToListAsync(Cancellation))
            .Should().Equal(new { UnitId = w.Sack, Quantity = 2m, UomFactor = 25_000m, StandardQuantity = 50_000m }, new { UnitId = w.Kg, Quantity = 12.5m, UomFactor = 1000m, StandardQuantity = 12_500m });
        (await db.Set<PurchaseOrderLine>().AsNoTracking().OrderBy(l => l.SortOrder).Select(l => l.ReceivedStandardQuantity).ToListAsync(Cancellation))
            .Should().Equal(50_000m, 12_500m);
        (await db.Set<IssuedLine>().AsNoTracking().Select(l => new { l.UnitId, l.Quantity, l.UomFactor, l.StandardQuantity }).SingleAsync(Cancellation))
            .Should().Be(new { UnitId = w.Gram, Quantity = 30_000m, UomFactor = 1m, StandardQuantity = 30_000m }, "a draft takes the item's units as they are, and kg is none of them now");
        (await db.ItemUnitChanges.AsNoTracking().SingleAsync(Cancellation)).Should().Match<ItemUnitChange>(c =>
            c.ItemId == w.Flour && c.FromUnitId == w.Kg && c.ToUnitId == w.Gram && c.PerOld == 1000m);
        var levels = await db.StockLevels.AsNoTracking().SumAsync(l => l.Quantity, Cancellation);
        var logged = await db.StockMovements.AsNoTracking().SumAsync(m => m.Quantity, Cancellation);
        levels.Should().Be(logged, "every level and movement was multiplied alike");
        keeper.GetRequiredService<RecordedChanges>().Published.Should().Contain([(ChangeArea.Items, (long)w.Flour), (ChangeArea.Stock, 0L), (ChangeArea.MaterialTransfers, 0L)]);
    }

    [Test]
    public async Task An_answer_for_a_unit_it_s_no_longer_kept_in_is_refused()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(keeper), w.Mills, Today, Receipt(w, (w.Kg, 12.5m)));
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);

        var converting = () => UseCase<IItemEditor>(keeper).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = w.Tonne, PurchasingFactor = 0.025m }, flour.UpdatedAt, new UnitConversionAnswer(w.Gram, 0.000001m)), Cancellation);

        await converting.Should().ThrowAsync<BusinessRuleException>().WithMessage("Flour's standard unit was changed on another computer*");
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(12.5m);
    }

    [Test]
    public async Task An_order_s_line_in_the_old_unit_keeps_it_at_the_factor_it_was_converted_to()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var orders = UseCase<IPurchaseOrderEditor>(keeper);
        var id = await orders.SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, Today, w.Mills, null, null, null, 0, null, null, [new PurchaseOrderLineDetail(0, w.Flour, w.Kg, 12.5m, 52.75m)]), null), Cancellation);
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(keeper).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = w.Gram, PurchasingFactor = 25_000m }, flour.UpdatedAt, new UnitConversionAnswer(w.Kg, 1000m)), Cancellation);
        var order = await UseCase<IPurchaseOrderQueries>(keeper).GetAsync(id, Cancellation);

        await orders.SaveAsync(new PurchaseOrderSaveRequest(order with { Lines = [order.Lines.Single() with { Quantity = 13m }] }, order.UpdatedAt), Cancellation);

        (await UseCase<IPurchaseOrderQueries>(keeper).GetAsync(id, Cancellation)).Lines.Single().Should().Match<PurchaseOrderLineDetail>(l =>
            l.UnitId == w.Kg && l.Quantity == 13m && l.UnitPrice == 52.75m && l.UomFactor == 1000m && l.StandardQuantity == 13_000m);
    }

    [Test]
    public async Task An_open_order_s_line_in_a_unit_its_item_dropped_otherwise_is_refused_as_ever()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var orders = UseCase<IPurchaseOrderEditor>(keeper);
        var id = await orders.SaveAsync(new PurchaseOrderSaveRequest(new PurchaseOrderDetail(
            0, null, PurchaseOrderStatus.Placed, Today, w.Mills, null, null, null, 0, null, null, [new PurchaseOrderLineDetail(0, w.Flour, w.Sack, 2m, 1300m)]), null), Cancellation);
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(flour with { PurchasingUnitId = null, PurchasingFactor = null }, flour.UpdatedAt), Cancellation);
        var order = await UseCase<IPurchaseOrderQueries>(keeper).GetAsync(id, Cancellation);

        var saving = () => orders.SaveAsync(new PurchaseOrderSaveRequest(order with { Lines = [order.Lines.Single() with { Quantity = 3m }] }, order.UpdatedAt), Cancellation);

        await saving.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: Flour is not counted in that unit*", "sk was never its standard unit");
    }

    [Test]
    public async Task A_supplier_s_price_converted_keeps_the_day_it_was_priced_on()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var sugarId = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(Item("Sugar", w.Kg), null), Cancellation);
        await SeedSupplierPriceAsync(sugarId, w.Mills, 52.75m);
        var pricedOn = new DateOnly(2026, 6, 1);
        await using (var db = CreateDbContext())
        {
            await db.Set<SupplierItem>().ExecuteUpdateAsync(set => set.SetProperty(s => s.PricedOn, pricedOn), Cancellation);
        }

        var sugar = await UseCase<IItemQueries>(keeper).GetAsync(sugarId, Cancellation);
        await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(sugar with
        {
            StandardUnitId = w.Gram,
        }, sugar.UpdatedAt, new UnitConversionAnswer(w.Kg, 1000m)), Cancellation);

        await using var read = CreateDbContext();
        (await read.Set<SupplierItem>().AsNoTracking().OrderBy(s => s.SupplierId).Where(s => s.ItemId == sugarId).Select(s => new { s.LastPrice, s.PricedOn }).ToListAsync(Cancellation))
            .Should().Equal(new { LastPrice = (decimal?)0.0528m, PricedOn = (DateOnly?)pricedOn });
    }

    [Test]
    public async Task A_wastage_report_typed_in_the_old_unit_is_refused_and_typed_again_it_posts()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(keeper), w.Mills, Today, Receipt(w, (w.Kg, 12.5m)));
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(keeper).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = w.Gram, PurchasingFactor = 25_000m }, flour.UpdatedAt, new UnitConversionAnswer(w.Kg, 1000m)), Cancellation);
        StockAdjustmentSaveRequest Wasted(decimal quantity, int typedIn) => new(new StockAdjustmentDetail(
            0, AdjustmentKind.Wastage, null, AdjustmentStatus.Draft, Today, null, null, 0, null, null, null, null,
            [new StockAdjustmentLineDetail(w.Flour, Location.WarehouseId, string.Empty, 0m, -quantity, WastageReason.Spoiled, typedIn)]), null);

        var typedInKilograms = () => UseCase<IStockAdjustmentEditor>(keeper).PostAsync(Wasted(5m, w.Kg), Cancellation);

        await typedInKilograms.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: Flour's standard unit was changed while this was typed*");
        await UseCase<IStockAdjustmentEditor>(keeper).PostAsync(Wasted(5_000m, w.Gram), Cancellation);
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(7_500m);
    }

    [Test]
    public async Task A_form_open_before_the_change_is_refused_at_save()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var id = await DraftTransferAsync(w, 30m);
        var open = await UseCase<IMaterialTransferQueries>(keeper).GetAsync(id, Cancellation);
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(flour with { StandardUnitId = w.Gram, PurchasingFactor = 25_000m }, flour.UpdatedAt, new UnitConversionAnswer(w.Kg, 1000m)), Cancellation);

        var saving = () => UseCase<IMaterialTransferEditor>(keeper).SaveAsync(new MaterialTransferSaveRequest(open with { Remarks = "Rush" }, open.UpdatedAt), Cancellation);

        await saving.Should().ThrowAsync<BusinessRuleException>().WithMessage("*open * again without saving to see what was saved*");
    }

    [Test]
    public async Task A_figure_finer_than_four_decimals_refuses_the_change_and_nothing_is_written()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(keeper), w.Mills, Today, Receipt(w, (w.Kg, 12.55m)));
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);

        var converting = () => UseCase<IItemEditor>(keeper).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = w.Tonne, PurchasingFactor = 0.025m }, flour.UpdatedAt, new UnitConversionAnswer(w.Kg, 0.001m)), Cancellation);

        await converting.Should().ThrowAsync<BusinessRuleException>().WithMessage("Flour has 12.55 kg on hand, which would be 0.01255 t: more than 4 decimals*");
        (await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation)).StandardUnitId.Should().Be(w.Kg);
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(12.55m);
    }

    [Test]
    public async Task A_conversion_out_of_range_is_refused()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);

        var converting = () => UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(flour with { StandardUnitId = w.Gram }, flour.UpdatedAt, new UnitConversionAnswer(w.Kg, 0.0000001m)), Cancellation);

        await converting.Should().ThrowAsync<BusinessRuleException>().WithMessage("How many g one kg is must be above 0*");
    }

    [Test]
    public async Task Without_a_conversion_only_an_item_with_no_records_changes_its_unit()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var editor = UseCase<IItemEditor>(keeper);
        var bare = await editor.SaveAsync(new ItemSaveRequest(Item("Sugar", w.Kg), null), Cancellation);
        var sugar = await UseCase<IItemQueries>(keeper).GetAsync(bare, Cancellation);
        await DraftTransferAsync(w, 1m);
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);

        await editor.SaveAsync(new ItemSaveRequest(sugar with { StandardUnitId = w.Gram }, sugar.UpdatedAt), Cancellation);
        var changing = () => editor.SaveAsync(new ItemSaveRequest(flour with { StandardUnitId = w.Gram }, flour.UpdatedAt), Cancellation);

        (await UseCase<IItemQueries>(keeper).GetAsync(bare, Cancellation)).StandardUnitId.Should().Be(w.Gram);
        await changing.Should().ThrowAsync<BusinessRuleException>().WithMessage("Flour has stock, forms or prices in its standard unit*");
    }

    private sealed record World(ServiceProvider Keeper, int Kg, int Gram, int Tonne, int Sack, int Flour, int Mills, int Production);

    private static ReceivedLineDetail[] Receipt(World w, params (int Unit, decimal Quantity)[] lines) =>
        [.. lines.Select(l => Came(w.Flour, l.Unit, l.Quantity))];

    [Test]
    public async Task A_received_row_in_a_standard_unit_changed_since_is_saved_and_counted_in_the_unit_it_came_in()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var stock = UseCase<IPurchaseOrderStockEditor>(keeper);
        await ReceiveOnAnOrderAsync(stock, w.Mills, Today, Receipt(w, (w.Kg, 12.5m)));
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(keeper).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = w.Gram, PurchasingFactor = 25_000m, ReorderPoint = 20_000m }, flour.UpdatedAt, new UnitConversionAnswer(w.Kg, 1000m)),
            Cancellation);
        var orderId = await OrderIdAsync();
        var came = await stock.GetAsync(orderId, Cancellation);
        came.Received.Single().Should().Match<ReceivedLineDetail>(l => l.UnitId == w.Kg && l.Quantity == 12.5m && l.UomFactor == 1000m,
            "the row keeps the unit it came in, at the factor it was converted to (docs/adr/0044)");

        // Kilograms are none of flour's units now, and the row is saved and raised in them all the same.
        await stock.SaveAsync(new PurchaseOrderStockRequest(orderId, came.Received, await OrderSavedAtAsync(orderId)), Cancellation);
        await stock.SaveAsync(new PurchaseOrderStockRequest(
            orderId, [came.Received.Single() with { Quantity = 20m }], await OrderSavedAtAsync(orderId)), Cancellation);

        (await stock.GetAsync(orderId, Cancellation)).Received.Single().Should().Match<ReceivedLineDetail>(
            l => l.UnitId == w.Kg && l.Quantity == 20m && l.StandardQuantity == 20_000m);
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(20_000m);
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation)).Select(l => (l.In, l.Balance))
            .Should().Equal([(12_500m, 12_500m), (7_500m, 20_000m)], "the save that raised it posted the difference alone");
    }

    private async Task<int> OrderIdAsync()
    {
        await using var db = CreateDbContext();
        return await db.PurchaseOrders.AsNoTracking().Select(o => o.Id).SingleAsync(Cancellation);
    }

    private async Task<DateTime?> OrderSavedAtAsync(int orderId)
    {
        await using var db = CreateDbContext();
        return (await db.PurchaseOrders.AsNoTracking().SingleAsync(o => o.Id == orderId, Cancellation)).UpdatedAt;
    }

    private static Task<int> DraftTransferAsync(World w, decimal kilos) =>
        UseCase<IMaterialTransferEditor>(w.Keeper).SaveAsync(new MaterialTransferSaveRequest(new MaterialTransferDetail(
            0, string.Empty, MaterialTransferStatus.Draft, Today, w.Production, Location.WarehouseId, null, null, 0, null, null,
            [new IssuedLineDetail(0, w.Flour, w.Kg, kilos, Location.WarehouseId, "A1", Today)]), null), Cancellation);

    private async Task<World> WorldAsync()
    {
        var keeper = UseCasesAs(await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.MaterialTransfers, edit: true), Right(AccessArea.StockControl, edit: true),
        ]));
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(
            new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "gram", "g"), new UnitOfMeasureDetail(0, "tonne", "t"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []),
            Cancellation);
        var units = (await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation)).ToDictionary(u => u.Abbreviation, u => u.Id);
        var mills = await UseCase<ISupplierEditor>(keeper).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(keeper).SaveAsync(
            new ItemSaveRequest(Item("Flour", units["kg"]) with { PurchasingUnitId = units["sk"], PurchasingFactor = 25m, ReorderPoint = 20m }, null), Cancellation);
        return new World(keeper, units["kg"], units["g"], units["t"], units["sk"], flour, mills, await SeedDepartmentAsync("Production"));
    }

    private static ItemDetail Item(string name, int unit) =>
        new(0, name, null, null, unit, null, null, null, null, null, null, null, null, null, string.Empty, null, true, null, null, []);

    [Test]
    public async Task A_count_going_on_by_the_sack_keeps_its_sacks_and_its_loose_is_in_the_new_unit()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(keeper), w.Mills, Today, Receipt(w, (w.Kg, 90m)));
        var place = (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Places.Single();
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(flour with { CountsIn = CountedIn.PurchasingUnit }, flour.UpdatedAt), Cancellation);
        var line = new CountSheetLineDetail(w.Flour, place.LocationId, place.Sublocation, 90m, null, w.Sack, 25m, TypedInUnitId: w.Kg);
        var sheets = UseCase<ICountSheetEditor>(keeper);
        var id = await sheets.SaveAsync(Sheet(0, null, line), Cancellation);
        var started = await UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);
        await sheets.SaveAsync(Sheet(id, started.UpdatedAt, line with { Packs = 3m, Loose = 7.5m }), Cancellation);
        flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);

        await UseCase<IItemEditor>(keeper).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = w.Gram, PurchasingFactor = 25_000m }, flour.UpdatedAt, new UnitConversionAnswer(w.Kg, 1000m)), Cancellation);
        var converted = await UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);
        await sheets.CompleteAsync(Sheet(id, converted.UpdatedAt, converted.Lines.Single()), Cancellation);

        converted.Lines.Single().Should().Be(new CountSheetLineDetail(w.Flour, place.LocationId, place.Sublocation, 90_000m, 82_500m, w.Sack, 25_000m, 3m, 7_500m));
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(82_500m);

        static CountSheetSaveRequest Sheet(int id, DateTime? savedAt, CountSheetLineDetail line) =>
            new(new CountSheetDetail(id, null, CountSheetStatus.InProgress, Today, null, null, null, null, null, null, [line]), savedAt);
    }

    [Test]
    public async Task A_reopened_count_whose_line_was_taken_off_has_what_it_posted_in_the_new_unit_and_a_form_open_on_it_is_refused()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(keeper), w.Mills, Today, Receipt(w, (w.Kg, 90m)));
        var place = (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Places.Single();
        var sheets = UseCase<ICountSheetEditor>(keeper);
        var id = await sheets.CompleteAsync(Sheet(0, null, new CountSheetLineDetail(w.Flour, place.LocationId, place.Sublocation, 90m, 88m)), Cancellation);
        await sheets.ReopenAsync(new CountSheetStep(id, (await SheetAsync()).UpdatedAt), Cancellation);
        await sheets.SaveAsync(Sheet(id, (await SheetAsync()).UpdatedAt), Cancellation);
        var open = await SheetAsync();
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);

        await UseCase<IItemEditor>(keeper).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = w.Gram, PurchasingFactor = 25_000m }, flour.UpdatedAt, new UnitConversionAnswer(w.Kg, 1000m)), Cancellation);
        var fromTheOpenForm = () => sheets.SaveAsync(Sheet(id, open.UpdatedAt), Cancellation);

        await fromTheOpenForm.Should().ThrowAsync<SavedSinceException>();
        var converted = await SheetAsync();
        converted.Posted.Should().Equal(new CountPosted(w.Flour, place.LocationId, place.Sublocation, -2_000m));
        await sheets.CancelAsync(new CountSheetStep(id, converted.UpdatedAt), Cancellation);
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(90_000m);

        Task<CountSheetDetail> SheetAsync() => UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);

        static CountSheetSaveRequest Sheet(int id, DateTime? savedAt, params CountSheetLineDetail[] lines) =>
            new(new CountSheetDetail(id, null, CountSheetStatus.InProgress, Today, null, null, null, null, null, null, lines), savedAt);
    }

    [Test]
    public async Task What_left_costs_the_same_in_the_new_unit_reopened_or_not()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(keeper), w.Mills, Today, Receipt(w, (w.Kg, 90m)));
        await DraftTransferAsync(w, 30m);
        await DraftTransferAsync(w, 20m);
        await using (var db = CreateDbContext())
        {
            await db.Set<IssuedLine>().ExecuteUpdateAsync(set => set.SetProperty(l => l.SettledItemId, w.Flour).SetProperty(l => l.SettledUnitCost, 1318.75m).SetProperty(l => l.SettledCostFactor, 25m), Cancellation);
            await db.MaterialTransfers.Where(t => t.Number == "MT-2026-0002").ExecuteUpdateAsync(set => set.SetProperty(t => t.Status, MaterialTransferStatus.Transferred), Cancellation);
        }

        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(keeper).SaveAsync(
            new ItemSaveRequest(flour with { StandardUnitId = w.Gram, PurchasingFactor = 25_000m }, flour.UpdatedAt, new UnitConversionAnswer(w.Kg, 1000m)), Cancellation);

        await using var read = CreateDbContext();
        (await read.Set<IssuedLine>().AsNoTracking().OrderBy(l => l.Id).Select(l => new { l.UnitId, l.Quantity, l.SettledUnitCost, l.SettledCostFactor }).ToListAsync(Cancellation)).Should().Equal(
            new { UnitId = w.Gram, Quantity = 30_000m, SettledUnitCost = (decimal?)1318.75m, SettledCostFactor = (decimal?)25_000m },
            new { UnitId = w.Kg, Quantity = 20m, SettledUnitCost = (decimal?)1318.75m, SettledCostFactor = (decimal?)25_000m });
    }
}
