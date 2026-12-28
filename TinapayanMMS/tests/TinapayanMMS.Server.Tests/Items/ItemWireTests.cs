using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Server.Tests.Items;

/// <summary>The items' use cases and Settings → TinapayanRMS over the wire: each method's round trip.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ItemWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    public async Task An_item_goes_over_the_wire_with_its_choices_and_catalog()
    {
        using var pc = await SignedInPcAsync("keeper", isAdministrator: false);
        await On<IUnitOfMeasureEditor>(pc).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        await On<ICategoryEditor>(pc).SaveAsync(new([new CategoryDetail(0, "Flour")], [], []), Cancellation);
        var mills = await On<ISupplierEditor>(pc).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var choices = await On<IItemQueries>(pc).GetChoicesAsync(Cancellation);
        var (kg, sack, category) = (choices.Units.Single(u => u.Abbreviation == "kg").Id, choices.Units.Single(u => u.Abbreviation == "sk").Id, choices.Categories.Single().Id);

        var item = new ItemDetail(0, "Flour", "Bread flour", category, kg, sack, 25m, null, null, 80m, 100m, mills, null, choices.Locations.Single().Id, "A1", null, true, null, null, [],
            new ItemMeasurements { NetWeight = 1m, NetWeightUnit = WeightUnit.Kilogram, Length = 50m, LengthUnit = LengthUnit.Meter, Width = 12m, WidthUnit = LengthUnit.Millimeter, Height = 3.5m, HeightUnit = LengthUnit.Inch },
            InventoryType.NonStocked, CountedIn.PurchasingUnit);
        var id = await On<IItemEditor>(pc).SaveAsync(new ItemSaveRequest(item, null), Cancellation);
        await SeedSupplierPriceAsync(id, mills, 1250.5m);

        var saved = await On<IItemQueries>(pc).GetAsync(id, Cancellation);
        saved.Should().BeEquivalentTo(item with { Id = id, Suppliers = [new CatalogEntry(mills, 1250.5m)] }, o => o.Excluding(i => i.UpdatedAt));
        await On<IItemEditor>(pc).SaveAsync(new ItemSaveRequest(saved with { Measurements = null }, saved.UpdatedAt), Cancellation);
        (await On<IItemQueries>(pc).GetAsync(id, Cancellation)).Measurements.Should().Be(item.Measurements, "a window from before they were kept says nothing of them");
        var now = await On<IItemQueries>(pc).GetAsync(id, Cancellation);
        await On<IItemEditor>(pc).SaveAsync(new ItemSaveRequest(now with { InventoryType = null }, now.UpdatedAt), Cancellation);
        (await On<IItemQueries>(pc).GetAsync(id, Cancellation)).InventoryType.Should().Be(InventoryType.NonStocked, "a window from before it was kept says nothing of it");
        now = await On<IItemQueries>(pc).GetAsync(id, Cancellation);
        await On<IItemEditor>(pc).SaveAsync(new ItemSaveRequest(now with { CountsIn = null }, now.UpdatedAt), Cancellation);
        (await On<IItemQueries>(pc).GetAsync(id, Cancellation)).CountsIn.Should().Be(CountedIn.PurchasingUnit, "nor of what it's counted in");
        (await On<IItemQueries>(pc).GetCatalogAsync(mills, Cancellation)).Single().Should().Match<SupplierCatalogLine>(l => l.LastPrice == 1250.5m && l.Unit == "sk" && l.PricedOn != null);

        await On<IItemEditor>(pc).RenameAsync(new ItemRename(id, "Bread Flour", []), Cancellation);
        await On<IItemEditor>(pc).MoveAsync(new ItemMoves([new ItemMove(id, null)], []), Cancellation);
        (await On<IItemQueries>(pc).ListAsync(Cancellation)).Single().Should().Match<ItemSummary>(i => i.Name == "Bread Flour" && i.CategoryId == null);
    }

    [Test]
    public async Task An_items_storage_goes_over_the_wire_with_it_and_its_stock_comes_back_by_place()
    {
        using var pc = await SignedInPcAsync("keeper", isAdministrator: false);
        await On<IUnitOfMeasureEditor>(pc).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var choices = await On<IItemQueries>(pc).GetChoicesAsync(Cancellation);
        var warehouse = choices.Locations.Single().Id;
        var item = new ItemDetail(0, "Sugar", null, null, choices.Units.Single().Id, null, null, null, null, null, null, null, null, null, string.Empty, null, true, null, null, []);

        var id = await On<IItemEditor>(pc).SaveAsync(new ItemSaveRequest(item, null, Storage: [new StorageChange(warehouse, "B2", 0m, 12.5m)]), Cancellation);

        (await On<IStockQueries>(pc).GetItemStockAsync(id, Cancellation)).Places.Select(p => (p.LocationId, p.Sublocation, p.Place, p.Quantity))
            .Should().Equal((warehouse, "B2", "Warehouse/B2", 12.5m));
    }

    [Test]
    public async Task An_items_movement_and_order_history_come_over_the_wire()
    {
        using var pc = await SignedInPcAsync("keeper", isAdministrator: false);
        await On<IUnitOfMeasureEditor>(pc).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var choices = await On<IItemQueries>(pc).GetChoicesAsync(Cancellation);
        var (warehouse, kg) = (choices.Locations.Single().Id, choices.Units.Single().Id);
        var item = new ItemDetail(0, "Sugar", null, null, kg, null, null, null, null, null, null, null, null, null, string.Empty, null, true, null, null, []);
        var id = await On<IItemEditor>(pc).SaveAsync(new ItemSaveRequest(item, null, Storage: [new StorageChange(warehouse, "B2", 0m, 12.5m)]), Cancellation);
        var on = new DateOnly(2026, 12, 9);
        var transfer = await On<IMaterialTransferEditor>(pc).SaveAsync(new MaterialTransferSaveRequest(new MaterialTransferDetail(
            0, string.Empty, MaterialTransferStatus.Draft, on, await SeedDepartmentAsync("Production"), warehouse, null, null, null, 0, null, null,
            [new IssuedLineDetail(0, id, kg, 3m, warehouse, "B2", on)]), null), Cancellation);

        (await On<IStockQueries>(pc).GetStockCardAsync(id, Cancellation)).Select(l => (l.Type, l.To, l.In, l.Balance))
            .Should().Equal((StockMovementType.Adjustment, "Warehouse/B2", 12.5m, 12.5m));
        (await On<IStockQueries>(pc).GetOrderHistoryAsync(id, Cancellation)).Select(l => (l.FormType, l.FormId, l.On, l.Party, l.Status, l.Quantity, l.Unit, l.UnitPrice))
            .Should().Equal(("MT", transfer, on, "Production", "Draft", 3m, "kg", (decimal?)null));
    }

    private async Task<ServiceProvider> SignedInPcAsync(string userName, bool isAdministrator)
    {
        await SeedUserAsync(userName, isAdministrator, rights:
        [
            Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Items, edit: true), Right(AccessArea.StockControl, edit: true),
            Right(AccessArea.MaterialTransfers, edit: true),
        ]);
        var pc = NewPc();
        await On<ISignIn>(pc).SignInAsync(new SignInRequest(userName, TestPassword, "PC"), Cancellation);
        return pc;
    }
}
