using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.MaterialTransfers;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.Settings;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.Presentation.StockControl;
using TinapayanMMS.Presentation.StockReturns;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Data;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockControl;
using TinapayanMMS.UseCases.StockReturns;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Presentation.Tests.Saving;

/// <summary>A new record saved again as the network lost the server's answer (docs/adr/0054): the screen sends the same key, so it's made once.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class SentAgainTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly TestClock Clock = new(new DateTime(2026, 12, 9, 8, 0, 0));
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    [Test]
    public Task A_transfer_whose_answer_was_lost_takes_the_stock_out_once_and_the_next_new_one_is_its_own() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        var (editor, network) = LosesAnswers.Before<IMaterialTransferEditor>(UseCase<IMaterialTransferEditor>(admin));
        using var view = new MaterialTransfersState(
            new Transferring(UseCase<IMaterialTransferQueries>(admin), editor, UseCase<IDepartmentEditor>(admin)), w.User, new InMemoryViewStateStore(), Clock, Logger);
        await view.LoadCommand.ExecuteAsync();

        async Task<MaterialTransferForm> NewAsync()
        {
            await view.List.NewFormCommand.ExecuteAsync();
            var form = view.Form!;
            form.Department = form.Departments.Single();
            var line = form.NewLine();
            line.Item = form.Choices.Items.Single();
            form.Lines.Add(line);
            line.Quantity = 10m;
            return form;
        }

        var form = await NewAsync();
        network.Loses = true;
        await form.TransferCommand.ExecuteAsync();
        form.ErrorMessage.Should().Be("Cannot reach MMS Server at OFFICE. Check it is on, then try again.");
        (await OnHandAsync(w)).Should().Be(90m, "the server had saved it");
        network.Loses = false;
        await form.TransferCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Number, form.Status).Should().Be(("MT-2026-0001", MaterialTransferStatus.Transferred));
        (await OnHandAsync(w)).Should().Be(90m);

        var next = await NewAsync();
        await next.TransferCommand.ExecuteAsync();
        (next.ErrorMessage, next.Number).Should().Be(((string?)null, "MT-2026-0002"));
        (await OnHandAsync(w)).Should().Be(80m, "one just like it, typed after, is another");
    });

    [Test]
    public Task A_new_form_changed_after_its_answer_was_lost_says_it_was_saved_and_keeps_what_was_typed() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        var (editor, network) = LosesAnswers.Before<IMaterialTransferEditor>(UseCase<IMaterialTransferEditor>(admin));
        using var view = new MaterialTransfersState(
            new Transferring(UseCase<IMaterialTransferQueries>(admin), editor, UseCase<IDepartmentEditor>(admin)), w.User, new InMemoryViewStateStore(), Clock, Logger);
        await view.LoadCommand.ExecuteAsync();
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        form.Department = form.Departments.Single();
        network.Loses = true;
        await form.SaveCommand.ExecuteAsync();
        network.Loses = false;
        form.ReceivedBy = "Juan";

        await form.SaveCommand.ExecuteAsync();

        (form.ErrorMessage, form.ReceivedBy).Should().Be(("Already saved, without your last changes. Open it from the list.", "Juan"));
        await Settle.UntilAsync(view, () => view.List.Rows.Any(r => !r.IsNew));
        view.List.Rows.Where(r => !r.IsNew).Should().ContainSingle("the list was read again, so it is there to open");
    });

    [Test]
    public Task Every_new_forms_save_sent_again_has_the_same_key_and_another_new_one_its_own() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        var (transfers, transferred) = Unreachable<IMaterialTransferEditor>();
        var (returns, returned) = Unreachable<IStockReturnEditor>();
        var (orders, ordered) = Unreachable<IPurchaseOrderEditor>();
        var (adjustments, adjusted) = Unreachable<IStockAdjustmentEditor>();
        var (moves, moved) = Unreachable<IStockTransferEditor>();
        var (counts, counted) = Unreachable<ICountSheetEditor>();
        var choices = UseCase<IStockControlQueries>(admin);
        var viewState = new InMemoryViewStateStore();
        using var transferView = new MaterialTransfersState(
            new Transferring(UseCase<IMaterialTransferQueries>(admin), transfers, UseCase<IDepartmentEditor>(admin)), w.User, viewState, Clock, Logger);
        using var returnView = new StockReturnsState(UseCase<IStockReturnQueries>(admin), returns, w.User, viewState, Clock, Logger);
        using var orderView = new PurchaseOrdersState(
            UseCase<IPurchaseOrderQueries>(admin), new PurchaseOrderEditors(orders, UseCase<IPurchaseOrderStockEditor>(admin), UseCase<IItemEditor>(admin)), w.User, viewState, Clock, Logger);
        using var wastageView = new WastageState(new StockAdjustmentServices(UseCase<IStockAdjustmentQueries>(admin), adjustments, choices), w.User, viewState, Clock, Logger);
        using var moveView = new StockTransfersState(UseCase<IStockTransferQueries>(admin), moves, choices, viewState, Clock, Logger);
        using var countView = new CountSheetsState(new CountSheetServices(UseCase<ICountSheetQueries>(admin), counts, choices), w.User, viewState, Clock, Logger);

        await SendsOneKeyAsync(transferView, transferView.List.NewFormCommand, f => f.Remarks = "x", f => f.SaveCommand, () => transferred.Sent.Select(r => ((MaterialTransferSaveRequest)r!).SaveKey));
        await SendsOneKeyAsync(returnView, returnView.List.NewFormCommand, f => f.Remarks = "x", f => f.SaveCommand, () => returned.Sent.Select(r => ((StockReturnSaveRequest)r!).SaveKey));
        await SendsOneKeyAsync(orderView, orderView.List.NewFormCommand, f => f.Remarks = "x", f => f.SaveCommand, () => ordered.Sent.Select(r => ((PurchaseOrderSaveRequest)r!).SaveKey));
        await SendsOneKeyAsync(wastageView, wastageView.List.NewFormCommand, f => f.Remarks = "x", f => f.SaveCommand, () => adjusted.Sent.Select(r => ((StockAdjustmentSaveRequest)r!).SaveKey));
        await SendsOneKeyAsync(moveView, moveView.List.NewFormCommand, f => f.Remarks = "x", f => f.SaveCommand, () => moved.Sent.Select(r => ((StockTransferSaveRequest)r!).SaveKey));
        await SendsOneKeyAsync(countView, countView.List.NewFormCommand, f => f.Remarks = "x", f => f.SaveCommand, () => counted.Sent.Select(r => ((CountSheetSaveRequest)r!).SaveKey));
    });

    [Test]
    public Task Reorder_Stock_whose_answer_was_lost_makes_its_orders_once_and_with_a_quantity_changed_since_says_so() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        await UseCase<IDataTransfer>(admin).ImportAsync(new(DataKind.Catalog, "Supplier,Item,Last Price\r\nMills Co,Flour,50\r\n"), Cancellation);
        var (orders, network) = LosesAnswers.Before<IPurchaseOrderEditor>(UseCase<IPurchaseOrderEditor>(admin));
        using var view = new PurchaseOrdersState(
            UseCase<IPurchaseOrderQueries>(admin), new PurchaseOrderEditors(orders, UseCase<IPurchaseOrderStockEditor>(admin), UseCase<IItemEditor>(admin)),
            w.User, new InMemoryViewStateStore(), Clock, Logger);
        await view.LoadCommand.ExecuteAsync();
        await view.Reorder.LoadCommand.ExecuteAsync();

        network.Loses = true;
        await view.Reorder.MakeCommand.ExecuteAsync();
        view.Reorder.ErrorMessage.Should().StartWith("Cannot reach MMS Server");
        network.Loses = false;
        var suggested = view.Reorder.Rows.Single().Quantity;
        view.Reorder.Rows.Single().Quantity = 1m;
        await view.Reorder.MakeCommand.ExecuteAsync();

        view.Reorder.ErrorMessage.Should().Be("Orders already created, without your last changes.");
        view.Reorder.Rows.Should().BeEmpty("it is on order now");
        var made = (await UseCase<IPurchaseOrderQueries>(admin).ListAsync(Cancellation)).Where(o => o.Status == PurchaseOrderStatus.Placed).Should().ContainSingle().Which;
        (await UseCase<IPurchaseOrderQueries>(admin).GetAsync(made.Id, Cancellation)).Lines.Single().Quantity.Should().Be(suggested);
    });

    [Test]
    public Task Reorder_Stock_says_when_the_orders_it_made_couldnt_be_opened() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        await UseCase<IDataTransfer>(admin).ImportAsync(new(DataKind.Catalog, "Supplier,Item,Last Price\r\nMills Co,Flour,50\r\n"), Cancellation);
        var (queries, network) = LosesAnswers.Before<IPurchaseOrderQueries>(UseCase<IPurchaseOrderQueries>(admin));
        using var view = new PurchaseOrdersState(
            queries, new PurchaseOrderEditors(UseCase<IPurchaseOrderEditor>(admin), UseCase<IPurchaseOrderStockEditor>(admin), UseCase<IItemEditor>(admin)),
            w.User, new InMemoryViewStateStore(), Clock, Logger);
        await view.LoadCommand.ExecuteAsync();
        await view.Reorder.LoadCommand.ExecuteAsync();

        network.Loses = true;
        await view.Reorder.MakeCommand.ExecuteAsync();

        view.Reorder.ErrorMessage.Should().Be("1 purchase order created, but not all opened. See Purchase Orders.");
        view.Reorder.SuccessMessage.Should().BeNull();
        (await UseCase<IPurchaseOrderQueries>(admin).ListAsync(Cancellation)).Count(o => o.Status == PurchaseOrderStatus.Placed).Should().Be(1);
    });

    [Test]
    public Task Reorder_Stock_read_again_after_a_lost_answer_still_makes_its_orders_once() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        await UseCase<IDataTransfer>(admin).ImportAsync(new(DataKind.Catalog, "Supplier,Item,Last Price\r\nMills Co,Flour,50\r\n"), Cancellation);
        var (orders, network) = LosesAnswers.Before<IPurchaseOrderEditor>(UseCase<IPurchaseOrderEditor>(admin));
        using var view = new PurchaseOrdersState(
            UseCase<IPurchaseOrderQueries>(admin), new PurchaseOrderEditors(orders, UseCase<IPurchaseOrderStockEditor>(admin), UseCase<IItemEditor>(admin)),
            w.User, new InMemoryViewStateStore(), Clock, Logger);
        await view.LoadCommand.ExecuteAsync();
        await view.Reorder.LoadCommand.ExecuteAsync();
        network.Loses = true;
        await view.Reorder.MakeCommand.ExecuteAsync();
        network.Loses = false;

        // Still due when it's read again, as it is while the first try hasn't been saved yet.
        var flour = await UseCase<IItemQueries>(admin).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(admin).SaveAsync(new ItemSaveRequest(flour with { ReorderPoint = 5000m }, flour.UpdatedAt), Cancellation);
        await view.Reorder.LoadCommand.ExecuteAsync();
        view.Reorder.Rows.Should().ContainSingle();
        await view.Reorder.MakeCommand.ExecuteAsync();
        (await PlacedAsync()).Should().Be(1, "the first try made it");

        await view.Reorder.LoadCommand.ExecuteAsync();
        await view.Reorder.MakeCommand.ExecuteAsync();
        view.Reorder.ErrorMessage.Should().BeNull();
        (await PlacedAsync()).Should().Be(2, "that one was answered, so this is another");

        async Task<int> PlacedAsync() => (await UseCase<IPurchaseOrderQueries>(admin).ListAsync(Cancellation)).Count(o => o.Status == PurchaseOrderStatus.Placed);
    });

    [Test]
    public Task Opening_stock_picked_again_as_its_answer_was_lost_is_posted_once_and_picked_again_after_that_twice() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        var (transfer, network) = LosesAnswers.Before<IDataTransfer>(UseCase<IDataTransfer>(admin));
        var state = new DataState(transfer, Clock, Logger);
        state.OpenFile.RegisterHandler(q => q.SetOutput("Item,Location,Sublocation,Quantity,Unit\r\nFlour,Warehouse,B2,5,kg\r\n"));

        network.Loses = true;
        await state.ImportCommand.ExecuteAsync(DataKind.Stock);
        state.ErrorMessage.Should().StartWith("Cannot reach MMS Server");
        network.Loses = false;
        await state.ImportCommand.ExecuteAsync(DataKind.Stock);

        state.ErrorMessage.Should().BeNull();
        state.SuccessMessage.Should().Be("Posted 1 line of opening stock as ADJ-2026-0001.");
        (await OnHandAsync(w)).Should().Be(105m);
        await state.ImportCommand.ExecuteAsync(DataKind.Stock);
        (await OnHandAsync(w)).Should().Be(110m);
    });

    [Test]
    public Task Another_stock_file_after_a_lost_answer_is_refused_once_though_items_were_imported_between() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var admin = w.Admin;
        var (transfer, network) = LosesAnswers.Before<IDataTransfer>(UseCase<IDataTransfer>(admin));
        var state = new DataState(transfer, Clock, Logger);
        var file = "Item,Location,Sublocation,Quantity,Unit\r\nFlour,Warehouse,B2,5,kg\r\n";
        state.OpenFile.RegisterHandler(q => q.SetOutput(file));
        network.Loses = true;
        await state.ImportCommand.ExecuteAsync(DataKind.Stock);
        network.Loses = false;
        file = "Name,Standard Unit\r\nSalt,kg\r\n";
        await state.ImportCommand.ExecuteAsync(DataKind.Items);
        state.ErrorMessage.Should().BeNull();

        file = "Item,Location,Sublocation,Quantity,Unit\r\nFlour,Warehouse,B2,6,kg\r\n";
        await state.ImportCommand.ExecuteAsync(DataKind.Stock);
        state.ErrorMessage.Should().Be("The last file was already posted. Check Adjustments before importing another.");
        (await OnHandAsync(w)).Should().Be(105m);

        await state.ImportCommand.ExecuteAsync(DataKind.Stock);
        state.ErrorMessage.Should().BeNull();
        (await OnHandAsync(w)).Should().Be(111m, "told, the user means it");
    });

    private static async Task SendsOneKeyAsync<TForm>(
        RecordViewState<TForm> view, ScreenCommand startNew, Action<TForm> type, Func<TForm, ScreenCommand> save, Func<IEnumerable<Guid?>> sent)
        where TForm : ScreenState, ITabForm, IDisposable
    {
        await view.LoadCommand.ExecuteAsync();
        for (var form = 0; form < 2; form++)
        {
            await startNew.ExecuteAsync();
            await view.WhenIdleAsync();
            type(view.Form!);
            await save(view.Form!).ExecuteAsync();
            await save(view.Form!).ExecuteAsync();
        }

        var keys = sent().ToList();
        keys.Should().HaveCount(4, typeof(TForm).Name).And.NotContainNulls(typeof(TForm).Name);
        (keys[0] == keys[1], keys[2] == keys[3], keys[1] == keys[2]).Should().Be((true, true, false), typeof(TForm).Name);
    }

    // A use case never reached: nothing is saved, and what's sent to it is kept.
    private static (T UseCase, LosesAnswers<T> Network) Unreachable<T>()
        where T : class
    {
        var (useCase, network) = LosesAnswers.Before<T>(null);
        network.Loses = true;
        return (useCase, network);
    }

    private static async Task<decimal> OnHandAsync(World w) => (await UseCase<IStockQueries>(w.Admin).GetItemStockAsync(w.Flour, Cancellation)).Total;

    private sealed record World(ServiceProvider Admin, CurrentUserState User, int Flour);

    // 100 kg of flour come from the mill, of which 150 is the reorder point.
    private async Task<World> WorldAsync()
    {
        var user = await SeedUserAsync("admin", isAdministrator: true);
        var admin = UseCasesAs(user, Clock);
        await UseCase<IUnitOfMeasureEditor>(admin).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(admin).GetAllAsync(Cancellation)).Single().Id;
        await SeedDepartmentAsync("Production");
        var mills = await UseCase<ISupplierEditor>(admin).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(admin).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, null, null, null, null, 150m, 300m, mills, null, Location.WarehouseId, "A1", null, true, null, null, []), null), Cancellation);
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(admin), mills, new DateOnly(2026, 12, 9), Came(flour, kg, 100m, Location.WarehouseId, "A1"));
        var current = new CurrentUserState();
        current.Set(new SignedInUser(user.Id, user.UserName, user.FullName, true, []));
        return new World(admin, current, flour);
    }
}
