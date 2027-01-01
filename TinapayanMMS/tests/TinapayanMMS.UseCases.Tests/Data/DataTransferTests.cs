using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Data;

/// <summary>Settings → Import and Export: items, suppliers and stock as CSV, out and back in.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class DataTransferTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    [Test]
    public async Task Items_and_suppliers_go_out_and_come_back_with_new_ones_added_and_bad_lines_listed()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        using var keeper = UseCasesAs(await SeedUserAsync("keeper", rights: [Right(AccessArea.Items, edit: true)]));
        await UseCase<IUnitOfMeasureEditor>(admin).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var transfer = UseCase<IDataTransfer>(admin);
        var supplied = await transfer.ImportAsync(
            new(DataKind.Suppliers, "Name,Phone,Lead Time Days,Taxing Scheme\r\nMills Co,0917,3,vat\r\nFarm,,,Sales Tax\r\n"), Cancellation);
        var imported = await transfer.ImportAsync(new(DataKind.Items,
            """
            Name,Standard Unit,Purchasing Unit,Purchasing Factor,Reorder Point,Preferred Supplier,Tracks Expiry,Default Location,Default Sublocation,Net Weight,Length
            Flour,kg,sk,25,80,Mills Co,Yes,Warehouse,A1,,
            Sugar,kilogram,,,,,No,,,0.5 kg,12in
            Salt,,,,,,,,,,
            Yeast,kg,,,,Nobody,,,,,
            Milk,kg,,,,,,,,360,
            """), Cancellation);

        var items = await transfer.ExportAsync(DataKind.Items, Cancellation);
        var suppliers = await transfer.ExportAsync(DataKind.Suppliers, Cancellation);
        var changed = items.Text.Replace("Flour,,,", "Flour,Bread flour,,", StringComparison.Ordinal);
        var again = await transfer.ImportAsync(new(DataKind.Items, changed), Cancellation);
        var flour = (await UseCase<IItemQueries>(admin).ListAsync(Cancellation)).Single(i => i.Name == "Flour");
        var notAdmin = () => UseCase<IDataTransfer>(keeper).ExportAsync(DataKind.Items, Cancellation);

        imported.Problems.Should().Equal("Line 4: Salt is new, so name its Standard Unit.", "Line 5: There is no supplier Nobody.",
            "Line 6: Net Weight is a number and its unit (g, kg), as in 360 g, not 360.");
        (imported.Added, imported.Updated).Should().Be((2, 0));
        items.Text.Should().StartWith("Name,Description,Category,Inventory Type,Standard Unit,").And.Contain("Flour,,,Stocked,kg,sk,25,,,,80,,Mills Co,Warehouse,A1,,,,,,Yes").And.Contain(",,0.5 kg,12 in,,,,Yes")
            .And.NotContain("Expiry", "an item has no expiry (docs/adr/0049): an older file's Tracks Expiry column is read past");
        supplied.Problems.Should().Equal("Line 3: There is no taxing scheme Sales Tax. Add it in Settings → Taxing Schemes first.");
        suppliers.Text.Should().StartWith("Name,Contact Person,Phone,Email,Address,TIN,Terms,Lead Time Days,Taxing Scheme,").And.Contain("Mills Co,,0917,,,,,3,VAT,,Yes");
        (again.Added, again.Updated, again.Problems.Count).Should().Be((0, 2, 0));
        (await UseCase<IItemQueries>(admin).GetAsync(flour.Id, Cancellation)).Should().Match<ItemDetail>(
            i => i.Description == "Bread flour" && i.PurchasingFactor == 25m && i.ReorderPoint == 80m && i.DefaultSublocation == "A1");
        var sugar = (await UseCase<IItemQueries>(admin).ListAsync(Cancellation)).Single(i => i.Name == "Sugar");
        (await UseCase<IItemQueries>(admin).GetAsync(sugar.Id, Cancellation)).Measurements.Should().Be(
            new ItemMeasurements { NetWeight = 0.5m, NetWeightUnit = WeightUnit.Kilogram, Length = 12m, LengthUnit = LengthUnit.Inch });
        await transfer.ImportAsync(new(DataKind.Items, "Name,Standard Unit\r\nSugar,sk\r\n"), Cancellation);
        (await UseCase<IItemQueries>(admin).GetAsync(sugar.Id, Cancellation)).Measurements.Should().Be(ItemMeasurements.None, "a sack is not what a kilogram of it measured");
        (await UseCase<ISupplierEditor>(admin).ListAsync(Cancellation)).Single().LeadTimeDays.Should().Be(3);
        await notAdmin.Should().ThrowAsync<NoRightException>();
    }

    [Test]
    public async Task Supplier_catalogs_go_out_and_come_back_adding_and_changing_what_each_supplier_sells()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await UseCase<IUnitOfMeasureEditor>(admin).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var transfer = UseCase<IDataTransfer>(admin);
        await transfer.ImportAsync(new(DataKind.Suppliers, "Name\r\nMills Co\r\nSugar Hub\r\n"), Cancellation);
        await transfer.ImportAsync(new(DataKind.Items, "Name,Standard Unit\r\nFlour,kg\r\nSugar,kg\r\n"), Cancellation);
        const string Header = "Supplier,Item,Last Price\r\n";

        var first = await transfer.ImportAsync(new(DataKind.Catalog, Header + "Mills Co,Flour,1250\r\nSugar Hub,Sugar,80\r\nNobody,Flour,\r\n,Sugar,\r\nMills Co,Sugar,-5\r\n"), Cancellation);
        var changed = await transfer.ImportAsync(new(DataKind.Catalog, "Supplier,Item,Last Price\r\nMills Co,Flour,1300\r\nSugar Hub,Flour,1290\r\n"), Cancellation);
        var exported = await transfer.ExportAsync(DataKind.Catalog, Cancellation);

        (first.Added, first.Updated).Should().Be((2, 0));
        first.Problems.Should().Equal("Line 4: There is no supplier Nobody.", "Line 5: Supplier is empty, or the file has no Supplier column.", "Line 6: A price cannot be below 0.");
        (changed.Added, changed.Updated, changed.Problems.Count).Should().Be((1, 1, 0));
        exported.Text.Should().Be(Header + "Mills Co,Flour,1300\r\nSugar Hub,Flour,1290\r\nSugar Hub,Sugar,80\r\n");
    }

    [Test]
    public async Task A_catalog_file_from_before_its_packs_were_gone_has_its_prices_made_ones_of_the_purchasing_unit()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await UseCase<IUnitOfMeasureEditor>(admin).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var transfer = UseCase<IDataTransfer>(admin);
        await transfer.ImportAsync(new(DataKind.Suppliers, "Name,Taxing Scheme\r\nMarket,\r\nMills Co,VAT\r\n"), Cancellation);
        await transfer.ImportAsync(new(DataKind.Items, "Name,Standard Unit,Purchasing Unit,Purchasing Factor\r\nFlour,kg,sk,25\r\n"), Cancellation);

        var imported = await transfer.ImportAsync(new(DataKind.Catalog,
            "Supplier,Item,Supplier's Code,Pack Unit,Pack Factor,Last Price,VAT,Lead Time Days\r\nMarket,Flour,,kg,1,50,,\r\nMills Co,Flour,MF-25,,,1250,No VAT,3\r\n"), Cancellation);

        imported.Problems.Should().BeEmpty();
        (await transfer.ExportAsync(DataKind.Catalog, Cancellation)).Text.Should().Be("Supplier,Item,Last Price\r\nMarket,Flour,1250\r\nMills Co,Flour,1250\r\n");
        await transfer.ImportAsync(new(DataKind.Catalog, "Supplier,Item,Pack Unit,Pack Factor,Last Price\r\nMarket,Flour,,,1000\r\nMills Co,Flour,,,1000\r\n"), Cancellation);
        (await transfer.ExportAsync(DataKind.Catalog, Cancellation)).Text.Should().Be(
            "Supplier,Item,Last Price\r\nMarket,Flour,1000\r\nMills Co,Flour,1120\r\n", "from before VAT was said, a price was without it");
    }

    [Test]
    public async Task A_catalog_file_that_says_VAT_is_on_top_has_it_put_in_the_price()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await UseCase<IUnitOfMeasureEditor>(admin).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var transfer = UseCase<IDataTransfer>(admin);
        await transfer.ImportAsync(new(DataKind.Suppliers, "Name,Taxing Scheme\r\nA,VAT\r\nB,\r\nC,VAT\r\nD,\r\nE,VAT\r\nF,VAT\r\n"), Cancellation);
        await transfer.ImportAsync(new(DataKind.Items, "Name,Standard Unit\r\nFlour,kg\r\n"), Cancellation);

        var imported = await transfer.ImportAsync(new(DataKind.Catalog,
            "Supplier,Item,Last Price,VAT\r\nA,Flour,100,VAT Exclusive\r\nB,Flour,100,Exclusive\r\nC,Flour,100,\r\nD,Flour,100,\r\nE,Flour,100,VAT Inclusive\r\nF,Flour,100,No VAT\r\n"), Cancellation);

        imported.Problems.Should().BeEmpty();
        (await transfer.ExportAsync(DataKind.Catalog, Cancellation)).Text.Should().Be(
            "Supplier,Item,Last Price\r\nA,Flour,112\r\nB,Flour,112\r\nC,Flour,112\r\nD,Flour,100\r\nE,Flour,100\r\nF,Flour,100\r\n", "one not said goes by its supplier's scheme");
    }

    [Test]
    public async Task Opening_stock_is_posted_as_one_adjustment_only_once_every_line_reads_right()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await UseCase<IUnitOfMeasureEditor>(admin).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var transfer = UseCase<IDataTransfer>(admin);
        await transfer.ImportAsync(new(DataKind.Items, "Name,Standard Unit,Purchasing Unit,Purchasing Factor\r\nFlour,kg,sk,25\r\nSalt,kg,,\r\n"), Cancellation);
        const string Header = "Item,Location,Sublocation,Quantity,Unit\r\n";

        var refused = await transfer.ImportAsync(new(DataKind.Stock, Header + "Flour,Warehouse,A1,3,sk\r\nFlour,Warehouse,A1,,\r\nSalt,Attic,,5,\r\n"), Cancellation);
        var stockAfterRefusal = await UseCase<IStockQueries>(admin).GetItemStockAsync(1, Cancellation);
        // An older file's Lot and Expiry columns (docs/adr/0049) are read past.
        var posted = await transfer.ImportAsync(
            new(DataKind.Stock, "Item,Lot,Expiry,Location,Sublocation,Quantity,Unit\r\nFlour,L1,2027-03-01,Warehouse,A1,3,sk\r\nSalt,,,Warehouse,B2,5,kg\r\n"), Cancellation);
        var exported = await transfer.ExportAsync(DataKind.Stock, Cancellation);
        var adjustment = (await UseCase<IStockAdjustmentQueries>(admin).ListAsync(AdjustmentKind.Adjustment, Cancellation)).Single();

        refused.Problems.Should().HaveCount(3).And.Contain("Line 4: There is no location Attic.")
            .And.EndWith("Nothing was posted: correct the lines and import the file again.");
        refused.Problems[0].Should().StartWith("Line 3:", "a line with no quantity is refused");
        (refused.Added, stockAfterRefusal.Total).Should().Be((0, 0m));
        (posted.Added, posted.FormNumber, posted.Problems.Count).Should().Be((2, $"ADJ-{DateTime.Now.Year}-0001", 0));
        (adjustment.Number, adjustment.Status).Should().Be(($"ADJ-{DateTime.Now.Year}-0001", AdjustmentStatus.Posted));
        exported.Text.Should().Be(Header + "Flour,Warehouse,A1,75,kg\r\nSalt,Warehouse,B2,5,kg\r\n");
    }

    [Test]
    public async Task An_items_file_says_which_of_its_units_each_is_counted_in()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await UseCase<IUnitOfMeasureEditor>(admin).SaveAsync(
            new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk"), new UnitOfMeasureDetail(0, "tray", "tr")], [], []), Cancellation);
        var transfer = UseCase<IDataTransfer>(admin);

        var imported = await transfer.ImportAsync(new(DataKind.Items,
            "Name,Standard Unit,Purchasing Unit,Purchasing Factor,Issuing Unit,Issuing Factor,Counting Unit\r\n"
            + "Eggs,kg,sk,25,tr,2,tray\r\nFlour,kg,sk,25,,,SK\r\nSalt,kg,sk,25,,,kg\r\nSugar,kg,sk,25,,,\r\nYeast,kg,sk,25,,,tr\r\n"), Cancellation);
        await transfer.ImportAsync(new(DataKind.Items, "Name,Remarks\r\nFlour,Kept dry\r\n"), Cancellation);
        var exported = await transfer.ExportAsync(DataKind.Items, Cancellation);

        imported.Problems.Should().Equal("Line 6: Counting Unit must be the item's standard, purchasing or issuing unit.");
        exported.Text.Split("\r\n")[0].Should().Contain("Issuing Factor,Counting Unit,Reorder Point");
        exported.Text.Should().Contain("Eggs,,,Stocked,kg,sk,25,tr,2,tr,").And.Contain("Flour,,,Stocked,kg,sk,25,,,sk,", "a file with no such column leaves it")
            .And.Contain("Salt,,,Stocked,kg,sk,25,,,,").And.Contain("Sugar,,,Stocked,kg,sk,25,,,,");
    }
}
