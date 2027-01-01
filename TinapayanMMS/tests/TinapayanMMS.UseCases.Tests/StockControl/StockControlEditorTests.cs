using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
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
    public async Task Wastage_leaves_stock_as_it_is_posted_numbered_and_a_draft_or_someone_without_Edit_takes_nothing()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var qa = w.Qa;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 30m);
        var editor = UseCase<IStockAdjustmentEditor>(keeper);

        var noReason = () => editor.PostAsync(Wastage(w, 1m, null), Cancellation);
        var viewOnly = () => UseCase<IStockAdjustmentEditor>(qa).PostAsync(Wastage(w, 1m, WastageReason.Expired), Cancellation);
        var draft = await editor.SaveAsync(Wastage(w, 1m, WastageReason.Expired), Cancellation);
        var stockBefore = await TotalAsync(w);
        var id = await editor.PostAsync(Wastage(w, 1m, WastageReason.Expired) with { Adjustment = Wastage(w, 1m, WastageReason.Expired).Adjustment with { Id = draft } }, Cancellation);
        var posted = await UseCase<IStockAdjustmentQueries>(keeper).GetAsync(id, Cancellation);
        var deleting = () => editor.DeleteAsync(id, Cancellation);

        await noReason.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: select why it was wasted.");
        await viewOnly.Should().ThrowAsync<NoRightException>();
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("WR-2026-0001 is numbered, so it stays on record.");
        (id, stockBefore).Should().Be((draft, 30m), "a draft takes nothing out of stock");
        (posted.Number, posted.Status, posted.PostedBy, posted.Lines.Single().Change, posted.Lines.Single().Before).Should().Be(
            ("WR-2026-0001", AdjustmentStatus.Posted, "keeper (test)", -1m, 30m));
        (await TotalAsync(w)).Should().Be(29m);
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation))[^1].Should().Match<StockCardLine>(
            c => c.Type == StockMovementType.Wastage && c.Out == 1m && c.FormNumber == "WR-2026-0001");
    }

    [Test]
    public async Task Of_two_lines_at_one_place_the_second_starts_from_what_the_first_leaves()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var qa = w.Qa;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 10m);
        StockAdjustmentLineDetail Line(string shelf, decimal change) => new(w.Flour, Location.WarehouseId, shelf, 0m, change, null);

        var id = await UseCase<IStockAdjustmentEditor>(keeper).PostAsync(Adjustment(0, [Line("A1", -3m), Line("B2", 4m), Line("a1", -2m)]), Cancellation);

        var posted = await UseCase<IStockAdjustmentQueries>(keeper).GetAsync(id, Cancellation);
        posted.Lines.Select(l => (l.Before, l.Change)).Should().Equal((10m, -3m), (0m, 4m), (7m, -2m));
        (await TotalAsync(w)).Should().Be(9m);
    }

    [Test]
    public async Task One_draft_posted_on_two_PCs_at_once_is_posted_once()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 30m);
        var draft = await UseCase<IStockAdjustmentEditor>(keeper).SaveAsync(Wastage(w, 10m, WastageReason.Damaged), Cancellation);
        var post = Wastage(w, 10m, WastageReason.Damaged) with { Adjustment = Wastage(w, 10m, WastageReason.Damaged).Adjustment with { Id = draft } };

        // Each on a PC of its own: its own connection and transaction.
        using var otherPc = UseCasesAs(w.KeeperUser);
        var outcomes = await Task.WhenAll(new[] { keeper, otherPc }.Select(pc => Task.Run(async () =>
        {
            try
            {
                await UseCase<IStockAdjustmentEditor>(pc).PostAsync(post, Cancellation);
                return null;
            }
            catch (BusinessRuleException e)
            {
                return e.Message;
            }
        })));

        outcomes.Count(o => o is null).Should().Be(1, "the second waits for the first, then finds it posted");
        outcomes.Single(o => o is not null).Should().Be("WR-2026-0001 is posted, so it cannot change.");
        (await TotalAsync(w)).Should().Be(20m, "10 kg went out once");
    }

    [Test]
    public async Task An_adjustment_takes_from_a_place_and_brings_stock_to_a_new_one_and_one_submitted_before_is_posted_as_a_draft()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 30m);
        var editor = UseCase<IStockAdjustmentEditor>(keeper);
        var lines = new[]
        {
            new StockAdjustmentLineDetail(w.Flour, Location.WarehouseId, "A1", 0m, -4m, null),
            new StockAdjustmentLineDetail(w.Flour, w.Chiller, "C1", 0m, 6m, null),
        };

        var nowhere = () => editor.SaveAsync(Adjustment(0, [lines[1] with { LocationId = 0 }]), Cancellation);
        var draft = await editor.SaveAsync(Adjustment(0, lines), Cancellation);
        await using (var db = CreateDbContext())
        {
            await db.StockAdjustments.Where(a => a.Id == draft)
                .ExecuteUpdateAsync(set => set.SetProperty(a => a.Status, AdjustmentStatus.Submitted).SetProperty(a => a.Number, "ADJ-2025-0009"), Cancellation);
        }

        var before = await UseCase<IStockAdjustmentQueries>(keeper).GetAsync(draft, Cancellation);
        var id = await editor.PostAsync(Adjustment(draft, lines) with { OpenedSavedAt = before.UpdatedAt }, Cancellation);
        var listed = await UseCase<IStockAdjustmentQueries>(keeper).ListAsync(AdjustmentKind.Adjustment, Cancellation);

        await nowhere.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: select the item and its place.");
        id.Should().Be(draft);
        listed.Select(a => (a.Number, a.Status)).Should().Equal(("ADJ-2025-0009", AdjustmentStatus.Posted));
        (await UseCase<IStockAdjustmentQueries>(keeper).ListAsync(AdjustmentKind.Wastage, Cancellation)).Should().BeEmpty();
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Places.Select(p => (p.Place, p.Quantity))
            .Should().BeEquivalentTo([("Warehouse/A1", 26m), ("Chiller/C1", 6m)]);
    }

    [Test]
    public async Task A_non_stocked_items_stock_from_before_is_taken_down_but_nothing_of_it_comes_in()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 30m);
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(flour with { InventoryType = InventoryType.NonStocked }, flour.UpdatedAt), Cancellation);
        var editor = UseCase<IStockAdjustmentEditor>(keeper);
        var down = new StockAdjustmentLineDetail(w.Flour, Location.WarehouseId, "A1", 0m, -4m, null);

        var up = () => editor.SaveAsync(Adjustment(0, [down with { Change = 2m }]), Cancellation);
        var newPlace = () => editor.SaveAsync(
            Adjustment(0, [new StockAdjustmentLineDetail(w.Flour, w.Chiller, "C1", 0m, 6m, null)]), Cancellation);
        await editor.PostAsync(Adjustment(0, [down]), Cancellation);

        await up.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: Flour is not stocked, so no stock of it is received*");
        await newPlace.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: Flour is not stocked, so no stock of it is received*");
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(26m);
    }

    [Test]
    public async Task An_items_storage_table_posts_an_adjustment_of_what_changed_at_each_place()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var stock = UseCase<IPurchaseOrderStockEditor>(keeper);
        await ReceiveOnAnOrderAsync(stock, w.Mills, Today, Came(w.Flour, w.Kg, 30m, Location.WarehouseId, "A1", null));
        await ReceiveOnAnOrderAsync(stock, w.Mills, Today, Came(w.Flour, w.Kg, 10m, Location.WarehouseId, "A1", null));
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);

        // 40 kg was on hand at A1 when the table was read; another 10 kg came since, which the table's change leaves alone.
        await ReceiveOnAnOrderAsync(stock, w.Mills, Today, Came(w.Flour, w.Kg, 10m, Location.WarehouseId, "A1", null));
        await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(
            flour, flour.UpdatedAt,
            Storage: [new StorageChange(Location.WarehouseId, "A1", 40m, 25m), new StorageChange(w.Chiller, " C1 ", 0m, 6m), new StorageChange(w.Chiller, "", 0m, 0m)]),
            Cancellation);

        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Places.Select(p => (p.Place, p.Quantity))
            .Should().Equal([("Chiller/C1", 6m), ("Warehouse/A1", 35m)], "15 kg came off A1, the 10 that came since left alone, and 6 went into C1");
        var posted = (await UseCase<IStockAdjustmentQueries>(keeper).ListAsync(AdjustmentKind.Adjustment, Cancellation)).Single();
        (posted.Number, posted.Status).Should().Be(($"ADJ-{DateTime.Today.Year}-0001", AdjustmentStatus.Posted));
        (await UseCase<IStockAdjustmentQueries>(keeper).GetAsync(posted.Id, Cancellation)).Remarks.Should().Be(ItemStoragePosting.Remarks);
        keeper.GetRequiredService<RecordedChanges>().Published.Should().Contain([(ChangeArea.StockControl, posted.Id), (ChangeArea.Stock, 0), (ChangeArea.Items, w.Flour)]);
    }

    [Test]
    public async Task An_items_storage_table_is_refused_with_the_item_unsaved_for_two_rows_of_a_place_taking_more_than_is_there_or_no_right()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 30m);
        var clerkUser = await SeedUserAsync("clerk", rights: [Right(AccessArea.Items, edit: true), Right(AccessArea.StockControl)]);
        using var clerk = UseCasesAs(clerkUser);
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);
        Task Save(ServiceProvider user, params StorageChange[] storage) =>
            UseCase<IItemEditor>(user).SaveAsync(new ItemSaveRequest(flour with { Remarks = "Changed" }, flour.UpdatedAt, Storage: storage), Cancellation);

        var twice = () => Save(keeper, new StorageChange(Location.WarehouseId, "A1", 30m, 20m), new StorageChange(Location.WarehouseId, "a1", 0m, 5m));
        var nothingThere = () => Save(keeper, new StorageChange(w.Chiller, "C1", 4m, 0m));
        var noRight = () => Save(clerk, new StorageChange(Location.WarehouseId, "A1", 30m, 20m));

        await twice.Should().ThrowAsync<BusinessRuleException>().WithMessage(ItemStoragePosting.TwiceText("Warehouse/A1"));
        await nothingThere.Should().ThrowAsync<BusinessRuleException>().WithMessage("Only 0 kg of Flour is at Chiller/C1*");
        var belowZero = () => Save(keeper, new StorageChange(Location.WarehouseId, "A1", 30m, -10m));
        var nonStocked = () => UseCase<IItemEditor>(keeper).SaveAsync(
            new ItemSaveRequest(flour with { InventoryType = InventoryType.NonStocked }, flour.UpdatedAt, Storage: [new StorageChange(Location.WarehouseId, "A1", 30m, 40m)]),
            Cancellation);

        await noRight.Should().ThrowAsync<NoRightException>();
        await belowZero.Should().ThrowAsync<BusinessRuleException>().WithMessage(ItemStoragePosting.BelowZeroText);
        await nonStocked.Should().ThrowAsync<BusinessRuleException>().WithMessage(ItemStoragePosting.NotStockedText("Flour"));
        (await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation)).Remarks.Should().BeNull("the item's save goes with its storage, or not at all");
        (await TotalAsync(w)).Should().Be(30m);
    }

    [Test]
    public async Task A_count_posts_what_was_counted_less_its_snapshot_so_issuing_can_go_on_during_it()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 30m);
        var sheets = UseCase<ICountSheetEditor>(keeper);
        var line = new CountSheetLineDetail(w.Flour, Location.WarehouseId, "A1", 30m, null, TypedInUnitId: w.Kg);

        var id = await sheets.SaveAsync(Sheet(0, null, [line]), Cancellation);
        var started = await UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);
        await UseCase<IStockAdjustmentEditor>(keeper).PostAsync(Wastage(w, 5m, WastageReason.Spilled), Cancellation);
        var counted = Sheet(id, started.UpdatedAt, [started.Lines.Single() with { Counted = 24m }]);
        await sheets.CompleteAsync(counted, Cancellation);
        var done = await UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);

        (started.Number, started.Status, started.StartedAt is not null, started.Lines.Single().Snapshot).Should().Be(("CS-2026-0001", CountSheetStatus.InProgress, true, 30m));
        (done.Status, done.CompletedBy, done.Lines.Single().Counted, done.StartedAt).Should().Be((CountSheetStatus.Completed, "keeper (test)", 24m, started.StartedAt));
        (await TotalAsync(w)).Should().Be(19m, "30, less 5 wasted during the count, less the 6 the count found missing");
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation))[^1].Should().Match<StockCardLine>(
            c => c.Type == StockMovementType.Count && c.Out == 6m && c.FormNumber == "CS-2026-0001");
    }

    [Test]
    public async Task A_saved_sheets_lines_change_until_it_s_completed_one_for_an_item_at_a_place()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 30m);
        await ReceiveAsync(w, w.Chiller, "C1", 4m);
        var sheets = UseCase<ICountSheetEditor>(keeper);
        var warehouse = new CountSheetLineDetail(w.Flour, Location.WarehouseId, "A1", 30m, 28m);
        var chiller = new CountSheetLineDetail(w.Flour, w.Chiller, "C1", 4m, 3m);

        var id = await sheets.SaveAsync(Sheet(0, null, [warehouse]), Cancellation);
        await sheets.SaveAsync(Sheet(id, (await SheetAsync()).UpdatedAt, [chiller]), Cancellation);
        var saved = await SheetAsync();
        var twice = () => sheets.SaveAsync(Sheet(id, saved.UpdatedAt, [chiller, warehouse, chiller with { Sublocation = "c1", Counted = 1m }]), Cancellation);
        var placeless = () => sheets.SaveAsync(Sheet(id, saved.UpdatedAt, [chiller, warehouse with { LocationId = 0, Snapshot = null }]), Cancellation);
        var uncounted = () => sheets.CompleteAsync(Sheet(id, saved.UpdatedAt, [chiller with { Counted = null }]), Cancellation);

        saved.Lines.Should().Equal(chiller);
        await twice.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 3: Flour at that place is on line 1 already.");
        await placeless.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 2: select the item and its place.");
        await uncounted.Should().ThrowAsync<BusinessRuleException>().WithMessage("Type what was counted on at least one line.");
        await sheets.CompleteAsync(Sheet(id, saved.UpdatedAt, saved.Lines), Cancellation);
        var late = () => sheets.SaveAsync(Sheet(id, null, [warehouse]), Cancellation);
        await late.Should().ThrowAsync<BusinessRuleException>().WithMessage("CS-2026-0001 is completed, so it does not change: reopen it first.");
        (await TotalAsync(w)).Should().Be(33m, "the line taken off moves nothing");

        Task<CountSheetDetail> SheetAsync() => UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);
    }

    [Test]
    public async Task A_count_is_completed_on_the_day_typed_or_today_and_its_stock_moves_as_it_s_posted()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 30m);
        var sheets = UseCase<ICountSheetEditor>(keeper);
        var today = DateOnly.FromDateTime(DateTime.Now);
        var counted = new CountSheetLineDetail(w.Flour, Location.WarehouseId, "A1", 30m, 28m);

        var id = await sheets.SaveAsync(On(0, null, Today.AddDays(1)), Cancellation);
        var saved = await SheetAsync(id);
        var early = () => sheets.SaveAsync(On(id, saved.UpdatedAt, Today.AddDays(-1)), Cancellation);
        var late = () => sheets.CompleteAsync(On(id, saved.UpdatedAt, today.AddDays(2)), Cancellation);
        var notCountedYet = Sheet(0, null, [counted]);
        notCountedYet = notCountedYet with { Sheet = notCountedYet.Sheet with { CountedOn = today.AddDays(2) } };
        var tooSoon = () => sheets.CompleteAsync(notCountedYet, Cancellation);
        await early.Should().ThrowAsync<BusinessRuleException>().WithMessage("Date Completed cannot be before Counted, Dec 9, 2026.");
        await late.Should().ThrowAsync<BusinessRuleException>().WithMessage("Date Completed cannot be after today, *");
        await tooSoon.Should().ThrowAsync<BusinessRuleException>().WithMessage("Date Completed cannot be before Counted, *");
        await sheets.CompleteAsync(On(id, saved.UpdatedAt, Today.AddDays(2)), Cancellation);
        var blank = await sheets.CompleteAsync(Sheet(0, null, [counted with { Snapshot = 28m }]), Cancellation);
        var dropped = await sheets.SaveAsync(On(0, null, Today), Cancellation);
        await sheets.CancelAsync(new CountSheetStep(dropped, (await SheetAsync(dropped)).UpdatedAt), Cancellation);

        saved.CompletedOn.Should().Be(Today.AddDays(1), "it is kept while the count goes on");
        var done = await SheetAsync(id);
        (done.CompletedOn, DateOnly.FromDateTime(done.CompletedAt!.Value)).Should().Be((Today.AddDays(2), today));
        (await SheetAsync(blank)).CompletedOn.Should().Be(today);
        (await SheetAsync(dropped)).CompletedOn.Should().BeNull("it never was");
        DateOnly.FromDateTime((await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation))[^1].OccurredAt).Should().Be(today);

        await using (var db = CreateDbContext())
        {
            await db.CountSheets.ExecuteUpdateAsync(set => set.SetProperty(s => s.CompletedOn, (DateOnly?)null), Cancellation);
        }

        (await SheetAsync(id)).CompletedOn.Should().Be(today, "one completed before the date was typed has the day it was posted");

        CountSheetSaveRequest On(int sheet, DateTime? savedAt, DateOnly day)
        {
            var request = Sheet(sheet, savedAt, [counted]);
            return request with { Sheet = request.Sheet with { CompletedOn = day } };
        }

        Task<CountSheetDetail> SheetAsync(int sheet) => UseCase<ICountSheetQueries>(keeper).GetAsync(sheet, Cancellation);
    }

    [Test]
    public async Task A_completed_count_is_reopened_with_its_stock_as_it_is_and_completed_again_moves_only_what_changed()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var qa = w.Qa;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 30m);
        await ReceiveAsync(w, w.Chiller, "C1", 4m);
        var sheets = UseCase<ICountSheetEditor>(keeper);
        var warehouse = new CountSheetLineDetail(w.Flour, Location.WarehouseId, "A1", 30m, 28m);
        var chiller = new CountSheetLineDetail(w.Flour, w.Chiller, "C1", 4m, 3m);
        var id = await sheets.CompleteAsync(Sheet(0, null, [warehouse, chiller]), Cancellation);
        var completed = await SheetAsync();

        var noRight = () => UseCase<ICountSheetEditor>(qa).ReopenAsync(new(id, completed.UpdatedAt), Cancellation);
        await noRight.Should().ThrowAsync<NoRightException>();
        var reopened = await ReopenedAsync();
        var twice = () => sheets.ReopenAsync(new(id, reopened.UpdatedAt), Cancellation);
        await twice.Should().ThrowAsync<BusinessRuleException>().WithMessage("CS-2026-0001 is in progress, not completed.");
        (reopened.Status, reopened.CompletedAt, reopened.CompletedOn).Should().Be((CountSheetStatus.InProgress, completed.CompletedAt, completed.CompletedOn));
        reopened.Posted.Should().BeEquivalentTo([new CountPosted(w.Flour, Location.WarehouseId, "A1", -2m), new CountPosted(w.Flour, w.Chiller, "C1", -1m)]);
        (await TotalAsync(w)).Should().Be(31m, "reopening moves no stock");

        // 5 wasted while it's open; one more found in the warehouse; the chiller's line taken off.
        await UseCase<IStockAdjustmentEditor>(keeper).PostAsync(Wastage(w, 5m, WastageReason.Spilled), Cancellation);
        await sheets.SaveAsync(Sheet(id, reopened.UpdatedAt, [warehouse with { Counted = 29m }]), Cancellation);
        (await TotalAsync(w)).Should().Be(26m, "a save moves no stock");
        await sheets.CompleteAsync(Sheet(id, (await SheetAsync()).UpdatedAt, [warehouse with { Counted = 29m }]), Cancellation);
        (await PlacesAsync()).Should().BeEquivalentTo([(Location.WarehouseId, 24m), (w.Chiller, 4m)], "30 less 5 wasted and 1 missing, and the chiller as it was");
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation))[^1].FormNumber.Should().Be("CS-2026-0001");

        var again = await ReopenedAsync();
        var movements = await MovementsAsync();
        await sheets.CompleteAsync(Sheet(id, again.UpdatedAt, again.Lines), Cancellation);
        (await MovementsAsync()).Should().Be(movements, "nothing changed");

        Task<CountSheetDetail> SheetAsync() => UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);

        async Task<CountSheetDetail> ReopenedAsync()
        {
            await sheets.ReopenAsync(new(id, (await SheetAsync()).UpdatedAt), Cancellation);
            return await SheetAsync();
        }

        async Task<IEnumerable<(int, decimal)>> PlacesAsync() =>
            (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Places.Select(p => (p.LocationId, p.Quantity));

        async Task<int> MovementsAsync() => (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation)).Count;
    }

    [Test]
    public async Task A_reopened_count_cancelled_puts_back_what_it_posted_and_a_cancelled_one_is_counted_again()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 30m);
        var sheets = UseCase<ICountSheetEditor>(keeper);
        var line = new CountSheetLineDetail(w.Flour, Location.WarehouseId, "A1", 30m, 28m);
        var id = await sheets.CompleteAsync(Sheet(0, null, [line]), Cancellation);
        var locked = () => sheets.CancelAsync(new(id, null), Cancellation);
        await locked.Should().ThrowAsync<BusinessRuleException>().WithMessage("CS-2026-0001 is completed, so it cannot be cancelled.");

        await StepAsync(sheets.ReopenAsync);
        await StepAsync(sheets.CancelAsync);
        var cancelled = await SheetAsync();
        (cancelled.Status, cancelled.CompletedAt, cancelled.CompletedBy, cancelled.CompletedOn, await TotalAsync(w)).Should().Be(
            (CountSheetStatus.Cancelled, null, null, null, 30m));

        await StepAsync(sheets.ReopenAsync);
        await sheets.CompleteAsync(Sheet(id, (await SheetAsync()).UpdatedAt, [line]), Cancellation);
        (await TotalAsync(w)).Should().Be(28m);

        Task<CountSheetDetail> SheetAsync() => UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);

        async Task StepAsync(Func<CountSheetStep, CancellationToken, Task> take) => await take(new(id, (await SheetAsync()).UpdatedAt), Cancellation);
    }

    [Test]
    public async Task A_place_below_0_is_counted_up_to_what_s_there()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await using (var db = CreateDbContext())
        {
            db.StockLevels.Add(new StockLevel { ItemId = w.Flour, LocationId = Location.WarehouseId, Sublocation = "A1", Quantity = -0.5m });
            await db.SaveChangesAsync(Cancellation);
        }

        await UseCase<ICountSheetEditor>(keeper).CompleteAsync(Sheet(0, null, [new CountSheetLineDetail(w.Flour, Location.WarehouseId, "A1", -0.5m, 2m)]), Cancellation);

        (await TotalAsync(w)).Should().Be(2m);
    }

    [Test]
    public async Task A_sheet_left_open_before_counts_began_at_once_is_in_progress_from_its_next_save()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 30m);
        var sheets = UseCase<ICountSheetEditor>(keeper);
        var line = new CountSheetLineDetail(w.Flour, Location.WarehouseId, "A1", 30m, null);
        var id = await sheets.SaveAsync(Sheet(0, null, [line]), Cancellation);
        await using (var db = CreateDbContext())
        {
            await db.Set<CountSheetLine>().ExecuteUpdateAsync(set => set.SetProperty(l => l.Snapshot, (decimal?)null), Cancellation);
            await db.CountSheets.ExecuteUpdateAsync(set => set.SetProperty(s => s.Status, CountSheetStatus.Open).SetProperty(s => s.StartedAt, (DateTime?)null), Cancellation);
        }

        var open = await UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);
        await sheets.CancelAsync(new(id, open.UpdatedAt), Cancellation);
        await sheets.ReopenAsync(new(id, null), Cancellation);
        var reopened = (await UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation)).Status;
        await sheets.SaveAsync(Sheet(id, null, [line]), Cancellation);
        var saved = await UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);

        (open.Status, open.Lines.Single().Snapshot).Should().Be((CountSheetStatus.Open, (decimal?)null));
        reopened.Should().Be(CountSheetStatus.Open, "its lines are still to be added anew");
        (saved.Status, saved.StartedAt is not null, saved.Lines.Single().Snapshot).Should().Be((CountSheetStatus.InProgress, true, 30m));
    }

    [Test]
    public async Task A_transfer_moves_a_lot_to_another_place_and_never_more_than_is_there()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 30m);
        var transfers = UseCase<IStockTransferEditor>(keeper);
        var line = new StockTransferLineDetail(w.Flour, Location.WarehouseId, "A1", w.Chiller, "C1", 10m);

        var samePlace = () => transfers.SaveAsync(Transfer(0, line with { ToLocationId = Location.WarehouseId, ToSublocation = "a1" }), Cancellation);
        var tooMuch = () => transfers.PostAsync(Transfer(0, line with { Quantity = 31m }), Cancellation);
        await tooMuch.Should().ThrowAsync<BusinessRuleException>().WithMessage("Only 30 kg of Flour is at Warehouse/A1*");
        var draft = await transfers.SaveAsync(Transfer(0, line), Cancellation);
        await transfers.PostAsync(Transfer(draft, line), Cancellation);
        var deleting = () => transfers.DeleteAsync(draft, Cancellation);

        await samePlace.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: it goes to the place it is already at*");
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("A posted transfer never changes*");
        (await UseCase<IStockTransferQueries>(keeper).ListAsync(Cancellation)).Single().Number.Should().Be("ST-2026-0001");
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Places.Select(p => (p.Place, p.Quantity))
            .Should().BeEquivalentTo([("Warehouse/A1", 20m), ("Chiller/C1", 10m)]);
    }

    private static StockAdjustmentSaveRequest Wastage(World w, decimal kilos, WastageReason? reason) => new(new StockAdjustmentDetail(
        0, AdjustmentKind.Wastage, null, AdjustmentStatus.Draft, Today, null, null, 0, null, null, null, null,
        [new StockAdjustmentLineDetail(w.Flour, Location.WarehouseId, "A1", 0m, -kilos, reason)]), null);

    private static StockAdjustmentSaveRequest Adjustment(int id, IReadOnlyList<StockAdjustmentLineDetail> lines) => new(new StockAdjustmentDetail(
        id, AdjustmentKind.Adjustment, null, AdjustmentStatus.Draft, Today, "Stock take", null, 0, null, null, null, null, lines), null);

    private static CountSheetSaveRequest Sheet(int id, DateTime? savedAt, IReadOnlyList<CountSheetLineDetail> lines) =>
        new(new CountSheetDetail(id, null, CountSheetStatus.InProgress, Today, null, null, null, null, null, null, lines), savedAt);

    private static StockTransferSaveRequest Transfer(int id, StockTransferLineDetail line) =>
        new(new StockTransferDetail(id, null, ReceiptStatus.Draft, Today, "To the chiller", null, null, null, [line]), null);

    private static async Task<decimal> TotalAsync(World w) => (await UseCase<IStockQueries>(w.Keeper).GetItemStockAsync(w.Flour, Cancellation)).Total;

    // Receives flour into a place.
    private async Task ReceiveAsync(World w, int locationId, string sublocation, decimal kilos) =>
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(w.Keeper), w.Mills, Today, Came(w.Flour, w.Kg, kilos, locationId, sublocation, null));

    private sealed record World(ServiceProvider Keeper, ServiceProvider Qa, int Kg, int Flour, int Mills, int Chiller, User KeeperUser);

    // The keeper posts the forms with Stock Control's Edit right; QA only sees them.
    private async Task<World> WorldAsync()
    {
        var keeperUser = await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.StockControl, edit: true),
        ]);
        var qaUser = await SeedUserAsync("qa", rights: [Right(AccessArea.StockControl)]);
        var keeper = UseCasesAs(keeperUser);
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation)).Single().Id;
        await UseCase<ILocationEditor>(keeper).SaveAsync(new([new LocationDetail(0, "Chiller", true, ["C1"])], [], []), Cancellation);
        var chiller = (await UseCase<ILocationEditor>(keeper).GetAllAsync(Cancellation)).Single(l => l.Name == "Chiller").Id;
        var mills = await UseCase<ISupplierEditor>(keeper).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, null, null, null, null, null, null, null, null, Location.WarehouseId, "A1", null, true, null, null, []), null), Cancellation);
        return new World(keeper, UseCasesAs(qaUser), kg, flour, mills, chiller, keeperUser);
    }

    [Test]
    public async Task An_item_counted_by_the_sack_takes_its_sacks_and_what_s_loose_at_the_size_it_was_added_with()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, Location.WarehouseId, "A1", 90m);
        var units = UseCase<IUnitOfMeasureEditor>(keeper);
        await units.SaveAsync(new([new UnitOfMeasureDetail(0, "sack", "sk")], [], []), Cancellation);
        var sack = (await units.GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "sk").Id;
        await SaveFlourAsync(25m);
        var sheets = UseCase<ICountSheetEditor>(keeper);

        var added = new CountSheetLineDetail(w.Flour, Location.WarehouseId, "A1", 90m, null, sack, 25m, TypedInUnitId: w.Kg);
        var id = await sheets.SaveAsync(Sheet(0, null, [added]), Cancellation);
        var started = await SheetAsync();
        await SaveFlourAsync(50m);
        await RefusedAsync(0, null, added, "a line never saved, its sack another size now");
        await RefusedAsync(id, started.UpdatedAt, added with { UomFactor = 1m }, "neither the sack it was saved with nor the item's now");
        await RefusedAsync(id, started.UpdatedAt, added with { TypedInUnitId = sack }, "the item was kept in another unit as it was added");
        await sheets.SaveAsync(Sheet(id, started.UpdatedAt, [started.Lines.Single() with { Counted = 999m, Packs = 3m, Loose = 7.5m }]), Cancellation);
        var counted = await SheetAsync();
        var belowZero = () => sheets.SaveAsync(Sheet(id, counted.UpdatedAt, [counted.Lines.Single() with { Loose = -80m }]), Cancellation);
        await belowZero.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: type what was counted, from 0 up.");
        await sheets.SaveAsync(Sheet(id, counted.UpdatedAt, [counted.Lines.Single() with { Packs = null, Loose = null }]), Cancellation);
        var blank = await SheetAsync();
        await sheets.CompleteAsync(Sheet(id, blank.UpdatedAt, counted.Lines), Cancellation);
        var done = (await SheetAsync()).Lines.Single();

        var line = started.Lines.Single();
        (line.Snapshot, line.UnitId, line.UomFactor, line.Counted).Should().Be((90m, sack, 25m, null));
        (counted.Lines.Single() with { Snapshot = null }).Should().Be(
            new CountSheetLineDetail(w.Flour, Location.WarehouseId, "A1", null, 82.5m, sack, 25m, 3m, 7.5m), "3 of the 25 kg sacks it started with, whatever total came with them");
        blank.Lines.Single().Counted.Should().BeNull("with neither typed it is not counted");
        (done.Counted, done.Packs, done.Loose).Should().Be((82.5m, 3m, 7.5m));
        (await TotalAsync(w)).Should().Be(82.5m);

        Task<CountSheetDetail> SheetAsync() => UseCase<ICountSheetQueries>(keeper).GetAsync(id, Cancellation);

        async Task RefusedAsync(int sheet, DateTime? savedAt, CountSheetLineDetail line, string why)
        {
            var save = () => sheets.SaveAsync(Sheet(sheet, savedAt, [line]), Cancellation);
            await save.Should().ThrowAsync<BusinessRuleException>(why).WithMessage("Line 1: Flour's units were changed since the line was added. Remove it and add it again.");
        }

        async Task SaveFlourAsync(decimal kilos)
        {
            var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);
            await UseCase<IItemEditor>(keeper).SaveAsync(
                new ItemSaveRequest(flour with { PurchasingUnitId = sack, PurchasingFactor = kilos, CountsIn = CountedIn.PurchasingUnit }, flour.UpdatedAt), Cancellation);
        }
    }
}
