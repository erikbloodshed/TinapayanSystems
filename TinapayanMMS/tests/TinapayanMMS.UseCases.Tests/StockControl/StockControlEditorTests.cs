using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.StockControl;

/// <summary>Stock Control's forms: wastage, adjustments, count sheets and transfers, and what each does to stock (docs/adr/0022, 0024).</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StockControlEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    public async Task Wastage_leaves_stock_only_once_someone_else_approves_it()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var qa = w.Qa;
        var lot = await ReceiveAsync(w, "L1", Location.WarehouseId, "A1", 30m);
        var editor = UseCase<IStockAdjustmentEditor>(keeper);

        var noReason = () => editor.SubmitAsync(Wastage(w, lot, 1m, null), Cancellation);
        var id = await editor.SubmitAsync(Wastage(w, lot, 1m, WastageReason.Expired), Cancellation);
        var submitted = await UseCase<IStockAdjustmentQueries>(keeper).GetAsync(id, Cancellation);
        var waiting = await UseCase<IApprovalQueries>(qa).GetWaitingAsync(Cancellation);
        var ownApproval = () => UseCase<IStockAdjustmentEditor>(keeper).ApproveAsync(new StockAdjustmentStep(id, submitted.UpdatedAt), Cancellation);
        await ownApproval.Should().ThrowAsync<BusinessRuleException>().WithMessage("You raised WR-2026-0001, so someone else approves it.");
        var deleting = () => editor.DeleteAsync(id, Cancellation);
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("WR-2026-0001 was submitted, so it stays on record.");
        var stockBefore = await TotalAsync(w);
        await UseCase<IStockAdjustmentEditor>(qa).ApproveAsync(new StockAdjustmentStep(id, submitted.UpdatedAt), Cancellation);
        var posted = await UseCase<IStockAdjustmentQueries>(keeper).GetAsync(id, Cancellation);

        await noReason.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: pick why it was wasted.");
        (submitted.Number, submitted.Status, submitted.Lines.Single().Change, submitted.Lines.Single().Before).Should().Be(("WR-2026-0001", AdjustmentStatus.Submitted, -1m, 30m));
        (waiting.Wastage, waiting.Adjustments).Should().Be((1, 0));
        stockBefore.Should().Be(30m);
        (posted.Status, posted.PostedBy).Should().Be((AdjustmentStatus.Posted, "qa (test)"));
        (await TotalAsync(w)).Should().Be(29m);
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation))[^1].Should().Match<StockCardLine>(
            c => c.Type == StockMovementType.Wastage && c.Out == 1m && c.FormNumber == "WR-2026-0001");
    }

    [Test]
    public async Task An_adjustment_takes_from_a_lot_and_opens_a_new_one_and_a_declined_one_changes_nothing()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var qa = w.Qa;
        var lot = await ReceiveAsync(w, "L1", Location.WarehouseId, "A1", 30m);
        var editor = UseCase<IStockAdjustmentEditor>(keeper);
        var lines = new[]
        {
            new StockAdjustmentLineDetail(w.Flour, lot, "", null, Location.WarehouseId, "A1", 0m, -4m, null),
            new StockAdjustmentLineDetail(w.Flour, null, "FOUND", new DateOnly(2027, 5, 1), w.Chiller, "C1", 0m, 6m, null),
        };

        var newLotOut = () => editor.SaveAsync(Adjustment(0, [lines[1] with { Change = -1m }]), Cancellation);
        var noExpiry = () => editor.SaveAsync(Adjustment(0, [lines[1] with { ExpiryDate = null }]), Cancellation);
        var draft = await editor.SaveAsync(Adjustment(0, lines), Cancellation);
        var declinedId = await editor.SubmitAsync(Adjustment(0, [lines[0]]), Cancellation);
        var toDecline = await UseCase<IStockAdjustmentQueries>(qa).GetAsync(declinedId, Cancellation);
        await UseCase<IStockAdjustmentEditor>(qa).DeclineAsync(new StockAdjustmentStep(declinedId, toDecline.UpdatedAt, "Recount first"), Cancellation);
        var id = await editor.SubmitAsync(Adjustment(draft, lines), Cancellation);
        var submitted = await UseCase<IStockAdjustmentQueries>(qa).GetAsync(id, Cancellation);
        await UseCase<IStockAdjustmentEditor>(qa).ApproveAsync(new StockAdjustmentStep(id, submitted.UpdatedAt), Cancellation);
        var listed = await UseCase<IStockAdjustmentQueries>(keeper).ListAsync(AdjustmentKind.Adjustment, Cancellation);

        await newLotOut.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: a new lot only brings stock in*");
        await noExpiry.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: the item tracks expiry, so type the new lot's expiry.");
        listed.Select(a => (a.Number, a.Status)).Should().BeEquivalentTo([("ADJ-2026-0001", AdjustmentStatus.Declined), ("ADJ-2026-0002", AdjustmentStatus.Posted)]);
        (await UseCase<IStockAdjustmentQueries>(keeper).ListAsync(AdjustmentKind.Wastage, Cancellation)).Should().BeEmpty();
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Lots.Select(l => (l.LotNumber, l.Place, l.Quantity))
            .Should().BeEquivalentTo([("L1", "Warehouse/A1", 26m), ("FOUND", "Chiller/C1", 6m)]);
    }

    [Test]
    public async Task A_count_posts_what_was_counted_less_its_snapshot_so_issuing_can_go_on_during_it()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var qa = w.Qa;
        var lot = await ReceiveAsync(w, "L1", Location.WarehouseId, "A1", 30m);
        var sheets = UseCase<ICountSheetEditor>(keeper);
        var line = new CountSheetLineDetail(w.Flour, lot, Location.WarehouseId, "A1", null, null);

        var id = await sheets.SaveAsync(Sheet(0, null, [line, line]), Cancellation);
        var open = await UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);
        await sheets.StartAsync(Sheet(id, open.UpdatedAt, open.Lines), Cancellation);
        var started = await UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);
        var waste = await UseCase<IStockAdjustmentEditor>(keeper).SubmitAsync(Wastage(w, lot, 5m, WastageReason.Spilled), Cancellation);
        await UseCase<IStockAdjustmentEditor>(qa).ApproveAsync(
            new StockAdjustmentStep(waste, (await UseCase<IStockAdjustmentQueries>(qa).GetAsync(waste, Cancellation)).UpdatedAt), Cancellation);
        var counted = Sheet(id, started.UpdatedAt, [started.Lines.Single() with { Counted = 24m }]);
        await UseCase<ICountSheetEditor>(qa).CompleteAsync(counted, Cancellation);
        var done = await UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);

        (open.Number, open.Status, open.Lines.Count).Should().Be(("CS-2026-0001", CountSheetStatus.Open, 1));
        (started.Status, started.Lines.Single().Snapshot).Should().Be((CountSheetStatus.InProgress, 30m));
        (done.Status, done.CompletedBy, done.Lines.Single().Counted).Should().Be((CountSheetStatus.Completed, "qa (test)", 24m));
        (await TotalAsync(w)).Should().Be(19m, "30, less 5 wasted during the count, less the 6 the count found missing");
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation))[^1].Should().Match<StockCardLine>(
            c => c.Type == StockMovementType.Count && c.Out == 6m && c.FormNumber == "CS-2026-0001");
    }

    [Test]
    public async Task A_transfer_moves_a_lot_to_another_place_and_never_more_than_is_there()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var lot = await ReceiveAsync(w, "L1", Location.WarehouseId, "A1", 30m);
        var transfers = UseCase<IStockTransferEditor>(keeper);
        var line = new StockTransferLineDetail(w.Flour, lot, Location.WarehouseId, "A1", w.Chiller, "C1", 10m);

        var samePlace = () => transfers.SaveAsync(Transfer(0, line with { ToLocationId = Location.WarehouseId, ToSublocation = "a1" }), Cancellation);
        var tooMuch = () => transfers.PostAsync(Transfer(0, line with { Quantity = 31m }), Cancellation);
        await tooMuch.Should().ThrowAsync<BusinessRuleException>().WithMessage("Only 30 kg of Flour lot L1 is at Warehouse/A1*");
        var draft = await transfers.SaveAsync(Transfer(0, line), Cancellation);
        await transfers.PostAsync(Transfer(draft, line), Cancellation);
        var deleting = () => transfers.DeleteAsync(draft, Cancellation);

        await samePlace.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: it goes to the place it's already at*");
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("A posted transfer never changes*");
        (await UseCase<IStockTransferQueries>(keeper).ListAsync(Cancellation)).Single().Number.Should().Be("ST-2026-0001");
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Lots.Select(l => (l.Place, l.Quantity))
            .Should().BeEquivalentTo([("Warehouse/A1", 20m), ("Chiller/C1", 10m)]);
    }

    private static StockAdjustmentSaveRequest Wastage(World w, int lot, decimal kilos, WastageReason? reason) => new(new StockAdjustmentDetail(
        0, AdjustmentKind.Wastage, null, AdjustmentStatus.Draft, Today, null, null, 0, null, null, null, null,
        [new StockAdjustmentLineDetail(w.Flour, lot, "", null, Location.WarehouseId, "A1", 0m, -kilos, reason)]), null);

    private static StockAdjustmentSaveRequest Adjustment(int id, IReadOnlyList<StockAdjustmentLineDetail> lines) => new(new StockAdjustmentDetail(
        id, AdjustmentKind.Adjustment, null, AdjustmentStatus.Draft, Today, "Stock take", null, 0, null, null, null, null, lines), null);

    private static CountSheetSaveRequest Sheet(int id, DateTime? savedAt, IReadOnlyList<CountSheetLineDetail> lines) =>
        new(new CountSheetDetail(id, null, CountSheetStatus.Open, Today, null, null, null, null, null, null, lines), savedAt);

    private static StockTransferSaveRequest Transfer(int id, StockTransferLineDetail line) =>
        new(new StockTransferDetail(id, null, ReceiptStatus.Draft, Today, "To the chiller", null, null, null, [line]), null);

    private static async Task<decimal> TotalAsync(World w) => (await UseCase<IStockQueries>(w.Keeper).GetItemStockAsync(w.Flour, Cancellation)).Total;

    // Receives one lot of flour; its lot's id.
    private static async Task<int> ReceiveAsync(World w, string lot, int locationId, string sublocation, decimal kilos)
    {
        await UseCase<IReceiptEditor>(w.Keeper).PostAsync(new ReceiptSaveRequest(new ReceiptDetail(0, null, ReceiptStatus.Draft, Today, w.Mills, null, null, null, null, null,
            [new ReceiptLineDetail(w.Flour, w.Kg, kilos, lot, new DateOnly(2027, 3, 1), locationId, sublocation, null, false, null)]), null), Cancellation);
        return (await UseCase<IStockControlQueries>(w.Keeper).GetChoicesAsync(Cancellation)).Lots.First(l => l.LotNumber == lot).LotId;
    }

    private sealed record World(ServiceProvider Keeper, ServiceProvider Qa, int Kg, int Flour, int Mills, int Chiller);

    // The keeper raises the forms, with Stock Control's Approve right too, which never lets them approve their own; QA decides.
    private async Task<World> WorldAsync()
    {
        var keeperUser = await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.StockControl, edit: true, approve: true),
        ]);
        var qaUser = await SeedUserAsync("qa", rights: [Right(AccessArea.StockControl, approve: true)]);
        var keeper = UseCasesAs(keeperUser);
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation)).Single().Id;
        await UseCase<ILocationEditor>(keeper).SaveAsync(new([new LocationDetail(0, "Chiller", true, ["C1"])], [], []), Cancellation);
        var chiller = (await UseCase<ILocationEditor>(keeper).GetAllAsync(Cancellation)).Single(l => l.Name == "Chiller").Id;
        var mills = await UseCase<ISupplierEditor>(keeper).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, null, null, null, null, null, null, null, null, Location.WarehouseId, "A1", true, null, null, true, null, null, []), null), Cancellation);
        return new World(keeper, UseCasesAs(qaUser), kg, flour, mills, chiller);
    }
}
