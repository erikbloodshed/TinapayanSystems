using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Reports;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockReturns;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.StockReturns;

/// <summary>
/// Returns (docs/adr/0050), to a supplier or to storage: saved as drafts that move no stock, numbered RTN; Return moves
/// their lines and locks them; Reopen unlocks them, and the next Return moves only what changed.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StockReturnEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    public async Task Save_numbers_a_new_return_by_its_years_series_and_moves_no_stock()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var came = await ReceiveAsync(w, 50m);

        var first = await Editor(w).SaveAsync(ToMills(w, Back(came, 10m)), Cancellation);
        var nextYear = await Editor(w).SaveAsync(ToMills(w, Back(came, 5m)) with { Return = ToMills(w, Back(came, 5m)).Return with { ReturnedOn = new(2027, 1, 4) } }, Cancellation);

        (await Get(w, first)).Should().Match<StockReturnDetail>(r => r.Number == "RTN-2026-0001" && r.Status == ReturnStatus.Draft);
        (await Get(w, nextYear)).Number.Should().Be("RTN-2027-0001");
        (await OnHandAsync(w)).Should().Be(50m);
        (await UseCase<IStockReturnQueries>(keeper).ListAsync(Cancellation))
            .Should().OnlyContain(r => r.Waits && r.Party == "Mills Co" && r.Direction == ReturnDirection.ToSupplier);
    }

    [Test]
    public async Task A_quantity_that_rounds_to_0_is_refused_not_saved_as_0()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var came = await ReceiveAsync(w, 50m);

        var save = () => Editor(w).SaveAsync(ToMills(w, Back(came, 0.00004m)), Cancellation);

        await save.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: type how much goes back, above 0.");
    }

    [Test]
    public async Task Return_to_the_supplier_takes_the_goods_out_counts_on_the_order_and_locks_it()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var came = await ReceiveAsync(w, 50m);
        var changes = keeper.GetRequiredService<RecordedChanges>();
        var before = changes.Published.Count;

        var id = await Editor(w).ReturnAsync(ToMills(w, Back(came, 20m)), Cancellation);
        var returned = await Get(w, id);
        var save = () => Editor(w).SaveAsync(new(returned, returned.UpdatedAt), Cancellation);
        var again = () => Editor(w).ReturnAsync(new(returned, returned.UpdatedAt), Cancellation);

        (returned.Status, returned.Lines.Single().SettledStandardQuantity).Should().Be((ReturnStatus.Returned, 20m));
        (await OnHandAsync(w)).Should().Be(30m);
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation)).Where(c => c.Type == StockMovementType.SupplierReturn)
            .Select(c => (c.FormNumber, c.Out)).Should().Equal(("RTN-2026-0001", 20m));
        (await UseCase<IReportQueries>(keeper).PurchaseOrderStatusAsync(new(2000, 1, 1), new(2100, 1, 1), Cancellation)).Single()
            .Should().Match<OrderStatusRow>(r => r.Received == 50m && r.Returned == 20m);
        changes.Published.Skip(before).Should().Contain([(ChangeArea.Returns, id), (ChangeArea.PurchaseOrders, came.FormId), (ChangeArea.Stock, 0), (ChangeArea.Items, w.Flour)]);
        await save.Should().ThrowAsync<BusinessRuleException>().WithMessage("RTN-2026-0001 is returned, so it doesn't change: reopen it first.");
        await again.Should().ThrowAsync<BusinessRuleException>().WithMessage("RTN-2026-0001 is returned, so it doesn't change: reopen it first.");
    }

    [Test]
    public async Task No_more_goes_back_of_a_line_than_came_on_it_less_what_other_returns_took()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var came = await ReceiveAsync(w, 50m);
        await Editor(w).ReturnAsync(ToMills(w, Back(came, 30m)), Cancellation);

        var tooMuch = () => Editor(w).ReturnAsync(ToMills(w, Back(came, 25m)), Cancellation);

        await tooMuch.Should().ThrowAsync<BusinessRuleException>()
            .WithMessage($"Line 1: only 20 of {came.FormNumber}'s line is left to take back, with what went on RTN-2026-0001.");
        (await OnHandAsync(w)).Should().Be(20m);
        (await UseCase<IStockReturnQueries>(keeper).SourcesAsync(ReturnDirection.ToSupplier, w.Mills, Cancellation)).Single()
            .Should().Match<ReturnSourceLine>(s => s.Quantity == 50m && s.Returned == 30m && s.FormId == came.FormId);
    }

    [Test]
    public async Task After_a_reopen_Return_moves_only_what_changed_and_a_line_taken_off_comes_back()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var came = await ReceiveAsync(w, 50m);
        var id = await Editor(w).ReturnAsync(ToMills(w, Back(came, 10m), Back(came, 5m)), Cancellation);

        var reopened = await ReopenAsync(w, id);
        (reopened.Status, await OnHandAsync(w)).Should().Be((ReturnStatus.Draft, 35m), "reopening moves no stock");
        await Editor(w).ReturnAsync(new(reopened with { Lines = [reopened.Lines[0] with { Quantity = 4m }] }, reopened.UpdatedAt), Cancellation);

        (await OnHandAsync(w)).Should().Be(46m, "6 kg of the first line and the 5 of the one taken off came back");
        (await Get(w, id)).Lines.Single().SettledStandardQuantity.Should().Be(4m);
        (await UseCase<IReportQueries>(keeper).PurchaseOrderStatusAsync(new(2000, 1, 1), new(2100, 1, 1), Cancellation)).Single().Returned.Should().Be(4m);
    }

    [Test]
    public async Task Return_to_storage_brings_a_transfer_back_into_stock_and_counts_against_the_departments_use()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, 50m);
        var transfer = await UseCase<IMaterialTransferEditor>(keeper).TransferAsync(new(new MaterialTransferDetail(
            0, string.Empty, MaterialTransferStatus.Draft, Today, w.Production, Location.WarehouseId, "PS-12", null, null, 0, null, null,
            [new IssuedLineDetail(0, w.Flour, w.Kg, 20m, Location.WarehouseId, "A1", Today)]), null), Cancellation);
        var issued = (await UseCase<IStockReturnQueries>(keeper).SourcesAsync(ReturnDirection.ToStorage, w.Production, Cancellation)).Single();

        var tooMuch = () => Editor(w).ReturnAsync(FromProduction(w, issued, 25m), Cancellation);
        await tooMuch.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: only 20 of MT-2026-0001's line is left to take back.");
        var id = await Editor(w).ReturnAsync(FromProduction(w, issued, 6m), Cancellation);

        (await OnHandAsync(w)).Should().Be(36m);
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation)).Where(c => c.Type == StockMovementType.StoresReturn)
            .Select(c => (c.FormNumber, c.Department, c.In)).Should().Equal(("RTN-2026-0001", "Production", 6m));
        (await UseCase<IReportQueries>(keeper).ConsumptionAsync(new(2000, 1, 1), new(2100, 1, 1), Cancellation)).Single()
            .Should().Match<ConsumptionRow>(r => r.Released == 20m && r.Returned == 6m && r.Consumed == 14m);

        // The transfer's line can't come down under what came back of it.
        var mt = await UseCase<IMaterialTransferQueries>(keeper).GetAsync(transfer, Cancellation);
        await UseCase<IMaterialTransferEditor>(keeper).ReopenAsync(new(transfer, mt.UpdatedAt), Cancellation);
        mt = await UseCase<IMaterialTransferQueries>(keeper).GetAsync(transfer, Cancellation);
        var lowered = () => UseCase<IMaterialTransferEditor>(keeper).TransferAsync(
            new(mt with { Lines = [mt.Lines.Single() with { Quantity = 5m }] }, mt.UpdatedAt), Cancellation);
        await lowered.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1 can't come down to less than came back of it on RTN-2026-0001: lower the return first.");
        (await Get(w, id)).Status.Should().Be(ReturnStatus.Returned);
    }

    [Test]
    public async Task A_transfer_line_taken_off_a_reopened_transfer_still_comes_back_until_the_next_Transfer_and_that_Transfer_waits_for_the_return()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, 50m);
        var transfers = UseCase<IMaterialTransferEditor>(keeper);
        var transfer = await transfers.TransferAsync(new(new MaterialTransferDetail(
            0, string.Empty, MaterialTransferStatus.Draft, Today, w.Production, Location.WarehouseId, "PS-12", null, null, 0, null, null,
            [new IssuedLineDetail(0, w.Flour, w.Kg, 5m, Location.WarehouseId, "A1", Today)]), null), Cancellation);
        var issued = (await UseCase<IStockReturnQueries>(keeper).SourcesAsync(ReturnDirection.ToStorage, w.Production, Cancellation)).Single();
        var id = await Editor(w).ReturnAsync(FromProduction(w, issued, 2m), Cancellation);
        var mt = await UseCase<IMaterialTransferQueries>(keeper).GetAsync(transfer, Cancellation);
        await transfers.ReopenAsync(new(transfer, mt.UpdatedAt), Cancellation);
        mt = await UseCase<IMaterialTransferQueries>(keeper).GetAsync(transfer, Cancellation);
        await transfers.SaveAsync(new(mt with { Lines = [] }, mt.UpdatedAt), Cancellation);

        var reopened = await ReopenAsync(w, id);
        await Editor(w).ReturnAsync(new(reopened with { Lines = [reopened.Lines.Single() with { Quantity = 3m }] }, reopened.UpdatedAt), Cancellation);
        mt = await UseCase<IMaterialTransferQueries>(keeper).GetAsync(transfer, Cancellation);
        var takenOff = () => transfers.TransferAsync(new(mt, mt.UpdatedAt), Cancellation);

        (await OnHandAsync(w)).Should().Be(48m, "the 5 kg went, and 3 came back");
        await takenOff.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1 is on RTN-2026-0001: take it off there first.");
    }

    [Test]
    public async Task Where_a_return_goes_stays_once_it_has_moved_stock_and_only_a_draft_that_never_did_is_deleted()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var came = await ReceiveAsync(w, 50m);
        var draft = await Editor(w).SaveAsync(ToMills(w, Back(came, 5m)), Cancellation);
        var id = await Editor(w).ReturnAsync(ToMills(w, Back(came, 5m)), Cancellation);
        var reopened = await ReopenAsync(w, id);
        var bakers = await UseCase<ISupplierEditor>(keeper).SaveAsync(
            new SupplierSaveRequest(new(0, "Bakers Supply", null, null, null, null, null, null, null, null, true, null), null), Cancellation);

        var moved = () => Editor(w).SaveAsync(new(reopened with { SupplierId = bakers }, reopened.UpdatedAt), Cancellation);
        var deleted = async () => await Editor(w).DeleteAsync(new(id, (await Get(w, id)).UpdatedAt), Cancellation);

        await moved.Should().ThrowAsync<BusinessRuleException>().WithMessage("RTN-2026-0002 has moved stock, so where it goes, and who to, stay.");
        await deleted.Should().ThrowAsync<BusinessRuleException>().WithMessage("RTN-2026-0002 has moved stock, so it's kept.*");
        await Editor(w).DeleteAsync(new(draft, (await Get(w, draft)).UpdatedAt), Cancellation);
        (await UseCase<IStockReturnQueries>(keeper).ListAsync(Cancellation)).Select(r => r.Number).Should().Equal("RTN-2026-0002");
    }

    [Test]
    public async Task A_return_opened_before_it_was_saved_elsewhere_isnt_saved_over_it()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var came = await ReceiveAsync(w, 50m);
        var id = await Editor(w).SaveAsync(ToMills(w, Back(came, 5m)), Cancellation);
        var opened = await Get(w, id);
        await Editor(w).SaveAsync(new(opened with { Remarks = "Torn sacks" }, opened.UpdatedAt), Cancellation);

        var stale = () => Editor(w).ReturnAsync(new(opened, opened.UpdatedAt), Cancellation);

        await stale.Should().ThrowAsync<BusinessRuleException>();
        (await OnHandAsync(w)).Should().Be(50m);
    }

    [Test]
    public async Task Returns_take_their_own_rights()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var came = await ReceiveAsync(w, 50m);
        using var viewer = UseCasesAs(await SeedUserAsync("viewer", rights: [Right(AccessArea.Returns)]));
        using var none = UseCasesAs(await SeedUserAsync("none", rights: [Right(AccessArea.Receiving, edit: true)]));

        var save = () => UseCase<IStockReturnEditor>(viewer).SaveAsync(ToMills(w, Back(came, 5m)), Cancellation);
        var list = () => UseCase<IStockReturnQueries>(none).ListAsync(Cancellation);

        await save.Should().ThrowAsync<NoRightException>();
        await list.Should().ThrowAsync<NoRightException>();
        (await UseCase<IStockReturnQueries>(viewer).ListAsync(Cancellation)).Should().BeEmpty();
    }

    private static IStockReturnEditor Editor(World w) => UseCase<IStockReturnEditor>(w.Keeper);

    private static Task<StockReturnDetail> Get(World w, int id) => UseCase<IStockReturnQueries>(w.Keeper).GetAsync(id, Cancellation);

    private static async Task<StockReturnDetail> ReopenAsync(World w, int id)
    {
        await Editor(w).ReopenAsync(new(id, (await Get(w, id)).UpdatedAt), Cancellation);
        return await Get(w, id);
    }

    private static async Task<decimal> OnHandAsync(World w) => (await UseCase<IStockQueries>(w.Keeper).GetItemStockAsync(w.Flour, Cancellation)).Total;

    private static StockReturnSaveRequest ToMills(World w, params StockReturnLineDetail[] lines) => new(
        new StockReturnDetail(0, string.Empty, ReturnDirection.ToSupplier, ReturnStatus.Draft, Today, w.Mills, null, "RS-3", null, 0, null, null, lines), null);

    private static StockReturnSaveRequest FromProduction(World w, ReturnSourceLine issued, decimal kilos) => new(
        new StockReturnDetail(0, string.Empty, ReturnDirection.ToStorage, ReturnStatus.Draft, Today, null, w.Production, "PS-13", null, 0, null, null,
            [new StockReturnLineDetail(0, null, issued.SourceLineId, kilos, issued.LocationId, issued.Sublocation, Today, "Left over")]), null);

    private static StockReturnLineDetail Back(ReturnSourceLine came, decimal kilos) =>
        new(0, came.SourceLineId, null, kilos, came.LocationId, came.Sublocation, Today, "Wet sacks");

    // What came in on an order from Mills, to the Warehouse's A1, as a return to Mills picks it.
    private async Task<ReturnSourceLine> ReceiveAsync(World w, decimal kilos)
    {
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(w.Keeper), w.Mills, Today, [Came(w.Flour, w.Kg, kilos, Location.WarehouseId, "A1")]);
        return (await UseCase<IStockReturnQueries>(w.Keeper).SourcesAsync(ReturnDirection.ToSupplier, w.Mills, Cancellation)).Single();
    }

    private sealed record World(ServiceProvider Keeper, int Kg, int Flour, int Mills, int Production);

    private async Task<World> WorldAsync()
    {
        var keeperUser = await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.MaterialTransfers, edit: true), Right(AccessArea.Returns, edit: true), Right(AccessArea.Reports),
        ]);
        var keeper = UseCasesAs(keeperUser);
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation)).Single().Id;
        var mills = await UseCase<ISupplierEditor>(keeper).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, null, null, null, null, null, null, null, null, Location.WarehouseId, "A1", null, true, null, null, []), null), Cancellation);
        return new World(keeper, kg, flour, mills, await SeedDepartmentAsync("Production"));
    }
}
