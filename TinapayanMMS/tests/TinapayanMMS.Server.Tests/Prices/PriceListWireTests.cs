using System.Net;
using AwesomeAssertions;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Prices;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Tests.Prices;

/// <summary>TinapayanRMS reading prices (docs/adr/0039), over the wire as it calls: what its key opens and what it doesn't, and each supplier's price as it stands.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class PriceListWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    public async Task Its_key_opens_the_price_list_alone_and_production_s_doesnt_open_it()
    {
        var shop = await ShopAsync();
        var own = await SeedUserAsync("bms", rights: [Right(AccessArea.MaterialTransfers, edit: true), Right(AccessArea.Returns, edit: true)]);
        await On<IDepartmentEditor>(shop.Office).SaveAsync(new([new DepartmentDetail(0, "Production", true)], [], []), Cancellation);
        var department = (await On<IDepartmentEditor>(shop.Office).GetAllAsync(Cancellation)).Single().Id;
        var production = await On<IAppKeys>(shop.Office).CreateAsync(new AppKeyRequest("TinapayanBMS", own.Id, department), Cancellation);
        using var rms = NewCaller(shop.Key);
        using var bms = NewCaller(production);
        using var nobody = NewCaller(null);

        (await rms.GetFromJsonAsync(new Uri("/api/v1/prices/status", UriKind.Relative), ProductionWireJson.Default.PriceListStatus, Cancellation))!.Name.Should().Be("TinapayanMMS");
        foreach (var path in new[] { "/api/v1/production/status", "/api/v1/items", "/api/v1/suppliers", "/api/v1/purchase-orders", "/api/v1/server/app-keys" })
        {
            (await rms.GetAsync(new Uri(path, UriKind.Relative), Cancellation)).StatusCode.Should().Be(HttpStatusCode.Unauthorized, path);
        }

        (await bms.GetAsync(new Uri("/api/v1/production/status", UriKind.Relative), Cancellation)).StatusCode.Should().Be(HttpStatusCode.OK);
        var refused = await bms.GetAsync(new Uri("/api/v1/prices/items", UriKind.Relative), Cancellation);
        (refused.StatusCode, (await refused.Content.ReadAsStringAsync(Cancellation)).Contains("another app", StringComparison.Ordinal)).Should().Be((HttpStatusCode.Unauthorized, true));
        (await nobody.GetAsync(new Uri("/api/v1/prices/items", UriKind.Relative), Cancellation)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Test]
    public async Task Each_item_in_use_is_told_with_its_suppliers_prices_and_VAT()
    {
        var shop = await ShopAsync();
        var kg = await UnitAsync(shop, "kilogram", "kg");
        var bag = await UnitAsync(shop, "bag", "bag");
        var mill = await SupplierAsync(shop, "Mill", vat: true);
        var market = await SupplierAsync(shop, "Market", vat: false);
        var closed = await SupplierAsync(shop, "Closed", vat: false, active: false);
        await ItemAsync(shop, "Flour, Swan", kg, bag, 25m, [new(mill, 1180m), new(market, 1250m), new(closed, 1m)]);
        await ItemAsync(shop, "Flour, old", kg, null, null, [], active: false);
        await ItemAsync(shop, "Salt", kg, null, null, [new(market, null)]);

        var items = await ItemsAsync(shop);

        items.Select(i => (i.Name, i.Unit)).Should().Equal(("Flour, Swan", "kg"), ("Salt", "kg"));
        var today = DateOnly.FromDateTime(DateTime.Now);
        items[0].Suppliers.Select(s => s with { PricedOn = null }).Should().Equal(
            new SupplierPrice(mill, "Mill", "bag", 25m, 1180m, 12m, null), new SupplierPrice(market, "Market", "bag", 25m, 1250m, 0m, null));
        items[0].Suppliers.Should().OnlyContain(s => s.PricedOn != null && s.PricedOn.Value.DayNumber >= today.DayNumber - 1);
        items[1].Suppliers.Single().Should().Be(new SupplierPrice(market, "Market", "kg", 1m, null, 0m, null), "it has no price yet");
    }

    [Test]
    public async Task What_one_weighs_and_how_long_it_is_are_told_as_they_were_typed_and_not_at_all_when_they_werent()
    {
        var shop = await ShopAsync();
        var tin = await UnitAsync(shop, "tin", "tin");
        var milk = await ItemAsync(shop, "Milk", tin, null, null, []);
        await ItemAsync(shop, "Peaches", tin, null, null, []);
        await SaveAgainAsync(shop, milk, i => i with { Measurements = new() { NetWeight = 0.36m, NetWeightUnit = WeightUnit.Kilogram, Length = 4m, LengthUnit = LengthUnit.Inch, Width = 7m } });

        var items = await ItemsAsync(shop);

        (items[0].NetWeight, items[0].Length).Should().Be((new PricedMeasure(0.36m, "kg"), new PricedMeasure(4m, "in")));
        (items[1].NetWeight, items[1].Length).Should().Be((null, null));
    }

    [Test]
    public async Task A_price_keeps_its_day_until_it_changes()
    {
        var shop = await ShopAsync();
        var kg = await UnitAsync(shop, "kilogram", "kg");
        var mill = await SupplierAsync(shop, "Mill", vat: false);
        var id = await ItemAsync(shop, "Flour", kg, null, null, [new(mill, 40m)]);
        await using (var dbContext = CreateDbContext())
        {
            (await dbContext.Items.FindAsync([id], Cancellation))!.Suppliers = [];
            foreach (var entry in dbContext.Set<Domain.Entities.SupplierItem>())
            {
                entry.PricedOn = new DateOnly(2026, 1, 5);
            }

            await dbContext.SaveChangesAsync(Cancellation);
        }

        await SaveAgainAsync(shop, id, i => i with { Remarks = "For breads" });
        (await ItemsAsync(shop)).Single().Suppliers.Single().PricedOn.Should().Be(new DateOnly(2026, 1, 5));

        await On<IDataTransfer>(shop.Office).ImportAsync(new(DataKind.Catalog, "Supplier,Item,Last Price\r\nMill,Flour,40\r\n"), Cancellation);
        (await ItemsAsync(shop)).Single().Suppliers.Single().PricedOn.Should().Be(new DateOnly(2026, 1, 5), "the same price again");

        await On<IDataTransfer>(shop.Office).ImportAsync(new(DataKind.Catalog, "Supplier,Item,Last Price\r\nMill,Flour,42\r\n"), Cancellation);
        (await ItemsAsync(shop)).Single().Suppliers.Single().PricedOn.Should().NotBe(new DateOnly(2026, 1, 5));
    }

    [Test]
    public async Task A_suppliers_price_is_told_with_the_rate_of_their_taxing_scheme()
    {
        var shop = await ShopAsync();
        var tray = await UnitAsync(shop, "tray", "tray");
        var farm = await SupplierAsync(shop, "Farm", vat: true);
        var stall = await SupplierAsync(shop, "Stall", vat: false);
        await ItemAsync(shop, "Eggs", tray, null, null, [new(farm, 230m), new(stall, 220m)]);
        (await ItemsAsync(shop)).Single().Suppliers.Select(s => (s.Supplier, s.VatRate)).Should().BeEquivalentTo([("Farm", 12m), ("Stall", 0m)]);

        var schemes = On<ITaxingSchemeEditor>(shop.Office);
        var vat = (await schemes.GetAllAsync(Cancellation)).Single(t => t.Id == TaxingScheme.VatId);
        await schemes.SaveAsync(new([], [vat with { Rate = 10m }], []), Cancellation);

        (await ItemsAsync(shop)).Single().Suppliers.Single(s => s.Supplier == "Farm").VatRate.Should().Be(10m, "the scheme's rate as it is now");
    }

    [Test]
    public async Task VAT_is_told_only_where_it_comes_on_top_of_the_price()
    {
        var shop = await ShopAsync();
        var tray = await UnitAsync(shop, "tray", "tray");
        var farm = await SupplierAsync(shop, "Farm", vat: true);
        var coop = await SupplierAsync(shop, "Coop", vat: true);
        var stall = await SupplierAsync(shop, "Stall", vat: false);
        await ItemAsync(shop, "Eggs", tray, null, null,
        [
            new(farm, 224m, VatType.Inclusive), new(coop, 210m, VatType.NoVat),
            new(stall, 200m, VatType.Exclusive),
        ]);

        (await ItemsAsync(shop)).Single().Suppliers.Select(s => (s.Supplier, s.Price, s.VatRate)).Should().BeEquivalentTo(
            [("Farm", (decimal?)224m, 0m), ("Coop", 210m, 0m), ("Stall", 200m, 12m)], "TinapayanRMS adds the rate to the price");
    }

    private sealed record Shop(Microsoft.Extensions.DependencyInjection.ServiceProvider Office, string Key);

    private async Task<Shop> ShopAsync()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        var office = NewPc();
        await On<ISignIn>(office).SignInAsync(new SignInRequest("admin", TestPassword, "OFFICE"), Cancellation);
        return new(office, await On<IAppKeys>(office).CreateAsync(new AppKeyRequest("TinapayanRMS", null, null, AppKeyUse.Prices), Cancellation));
    }

    private async Task<IReadOnlyList<PricedItem>> ItemsAsync(Shop shop)
    {
        using var rms = NewCaller(shop.Key);
        return (await rms.GetFromJsonAsync(new Uri("/api/v1/prices/items", UriKind.Relative), ProductionWireJson.Default.IReadOnlyListPricedItem, Cancellation))!;
    }

    private static async Task<int> UnitAsync(Shop shop, string name, string abbreviation)
    {
        await On<IUnitOfMeasureEditor>(shop.Office).SaveAsync(new([new UnitOfMeasureDetail(0, name, abbreviation)], [], []), Cancellation);
        return (await On<IUnitOfMeasureEditor>(shop.Office).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == abbreviation).Id;
    }

    private static Task<int> SupplierAsync(Shop shop, string name, bool vat, bool active = true) => On<ISupplierEditor>(shop.Office).SaveAsync(
        new SupplierSaveRequest(new SupplierDetail(0, name, null, null, null, null, null, null, null, null, active, null, vat ? TaxingScheme.VatId : null), null), Cancellation);

    private async Task<int> ItemAsync(Shop shop, string name, int unit, int? buyUnit, decimal? buyFactor, IReadOnlyList<CatalogEntry> suppliers, bool active = true)
    {
        var id = await On<IItemEditor>(shop.Office).SaveAsync(new ItemSaveRequest(new(
            0, name, null, null, unit, buyUnit, buyFactor, null, null, null, null, null, null, null, string.Empty, null, active, null, null, []), null), Cancellation);
        foreach (var entry in suppliers)
        {
            await SeedSupplierPriceAsync(id, entry.SupplierId, entry.LastPrice, entry.VatType);
        }

        return id;
    }

    private static async Task SaveAgainAsync(Shop shop, int id, Func<ItemDetail, ItemDetail> change)
    {
        var opened = await On<IItemQueries>(shop.Office).GetAsync(id, Cancellation);
        await On<IItemEditor>(shop.Office).SaveAsync(new ItemSaveRequest(change(opened), opened.UpdatedAt), Cancellation);
    }
}
