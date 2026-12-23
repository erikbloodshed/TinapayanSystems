using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Items;

/// <summary>An item's Order History tab: the purchase orders and requisitions naming it, a row a line, as inFlow's.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ItemOrderHistoryTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    public async Task The_orders_and_material_transfers_naming_an_item_are_listed_a_line_a_row_oldest_first_with_their_step()
    {
        var w = await WorldAsync(Right(AccessArea.PurchaseOrders), Right(AccessArea.MaterialTransfers, edit: true));
        using var keeper = w.Keeper;
        var cancelled = await OrderAsync(w, "PO-2026-0002", Today, PurchaseOrderStatus.Cancelled, (w.Flour, 4m, 1250m));
        var open = await OrderAsync(w, "PO-2026-0001", Today.AddDays(-3), PurchaseOrderStatus.Placed, (w.Flour, 2m, 1200m), (w.Sugar, 1m, 90m), (w.Flour, 1m, 0m));
        var draft = await TransferAsync(w, Today.AddDays(-1), 60m);
        var number = (await UseCase<IMaterialTransferQueries>(keeper).GetAsync(draft, Cancellation)).Number;

        var history = await UseCase<IStockQueries>(keeper).GetOrderHistoryAsync(w.Flour, Cancellation);

        history.Select(h => (h.FormId, h.Number, h.On, h.Party, h.Status, h.Quantity, h.Unit, h.UnitPrice)).Should().Equal(
            [
                (open, "PO-2026-0001", Today.AddDays(-3), "Mills Co", "Open", 2m, "kg", 1200m),
                (open, "PO-2026-0001", Today.AddDays(-3), "Mills Co", "Open", 1m, "kg", 0m),
                (draft, number, Today.AddDays(-1), "Production", "Draft", 60m, "kg", null),
                (cancelled, "PO-2026-0002", Today, "Mills Co", "Cancelled", 4m, "kg", 1250m),
            ],
            "the item's lines only, by day, each order's lines in their order; a transfer has no price");
        history.Select(h => h.FormType).Should().Equal("PO", "PO", "MT", "PO");
    }

    [Test]
    public async Task A_price_shows_with_any_VAT_in_it_however_its_order_has_it()
    {
        var w = await WorldAsync(Right(AccessArea.PurchaseOrders));
        using var keeper = w.Keeper;
        await OrderAsync(w, "PO-2026-0001", Today.AddDays(-2), PurchaseOrderStatus.Received, vatRate: 0m, vatIncluded: false, (w.Flour, 1m, 1100m));
        await OrderAsync(w, "PO-2026-0002", Today.AddDays(-1), PurchaseOrderStatus.Received, vatRate: 12m, vatIncluded: false, (w.Flour, 1m, 1000m));
        await OrderAsync(w, "PO-2026-0003", Today, PurchaseOrderStatus.Placed, vatRate: 12m, vatIncluded: true, (w.Flour, 1m, 1130m));

        (await UseCase<IStockQueries>(keeper).GetOrderHistoryAsync(w.Flour, Cancellation)).Select(h => h.UnitPrice)
            .Should().Equal([1100m, 1120m, 1130m], "suppliers registered for VAT and those who aren't compare at what's paid");
    }

    [Test]
    public async Task Each_kind_of_order_shows_only_to_a_user_who_may_see_it_and_none_without_the_items_right()
    {
        var w = await WorldAsync(Right(AccessArea.PurchaseOrders), Right(AccessArea.MaterialTransfers, edit: true));
        using var keeper = w.Keeper;
        await OrderAsync(w, "PO-2026-0001", Today, PurchaseOrderStatus.Placed, (w.Flour, 2m, 1200m));
        await TransferAsync(w, Today, 60m);
        using var buyer = UseCasesAs(await SeedUserAsync("buyer", rights: [Right(AccessArea.Items), Right(AccessArea.PurchaseOrders)]));
        using var clerk = UseCasesAs(await SeedUserAsync("clerk", rights: [Right(AccessArea.Items), Right(AccessArea.MaterialTransfers)]));
        using var outsider = UseCasesAs(await SeedUserAsync("outsider", rights: [Right(AccessArea.PurchaseOrders), Right(AccessArea.MaterialTransfers)]));

        var reading = () => UseCase<IStockQueries>(outsider).GetOrderHistoryAsync(w.Flour, Cancellation);

        (await UseCase<IStockQueries>(buyer).GetOrderHistoryAsync(w.Flour, Cancellation)).Select(h => h.FormType).Should().Equal("PO");
        (await UseCase<IStockQueries>(clerk).GetOrderHistoryAsync(w.Flour, Cancellation)).Select(h => h.FormType).Should().Equal("MT");
        await reading.Should().ThrowAsync<NoRightException>();
    }

    // An order placed with Mills Co for the lines (item, kilos, price of one), put straight into the database: what the
    // Purchase tab does isn't what's tested. Its id.
    private Task<int> OrderAsync(World w, string number, DateOnly on, PurchaseOrderStatus status, params (int ItemId, decimal Kilos, decimal Price)[] lines) =>
        OrderAsync(w, number, on, status, vatRate: 0m, vatIncluded: false, lines);

    private async Task<int> OrderAsync(
        World w, string number, DateOnly on, PurchaseOrderStatus status, decimal vatRate, bool vatIncluded, params (int ItemId, decimal Kilos, decimal Price)[] lines)
    {
        var order = new PurchaseOrder
        {
            Number = number, Status = status, OrderedOn = on, SupplierId = w.Mills, CreatedByUserId = w.KeeperUser.Id, TaxRate = vatRate, PricesIncludeTax = vatIncluded,
            Lines = [.. lines.Select((l, i) => new PurchaseOrderLine
            {
                SortOrder = i + 1, ItemId = l.ItemId, UnitId = w.Kg, UomFactor = 1m, Quantity = l.Kilos, StandardQuantity = l.Kilos, UnitPrice = l.Price,
            })],
        };
        await using var dbContext = CreateDbContext();
        dbContext.PurchaseOrders.Add(order);
        await dbContext.SaveChangesAsync(Cancellation);
        return order.Id;
    }

    // A material transfer of flour to Production, typed in by the keeper and saved as a draft; its id.
    private static Task<int> TransferAsync(World w, DateOnly on, decimal kilos) =>
        UseCase<IMaterialTransferEditor>(w.Keeper).SaveAsync(new MaterialTransferSaveRequest(new MaterialTransferDetail(
            0, string.Empty, MaterialTransferStatus.Draft, on, w.Production, Location.WarehouseId, null, null, null, 0, null, null,
            [new IssuedLineDetail(0, w.Flour, w.Kg, kilos, Location.WarehouseId, string.Empty, on)]), null), Cancellation);

    private sealed record World(ServiceProvider Keeper, User KeeperUser, int Kg, int Flour, int Sugar, int Mills, int Production);

    private async Task<World> WorldAsync(params UserAccessRight[] rights)
    {
        var keeperUser = await SeedUserAsync("keeper", rights:
            [Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), .. rights]);
        var keeper = UseCasesAs(keeperUser);
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation)).Single().Id;
        var mills = await UseCase<ISupplierEditor>(keeper).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await ItemAsync(keeper, "Flour", kg);
        var sugar = await ItemAsync(keeper, "Sugar", kg);
        return new World(keeper, keeperUser, kg, flour, sugar, mills, await SeedDepartmentAsync("Production"));
    }

    private static Task<int> ItemAsync(ServiceProvider keeper, string name, int kg) =>
        UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, name, null, null, kg, null, null, null, null, null, null, null, null, Location.WarehouseId, "A1", null, true, null, null, []), null), Cancellation);
}
