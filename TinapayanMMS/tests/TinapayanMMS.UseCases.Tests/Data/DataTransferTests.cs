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
            Code,Name,Standard Unit,Purchasing Unit,Purchasing Factor,Reorder Point,Preferred Supplier,Tracks Expiry,Default Location,Default Sublocation,Net Weight,Length
            F1,Flour,kg,sk,25,80,Mills Co,Yes,Warehouse,A1,,
            S1,Sugar,kilogram,,,,,No,,,0.5 kg,12in
            ,Salt,,,,,,,,,,
            F9,Yeast,kg,,,,Nobody,,,,,
            T1,Milk,kg,,,,,,,,360,
            """), Cancellation);

        var items = await transfer.ExportAsync(DataKind.Items, Cancellation);
        var suppliers = await transfer.ExportAsync(DataKind.Suppliers, Cancellation);
        var changed = items.Text.Replace("Flour,", "Bread Flour,", StringComparison.Ordinal);
        var again = await transfer.ImportAsync(new(DataKind.Items, changed), Cancellation);
        var flour = (await UseCase<IItemQueries>(admin).ListAsync(Cancellation)).Single(i => i.Code == "F1");
        var notAdmin = () => UseCase<IDataTransfer>(keeper).ExportAsync(DataKind.Items, Cancellation);

        imported.Problems.Should().Equal("Line 4: Salt is new, so name its Standard Unit.", "Line 5: There's no supplier Nobody.",
            "Line 6: Net Weight is a number and its unit (g, kg), as in 360 g, not 360.");
        (imported.Added, imported.Updated).Should().Be((2, 0));
        items.Text.Should().StartWith("Code,Name,Description,Category,Standard Unit,").And.Contain("F1,Flour,,,kg,sk,25,,,80,,Mills Co,Warehouse,A1,Yes,,,,,,,Yes").And.Contain(",No,,0.5 kg,12 in,,,,Yes");
        supplied.Problems.Should().Equal("Line 3: There's no taxing scheme Sales Tax. Add it in Settings → Taxing Schemes first.");
        suppliers.Text.Should().StartWith("Name,Contact Person,Phone,Email,Address,TIN,Terms,Lead Time Days,Taxing Scheme,").And.Contain("Mills Co,,0917,,,,,3,VAT,,Yes");
        (again.Added, again.Updated, again.Problems.Count).Should().Be((0, 2, 0));
        (await UseCase<IItemQueries>(admin).GetAsync(flour.Id, Cancellation)).Should().Match<ItemDetail>(
            i => i.Name == "Bread Flour" && i.PurchasingFactor == 25m && i.ReorderPoint == 80m && i.TracksExpiry && i.DefaultSublocation == "A1");
        var sugar = (await UseCase<IItemQueries>(admin).ListAsync(Cancellation)).Single(i => i.Code == "S1");
        (await UseCase<IItemQueries>(admin).GetAsync(sugar.Id, Cancellation)).Measurements.Should().Be(
            new ItemMeasurements { NetWeight = 0.5m, NetWeightUnit = WeightUnit.Kilogram, Length = 12m, LengthUnit = LengthUnit.Inch });
        await transfer.ImportAsync(new(DataKind.Items, "Code,Name,Standard Unit\r\nS1,Sugar,sk\r\n"), Cancellation);
        (await UseCase<IItemQueries>(admin).GetAsync(sugar.Id, Cancellation)).Measurements.Should().Be(ItemMeasurements.None, "a sack isn't what a kilogram of it measured");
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
        await transfer.ImportAsync(new(DataKind.Items, "Code,Name,Standard Unit\r\nF1,Flour,kg\r\nS1,Sugar,kg\r\n"), Cancellation);
        const string Header = "Supplier,Code,Item,Supplier's Code,Pack Unit,Pack Factor,Last Price,Lead Time Days\r\n";

        var first = await transfer.ImportAsync(new(DataKind.Catalog, Header + "Mills Co,F1,,MF-25,sk,25,1250,3\r\nSugar Hub,,Sugar,SH-1,kg,1,80,\r\nNobody,F1,,,,,,\r\n,S1,,,,,,\r\n"), Cancellation);
        var changed = await transfer.ImportAsync(new(DataKind.Catalog, "Supplier,Code,Last Price\r\nMills Co,F1,1300\r\nSugar Hub,F1,1290\r\n"), Cancellation);
        var exported = await transfer.ExportAsync(DataKind.Catalog, Cancellation);

        (first.Added, first.Updated).Should().Be((2, 0));
        first.Problems.Should().Equal("Line 4: There's no supplier Nobody.", "Line 5: Supplier is empty, or the file has no Supplier column.");
        (changed.Added, changed.Updated, changed.Problems.Count).Should().Be((1, 1, 0));
        exported.Text.Should().Be(Header + "Mills Co,F1,Flour,MF-25,sk,25,1300,3\r\nSugar Hub,F1,Flour,,,,1290,\r\nSugar Hub,S1,Sugar,SH-1,kg,1,80,\r\n");
    }

    [Test]
    public async Task Opening_stock_is_posted_as_one_adjustment_only_once_every_line_reads_right()
    {
        using var admin = UseCasesAs(await SeedUserAsync("admin", isAdministrator: true));
        await UseCase<IUnitOfMeasureEditor>(admin).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var transfer = UseCase<IDataTransfer>(admin);
        await transfer.ImportAsync(new(DataKind.Items, "Code,Name,Standard Unit,Purchasing Unit,Purchasing Factor,Tracks Expiry\r\nF1,Flour,kg,sk,25,Yes\r\nS1,Salt,kg,,,No\r\n"), Cancellation);
        const string Header = "Code,Item,Lot,Expiry,Location,Sublocation,Quantity,Unit\r\n";

        var refused = await transfer.ImportAsync(new(DataKind.Stock, Header + "F1,,L1,2027-03-01,Warehouse,A1,3,sk\r\nF1,,L2,,Warehouse,A1,10,\r\n,Salt,,,Attic,,5,\r\n"), Cancellation);
        var stockAfterRefusal = await UseCase<IStockQueries>(admin).GetItemStockAsync(1, Cancellation);
        var posted = await transfer.ImportAsync(new(DataKind.Stock, Header + "F1,,L1,2027-03-01,Warehouse,A1,3,sk\r\n,Salt,,,Warehouse,B2,5,kg\r\n"), Cancellation);
        var exported = await transfer.ExportAsync(DataKind.Stock, Cancellation);
        var adjustment = (await UseCase<IStockAdjustmentQueries>(admin).ListAsync(AdjustmentKind.Adjustment, Cancellation)).Single();

        refused.Problems.Should().Equal(
            "Line 3: Flour tracks expiry, so give the lot's Expiry.", "Line 4: There's no location Attic.", "Nothing was posted: put the lines right and import the file again.");
        (refused.Added, stockAfterRefusal.Total).Should().Be((0, 0m));
        (posted.Added, posted.FormNumber, posted.Problems.Count).Should().Be((2, $"ADJ-{DateTime.Now.Year}-0001", 0));
        (adjustment.Number, adjustment.Status).Should().Be(($"ADJ-{DateTime.Now.Year}-0001", AdjustmentStatus.Posted));
        exported.Text.Should().Be(Header + "F1,Flour,L1,2027-03-01,Warehouse,A1,75,kg\r\nS1,Salt,OPENING,,Warehouse,B2,5,kg\r\n");
    }
}
