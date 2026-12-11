using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Server.Tests.Receiving;

/// <summary>Receiving and an item's stock over the wire: each method's round trip.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ReceiptWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    public async Task A_receipt_goes_over_the_wire_from_draft_to_posted_and_its_stock_comes_back()
    {
        await SeedUserAsync("keeper", rights: [Right(AccessArea.Items, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Receiving, edit: true)]);
        using var pc = NewPc();
        await On<ISignIn>(pc).SignInAsync(new SignInRequest("keeper", TestPassword, "PC"), Cancellation);
        await On<IUnitOfMeasureEditor>(pc).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await On<IUnitOfMeasureEditor>(pc).GetAllAsync(Cancellation)).Single().Id;
        var mills = await On<ISupplierEditor>(pc).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var sugar = await On<IItemEditor>(pc).SaveAsync(
            new ItemSaveRequest(new(0, "S1", "Sugar", null, null, kg, null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null, []), null), Cancellation);
        var receipt = new ReceiptDetail(0, null, ReceiptStatus.Draft, new DateOnly(2026, 12, 9), mills, "DR-1", null, null, null, null,
            [new ReceiptLineDetail(sugar, kg, 10.25m, "L9", null, Location.WarehouseId, "C3", 4.5m, false, null)]);

        (await On<IReceiptQueries>(pc).GetChoicesAsync(Cancellation)).Items.Single().Name.Should().Be("Sugar");
        var draft = await On<IReceiptEditor>(pc).SaveAsync(new ReceiptSaveRequest(receipt, null), Cancellation);
        await On<IReceiptEditor>(pc).DeleteAsync(draft, Cancellation);
        var id = await On<IReceiptEditor>(pc).PostAsync(new ReceiptSaveRequest(receipt, null), Cancellation);

        (await On<IReceiptQueries>(pc).ListAsync(Cancellation)).Single().Should().Match<ReceiptSummary>(r => r.Id == id && r.Number == "RR-2026-0001" && r.Supplier == "Mills Co");
        (await On<IReceiptQueries>(pc).GetAsync(id, Cancellation)).Lines.Single().Temperature.Should().Be(4.5m);
        (await On<IStockQueries>(pc).GetItemStockAsync(sugar, Cancellation)).Lots.Single().Should().Match<StockLotLine>(l => l.Place == "Warehouse/C3" && l.Quantity == 10.25m);
        (await On<IStockQueries>(pc).GetStockCardAsync(sugar, Cancellation)).Single().Balance.Should().Be(10.25m);
        var gone = () => On<IReceiptQueries>(pc).GetAsync(draft, Cancellation);
        await gone.Should().ThrowAsync<BusinessRuleException>();
    }
}
