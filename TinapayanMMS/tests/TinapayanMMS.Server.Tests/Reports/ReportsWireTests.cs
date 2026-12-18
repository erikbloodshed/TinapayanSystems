using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.Reports;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Server.Tests.Reports;

/// <summary>The reports and Settings → Import and Export over the wire: days in the address, CSV in the body, the rights as the server checks them.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ReportsWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    public async Task Opening_stock_imported_as_CSV_shows_in_every_report()
    {
        await SeedUserAsync("admin", isAdministrator: true);
        await SeedUserAsync("clerk", rights: [Right(AccessArea.Reports)]);
        using var office = NewPc();
        await On<ISignIn>(office).SignInAsync(new SignInRequest("admin", TestPassword, "OFFICE"), Cancellation);
        using var store = NewPc();
        await On<ISignIn>(store).SignInAsync(new SignInRequest("clerk", TestPassword, "STORE"), Cancellation);
        await On<IUnitOfMeasureEditor>(office).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var data = On<IDataTransfer>(office);
        await data.ImportAsync(new(DataKind.Items, "Name,Standard Unit,Reorder Point,Tracks Expiry\r\n\"Flour, bread\",kg,80,Yes\r\n"), Cancellation);
        var expiry = today.AddDays(5).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var opening = await data.ImportAsync(new(DataKind.Stock, $"Item,Lot,Expiry,Location,Sublocation,Quantity\r\n\"Flour, bread\",L1,{expiry},Warehouse,A1,40\r\n"), Cancellation);
        var reports = On<IReportQueries>(store);
        var item = (await reports.ItemsAsync(Cancellation)).Single();

        var onHand = await reports.StockOnHandAsync(today, Cancellation);
        var card = await reports.StockCardAsync(item.Id, today, today, Cancellation);
        var low = await reports.LowStockAsync(Cancellation);
        var expiring = await reports.ExpiringAsync(Cancellation);
        var exported = await data.ExportAsync(DataKind.Items, Cancellation);
        var clerkExport = () => On<IDataTransfer>(store).ExportAsync(DataKind.Stock, Cancellation);

        opening.FormNumber.Should().Be($"ADJ-{today.Year}-0001");
        onHand.Single().Should().Match<StockOnHandRow>(r => r.Item == "Flour, bread" && r.Place == "Warehouse/A1" && r.Quantity == 40m);
        card.Lines.Single().Should().Match<StockCardRow>(l => l.Type == StockMovementType.Opening && l.What == "Opening" && l.Balance == 40m && l.FormNumber == $"ADJ-{today.Year}-0001");
        low.Single().OnHand.Should().Be(40m);
        expiring.Single().Should().Match<ExpiringRow>(e => e.DaysLeft == 5 && e.StateText == "Near expiry");
        (await reports.ConsumptionAsync(today, today, Cancellation)).Should().BeEmpty();
        (await reports.PurchaseOrderStatusAsync(Cancellation)).Should().BeEmpty();
        exported.Text.Should().Contain("\"Flour, bread\",");
        await clerkExport.Should().ThrowAsync<NoRightException>();
    }
}
