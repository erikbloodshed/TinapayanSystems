using AwesomeAssertions;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.StockControl;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockControl;

namespace TinapayanMMS.Presentation.Tests.StockControl;

/// <summary>What each of Stock Control's four lists shows of its forms, over the use cases in process: number, status and day, and what's in the tooltips.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StockControlListsTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly TestClock Clock = new(new DateTime(2026, 12, 9, 8, 0, 0));
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    private static DateOnly Day(int day) => new(2026, 12, day);

    private static IEnumerable<(string? Number, string Status, DateOnly Date, string? About, bool CanDelete)> Shown(FormsList list) =>
        list.Rows.Select(r => (r.Entry.Number, r.Entry.Status, r.Entry.Date, r.Entry.About, r.Entry.CanDelete));

    [Test]
    public Task Each_list_shows_its_forms_by_number_status_and_day_and_only_a_draft_not_numbered_is_deleted_from_it() => UiThread.RunAsync(async () =>
    {
        var user = await SeedUserAsync("keeper", rights: [Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.StockControl, edit: true)]);
        using var keeper = UseCasesAs(user);
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation)).Single().Id;
        var flour = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, null, null, null, null, null, null, null, null, Location.WarehouseId, "A1", null, true, null, null, []), null), Cancellation);

        StockAdjustmentSaveRequest Adjusting(AdjustmentKind kind, int day, decimal change) => new(new StockAdjustmentDetail(
            0, kind, null, AdjustmentStatus.Draft, Day(day), null, null, 0, null, null, null, null,
            [new StockAdjustmentLineDetail(flour, Location.WarehouseId, "A1", 0m, change, kind == AdjustmentKind.Wastage ? WastageReason.Damaged : null)]), null);
        var adjustments = UseCase<IStockAdjustmentEditor>(keeper);
        await adjustments.PostAsync(Adjusting(AdjustmentKind.Adjustment, 5, 100m), Cancellation);
        await adjustments.SaveAsync(Adjusting(AdjustmentKind.Adjustment, 4, 10m), Cancellation);
        await adjustments.SaveAsync(Adjusting(AdjustmentKind.Wastage, 6, -3m), Cancellation);
        await UseCase<IStockTransferEditor>(keeper).SaveAsync(new StockTransferSaveRequest(new StockTransferDetail(
            0, null, ReceiptStatus.Draft, Day(7), "To the front", null, null, null,
            [new StockTransferLineDetail(flour, Location.WarehouseId, "A1", Location.WarehouseId, "B2", 5m)]), null), Cancellation);
        CountSheetSaveRequest Counting(int day, string? remarks) => new(new CountSheetDetail(
            0, null, CountSheetStatus.InProgress, Day(day), remarks, null, null, null, null, null,
            [new CountSheetLineDetail(flour, Location.WarehouseId, "A1", 0m, 1m)]), null);
        var counts = UseCase<ICountSheetEditor>(keeper);
        await counts.SaveAsync(Counting(1, "Year end"), Cancellation);
        await counts.CompleteAsync(Counting(2, null), Cancellation);

        var current = new CurrentUserState();
        current.Set(new SignedInUser(user.Id, user.UserName, user.FullName, false, [new AreaRight(AccessArea.StockControl, true, true)]));
        var viewState = new InMemoryViewStateStore();
        var choices = UseCase<IStockControlQueries>(keeper);
        var services = new StockAdjustmentServices(UseCase<IStockAdjustmentQueries>(keeper), adjustments, choices);
        using var adjusted = new AdjustmentsState(services, current, viewState, Clock, Logger);
        using var wasted = new WastageState(services, current, viewState, Clock, Logger);
        using var moved = new StockTransfersState(UseCase<IStockTransferQueries>(keeper), UseCase<IStockTransferEditor>(keeper), choices, viewState, Clock, Logger);
        using var counted = new CountSheetsState(new CountSheetServices(UseCase<ICountSheetQueries>(keeper), counts, choices), current, viewState, Clock, Logger);
        await adjusted.LoadCommand.ExecuteAsync();
        await wasted.LoadCommand.ExecuteAsync();
        await moved.LoadCommand.ExecuteAsync();
        await counted.LoadCommand.ExecuteAsync();

        Shown(adjusted.List).Should().Equal(("ADJ-2026-0001", "Posted", Day(5), user.FullName, false), (null, "Draft", Day(4), user.FullName, true));
        adjusted.List.Rows[1].Title.Should().Be("—", "a draft is numbered as it is posted");
        Shown(wasted.List).Should().Equal((null, "Draft", Day(6), user.FullName, true));
        Shown(moved.List).Should().Equal((null, "Draft", Day(7), "To the front", true));
        Shown(counted.List).Should().Equal(("CS-2026-0002", "Completed", Day(2), null, false), ("CS-2026-0001", "Counting", Day(1), "Year end", false));

        await adjusted.List.SortByCommand.ExecuteAsync(FormsColumn.Status);
        adjusted.List.Rows.Select(r => r.Entry.Status).Should().Equal(["Draft", "Posted"], "what is still to do comes first");
        using var again = new WastageState(services, current, viewState, Clock, Logger);
        again.List.SortedBy.Should().Be(FormsColumn.Date, "each list keeps an order of its own");
    });
}
