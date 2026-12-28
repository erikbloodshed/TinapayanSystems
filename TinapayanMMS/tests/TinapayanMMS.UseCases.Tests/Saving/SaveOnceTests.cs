using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Saving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.StockReturns;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Saving;

/// <summary>A new record's save sent again as its answer was lost (docs/adr/0054): the record is made, and its stock moved, once.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SaveOnceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    [Arguments("a material transfer saved", 100)]
    [Arguments("a material transfer transferred", 90)]
    [Arguments("a return saved", 100)]
    [Arguments("a return returned", 90)]
    [Arguments("wastage saved", 100)]
    [Arguments("wastage posted", 90)]
    [Arguments("a stock transfer saved", 100)]
    [Arguments("a stock transfer posted", 100)]
    [Arguments("a count sheet saved", 100)]
    [Arguments("a count sheet completed", 90)]
    [Arguments("a purchase order saved", 100)]
    [Arguments("orders made from Reorder Stock", 100)]
    public async Task Sent_twice_it_is_made_once(string what, int left)
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        var key = Guid.NewGuid();
        var before = await RecordsAsync();

        var first = await SendAsync(w, what, key, 10m);
        var again = await SendAsync(w, what, key, 10m);
        var changed = () => SendAsync(w, what, key, 9m);

        again.Should().Be(first);
        (await changed.Should().ThrowAsync<SavedSinceException>()).Which.Message.Should().Be(
            what.StartsWith("orders", StringComparison.Ordinal) ? PurchaseOrderEditor.OrderedSinceText : SaveOnce.ChangedSinceText);
        (await RecordsAsync()).Should().Be(before + 1);
        (await OnHandAsync(w)).Should().Be(left);

        (await SendAsync(w, what, Guid.NewGuid(), 10m)).Should().NotBe(first, "another form's is another record, like it or not");
    }

    [Test]
    public async Task A_draft_saved_and_then_transferred_with_the_same_key_is_refused_not_left_a_draft_unsaid()
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        var key = Guid.NewGuid();
        await SendAsync(w, "a material transfer saved", key, 10m);

        var transfer = () => SendAsync(w, "a material transfer transferred", key, 10m);

        await transfer.Should().ThrowAsync<SavedSinceException>().WithMessage(SaveOnce.ChangedSinceText);
        (await OnHandAsync(w)).Should().Be(100m);
    }

    [Test]
    public async Task One_deleted_since_or_refused_the_first_time_is_saved_as_it_is_now()
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        var key = Guid.NewGuid();

        var refused = () => SendAsync(w, "a material transfer transferred", key, 0m);
        await refused.Should().ThrowAsync<BusinessRuleException>();
        var first = await SendAsync(w, "a material transfer saved", key, 10m);
        await UseCase<IMaterialTransferEditor>(admin).DeleteAsync(
            new MaterialTransferStep(first, (await UseCase<IMaterialTransferQueries>(admin).GetAsync(first, Cancellation)).UpdatedAt), Cancellation);
        var anew = await SendAsync(w, "a material transfer transferred", key, 20m);

        anew.Should().NotBe(first);
        (await SendAsync(w, "a material transfer transferred", key, 20m)).Should().Be(anew);
        (await OnHandAsync(w)).Should().Be(80m);
    }

    [Test]
    public async Task Sent_again_while_the_first_is_still_being_saved_it_waits_and_is_told_the_same()
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        using var other = UseCasesAs(w.User);
        var key = Guid.NewGuid();

        var made = await Task.WhenAll(new[] { admin, other }.Select(server => Task.Run(() => SendAsync(w with { Admin = server }, "a material transfer transferred", key, 10m))));

        made.Distinct().Should().ContainSingle();
        (await OnHandAsync(w)).Should().Be(90m);
    }

    [Test]
    public async Task Opening_stock_imported_again_as_its_answer_was_lost_is_posted_once()
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        var file = new DataImportRequest(DataKind.Stock, "Item,Location,Sublocation,Quantity,Unit\r\nFlour,Warehouse,B2,5,kg\r\n", Guid.NewGuid());

        var first = await UseCase<IDataTransfer>(admin).ImportAsync(file, Cancellation);
        var again = await UseCase<IDataTransfer>(admin).ImportAsync(file, Cancellation);

        again.Should().BeEquivalentTo(first);
        (await OnHandAsync(w)).Should().Be(105m);
        await UseCase<IDataTransfer>(admin).ImportAsync(file with { SaveKey = Guid.NewGuid() }, Cancellation);
        (await OnHandAsync(w)).Should().Be(110m, "the same file imported a second time on purpose is posted again");
    }

    [Test]
    public async Task Opening_stock_sent_again_is_told_it_was_posted_though_its_item_was_renamed_since_and_another_file_is_refused()
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        var file = new DataImportRequest(DataKind.Stock, "Item,Location,Sublocation,Quantity,Unit\r\nFlour,Warehouse,B2,5,kg\r\n", Guid.NewGuid());
        var first = await UseCase<IDataTransfer>(admin).ImportAsync(file, Cancellation);
        var flour = await UseCase<IItemQueries>(admin).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(admin).SaveAsync(new ItemSaveRequest(flour with { Name = "Bread Flour" }, flour.UpdatedAt), Cancellation);

        var again = await UseCase<IDataTransfer>(admin).ImportAsync(file, Cancellation);
        var another = () => UseCase<IDataTransfer>(admin).ImportAsync(file with { Csv = file.Csv.Replace(",5,", ",6,", StringComparison.Ordinal) }, Cancellation);

        again.Should().BeEquivalentTo(first);
        await another.Should().ThrowAsync<SavedSinceException>().WithMessage(OpeningStock.PostedSinceText);
        (await OnHandAsync(w)).Should().Be(105m);
    }

    [Test]
    public async Task A_transfer_and_a_return_reopened_since_arent_told_as_done()
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        var (transferKey, returnKey) = (Guid.NewGuid(), Guid.NewGuid());
        var transfer = await SendAsync(w, "a material transfer transferred", transferKey, 10m);
        await UseCase<IMaterialTransferEditor>(admin).ReopenAsync(
            new MaterialTransferStep(transfer, (await UseCase<IMaterialTransferQueries>(admin).GetAsync(transfer, Cancellation)).UpdatedAt), Cancellation);
        var back = await SendAsync(w, "a return returned", returnKey, 10m);
        await UseCase<IStockReturnEditor>(admin).ReopenAsync(
            new StockReturnStep(back, (await UseCase<IStockReturnQueries>(admin).GetAsync(back, Cancellation)).UpdatedAt), Cancellation);

        var transferAgain = () => SendAsync(w, "a material transfer transferred", transferKey, 10m);
        var returnAgain = () => SendAsync(w, "a return returned", returnKey, 10m);

        await transferAgain.Should().ThrowAsync<SavedSinceException>().WithMessage(SaveOnce.MovedOnText);
        await returnAgain.Should().ThrowAsync<SavedSinceException>().WithMessage(SaveOnce.MovedOnText);
        (await OnHandAsync(w)).Should().Be(80m);
    }

    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Orders_made_from_Reorder_Stock_and_cancelled_or_deleted_since_arent_told_as_made(bool deleted)
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        var key = Guid.NewGuid();
        var id = await SendAsync(w, "orders made from Reorder Stock", key, 10m);
        var step = new PurchaseOrderStep(id, (await UseCase<IPurchaseOrderQueries>(admin).GetAsync(id, Cancellation)).UpdatedAt, "Not needed");
        await (deleted ? UseCase<IPurchaseOrderEditor>(admin).DeleteAsync(step, Cancellation) : UseCase<IPurchaseOrderEditor>(admin).CancelAsync(step, Cancellation));

        var again = () => SendAsync(w, "orders made from Reorder Stock", key, 10m);

        await again.Should().ThrowAsync<SavedSinceException>().WithMessage(PurchaseOrderEditor.OrdersMovedOnText);
    }

    [Test]
    public async Task A_key_is_let_go_of_after_its_days_as_another_is_kept()
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        await SendAsync(w, "a material transfer saved", Guid.NewGuid(), 10m);
        var recent = Guid.NewGuid();
        await SendAsync(w, "a material transfer saved", recent, 10m);
        await using (var db = CreateDbContext())
        {
            await db.SaveKeys.Where(k => k.Key != recent).ExecuteUpdateAsync(
                set => set.SetProperty(k => k.SavedAt, k => k.SavedAt.AddDays(-SaveKey.KeptDays - 1)), Cancellation);
        }

        var last = Guid.NewGuid();
        await SendAsync(w, "a material transfer saved", last, 10m);

        await using var after = CreateDbContext();
        (await after.SaveKeys.Select(k => k.Key).ToListAsync(Cancellation)).Should().BeEquivalentTo([recent, last]);
    }

    // The id a save told; of several, the first.
    private static async Task<int> SendAsync(World w, string what, Guid key, decimal kilos)
    {
        var transfer = new MaterialTransferSaveRequest(
            new MaterialTransferDetail(0, string.Empty, MaterialTransferStatus.Draft, Today, w.Production, Location.WarehouseId, null, null, 0, null, null,
                [new IssuedLineDetail(0, w.Flour, w.Kg, kilos, Location.WarehouseId, "A1", Today)]), null, key);
        var back = new StockReturnSaveRequest(
            new StockReturnDetail(0, string.Empty, ReturnDirection.ToSupplier, ReturnStatus.Draft, Today, w.Mills, null, null, null, 0, null, null,
                [new StockReturnLineDetail(0, w.CameLine, null, kilos, Location.WarehouseId, "A1", Today, "Wet")]), null, key);
        var wastage = new StockAdjustmentSaveRequest(
            new StockAdjustmentDetail(0, AdjustmentKind.Wastage, null, AdjustmentStatus.Draft, Today, null, null, 0, null, null, null, null,
                [new StockAdjustmentLineDetail(w.Flour, Location.WarehouseId, "A1", 0m, -kilos, WastageReason.Damaged)]), null, key);
        var moved = new StockTransferSaveRequest(
            new StockTransferDetail(0, null, ReceiptStatus.Draft, Today, null, null, null, null,
                [new StockTransferLineDetail(w.Flour, Location.WarehouseId, "A1", w.Chiller, "C1", kilos)]), null, key);
        var count = new CountSheetSaveRequest(
            new CountSheetDetail(0, null, CountSheetStatus.InProgress, Today, $"Counted for {kilos}", null, null, null, null, null,
                [new CountSheetLineDetail(w.Flour, Location.WarehouseId, "A1", 100m, 100m - kilos)]), null, key);
        var order = new PurchaseOrderSaveRequest(
            new PurchaseOrderDetail(0, null, PurchaseOrderStatus.Placed, Today, w.Mills, null, null, null, 0, null, null,
                [new PurchaseOrderLineDetail(0, w.Flour, w.Kg, kilos, 50m)]), null, key);
        return what switch
        {
            "a material transfer saved" => await UseCase<IMaterialTransferEditor>(w.Admin).SaveAsync(transfer, Cancellation),
            "a material transfer transferred" => await UseCase<IMaterialTransferEditor>(w.Admin).TransferAsync(transfer, Cancellation),
            "a return saved" => await UseCase<IStockReturnEditor>(w.Admin).SaveAsync(back, Cancellation),
            "a return returned" => await UseCase<IStockReturnEditor>(w.Admin).ReturnAsync(back, Cancellation),
            "wastage saved" => await UseCase<IStockAdjustmentEditor>(w.Admin).SaveAsync(wastage, Cancellation),
            "wastage posted" => await UseCase<IStockAdjustmentEditor>(w.Admin).PostAsync(wastage, Cancellation),
            "a stock transfer saved" => await UseCase<IStockTransferEditor>(w.Admin).SaveAsync(moved, Cancellation),
            "a stock transfer posted" => await UseCase<IStockTransferEditor>(w.Admin).PostAsync(moved, Cancellation),
            "a count sheet saved" => await UseCase<ICountSheetEditor>(w.Admin).SaveAsync(count, Cancellation),
            "a count sheet completed" => await UseCase<ICountSheetEditor>(w.Admin).CompleteAsync(count, Cancellation),
            "a purchase order saved" => await UseCase<IPurchaseOrderEditor>(w.Admin).SaveAsync(order, Cancellation),
            _ => (await UseCase<IPurchaseOrderEditor>(w.Admin).MakeOrdersAsync(new([new MakeOrderLine(w.Flour, w.Mills, w.Kg, kilos, 50m)], key), Cancellation)).Single(),
        };
    }

    private static async Task<decimal> OnHandAsync(World w) => (await UseCase<IStockQueries>(w.Admin).GetItemStockAsync(w.Flour, Cancellation)).Total;

    private async Task<int> RecordsAsync()
    {
        await using var db = CreateDbContext();
        return await db.MaterialTransfers.CountAsync(Cancellation) + await db.StockReturns.CountAsync(Cancellation) + await db.StockAdjustments.CountAsync(Cancellation)
            + await db.StockTransfers.CountAsync(Cancellation) + await db.CountSheets.CountAsync(Cancellation) + await db.PurchaseOrders.CountAsync(Cancellation);
    }

    private sealed record World(ServiceProvider Admin, User User, int Kg, int Flour, int Mills, int Chiller, int Production, int CameLine);

    // 100 kg of flour, come from the mill.
    private async Task<World> WorldAsync()
    {
        var user = await SeedUserAsync("admin", isAdministrator: true);
        var admin = UseCasesAs(user);
        await UseCase<IUnitOfMeasureEditor>(admin).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(admin).GetAllAsync(Cancellation)).Single().Id;
        await UseCase<ILocationEditor>(admin).SaveAsync(new([new LocationDetail(0, "Chiller", true, ["C1"])], [], []), Cancellation);
        var chiller = (await UseCase<ILocationEditor>(admin).GetAllAsync(Cancellation)).Single(l => l.Name == "Chiller").Id;
        var mills = await UseCase<ISupplierEditor>(admin).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(admin).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, null, null, null, null, null, null, null, null, Location.WarehouseId, "A1", null, true, null, null, []), null), Cancellation);
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(admin), mills, Today, Came(flour, kg, 100m, Location.WarehouseId, "A1"));
        var came = (await UseCase<IStockReturnQueries>(admin).SourcesAsync(ReturnDirection.ToSupplier, mills, Cancellation)).Single().SourceLineId;
        return new World(admin, user, kg, flour, mills, chiller, await SeedDepartmentAsync("Production"), came);
    }
}
