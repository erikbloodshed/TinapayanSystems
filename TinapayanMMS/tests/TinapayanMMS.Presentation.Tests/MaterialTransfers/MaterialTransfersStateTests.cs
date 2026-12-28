using System.Globalization;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.MaterialTransfers;
using TinapayanMMS.Presentation.Printing;
using TinapayanMMS.Presentation.StockReturns;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.StockReturns;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Presentation.Tests.MaterialTransfers;

/// <summary>
/// The Material Transfers and Returns views over the use cases in process (docs/adr/0050): a department's slip saved as a
/// draft, transferred, reopened and transferred again, then what came back of it returned to storage, and what came from
/// the supplier returned to it.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class MaterialTransfersStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly TestClock Clock = new(new DateTime(2026, 12, 9, 8, 0, 0));
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    [Test]
    public Task Save_keeps_a_draft_Transfer_moves_it_and_locks_it_and_after_a_Reopen_only_the_difference_moves() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var view = await ViewAsync(keeper, w.KeeperUser);

        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        form.Departments.Select(d => d.Name).Should().Equal(["Kitchen", "Production"], "a department out of use isn't offered");
        form.Department = form.Departments.Single(d => d.Name == "Production");
        form.SlipNumber = "0412";
        form.Location!.Name.Should().Be("Warehouse");
        var line = form.NewLine();
        line.Item = form.Choices.Items.Single();
        form.Lines.Add(line);
        line.Unit!.Abbreviation.Should().Be("bag", "a transfer starts in the item's issuing unit");
        form.PlacesFor(line).Select(p => p.Text).Should().Equal("Warehouse/A1 · 80 kg", "Warehouse/B2 · 60 kg");
        line.Place!.Sublocation.Should().Be("A1", "the item's own shelf first");
        line.IssuedOn.Should().Be(new DateOnly(2026, 12, 9), "a row takes the transfer's date");
        line.Quantity = 2m;
        await form.SaveCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Number, form.Status, form.CanEditLines).Should().Be(("MT-2026-0001", MaterialTransferStatus.Draft, true));
        (await OnHandAsync(w)).Should().Be(140m, "Save moves no stock");

        await form.TransferCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Status, form.CanEditLines, form.SuccessMessage).Should().Be(
            (MaterialTransferStatus.Transferred, false, "MT-2026-0001 transferred. Stock deducted."));
        form.TransferredTextOf(form.Lines.Single()).Should().Be("2");
        form.TransferredOf(form.Lines.Single()).Should().Be(2m);
        (await OnHandAsync(w)).Should().Be(90m, "2 bags of 25 kg");
        await view.LoadCommand.ExecuteAsync();
        var listed = view.List.Rows.Should().ContainSingle().Which.Entry;
        (listed.Number, listed.Status, listed.About, listed.StatusNote).Should().Be(("MT-2026-0001", "Transferred", "Production · slip 0412", (string?)null));

        await form.ReopenCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        (form.Status, form.CanEditLines).Should().Be((MaterialTransferStatus.Draft, true));
        (await OnHandAsync(w)).Should().Be(90m, "Reopen moves no stock");
        form.Lines.Single().Quantity = 1m;
        form.TransferredTextOf(form.Lines.Single()).Should().Be("2 *", "the row differs from what it moved");
        form.TransferredOf(form.Lines.Single()).Should().Be(2m);
        await form.TransferCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Status, form.TransferredTextOf(form.Lines.Single())).Should().Be((MaterialTransferStatus.Transferred, "1"));
        (await OnHandAsync(w)).Should().Be(115m, "the bag taken off came back");
    });

    [Test]
    public Task A_return_to_storage_picks_what_the_department_took_and_a_return_to_the_supplier_what_came_from_it() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await UseCase<IMaterialTransferEditor>(keeper).TransferAsync(new MaterialTransferSaveRequest(new MaterialTransferDetail(
            0, string.Empty, MaterialTransferStatus.Draft, new DateOnly(2026, 12, 9), w.Production, Location.WarehouseId, null, null, null, 0, null, null,
            [new IssuedLineDetail(0, w.Flour, w.Kg, 20m, Location.WarehouseId, "B2", new DateOnly(2026, 12, 9))]), null), Cancellation);
        using var returns = await ReturnsAsync(keeper, w.KeeperUser);

        await returns.List.NewFormCommand.ExecuteAsync();
        var back = returns.Form!;
        back.Direction = ReturnDirection.ToStorage;
        back.Department = back.Departments.Single(d => d.Name == "Production");
        await back.WhenIdleAsync();
        back.SourceChoices.Select(c => c.Text).Should().Equal("MT-2026-0001 · Flour · Warehouse/B2 · 20 of 20 kg left");
        var row = back.NewLine();
        back.Lines.Add(row);
        row.SourceLineId = back.SourceChoices.Single().Source.SourceLineId;
        (row.Location?.Name, row.Sublocation, row.Quantity).Should().Be(("Warehouse", "B2", (decimal?)20m), "it starts where it left, with all that's left of it");
        row.Quantity = 5m;
        back.CanPickParty.Should().BeFalse("who it's for stays once a line is typed");
        await back.SaveCommand.ExecuteAsync();
        (back.Number, await OnHandAsync(w)).Should().Be(("RTN-2026-0001", 120m), "Save moves no stock: 140 came, 20 went");
        await back.ReturnCommand.ExecuteAsync();

        back.ErrorMessage.Should().BeNull();
        (back.Status, back.CanEditLines, back.ReturnedTextOf(back.Lines.Single())).Should().Be((ReturnStatus.Returned, false, "5"));
        (back.ReturnedOf(back.Lines.Single()), back.ReturnedOf(new ReturnLineRow())).Should().Be((5m, (decimal?)null), "its column is sorted by the figure");
        (await OnHandAsync(w)).Should().Be(125m, "5 kg back in stock");

        await returns.List.NewFormCommand.ExecuteAsync();
        var toMills = returns.Form!;
        toMills.Direction.Should().Be(ReturnDirection.ToSupplier);
        toMills.Supplier = toMills.Suppliers.Single();
        await toMills.WhenIdleAsync();
        toMills.SourceChoices.Should().HaveCount(2, "what came in on each line of the order");
        var sent = toMills.NewLine();
        toMills.Lines.Add(sent);
        sent.SourceLineId = toMills.SourceChoices.Single(c => c.Source.Sublocation == "A1").Source.SourceLineId;
        sent.Quantity = 10m;
        sent.Reason = "Wet sacks";
        await toMills.ReturnCommand.ExecuteAsync();

        toMills.ErrorMessage.Should().BeNull();
        (toMills.Number, toMills.SuccessMessage).Should().Be(("RTN-2026-0002", "RTN-2026-0002 returned to Mills Co. Stock deducted."));
        (await OnHandAsync(w)).Should().Be(115m, "10 kg went back to the mill");
        await returns.LoadCommand.ExecuteAsync();
        returns.List.Rows.Select(r => (r.Entry.Status, r.Entry.About)).Should().BeEquivalentTo([("Returned", "Mills Co · to supplier"), ("Returned", "Production · to storage")]);
    });

    [Test]
    public Task Where_the_shop_allows_it_Transfer_asks_before_it_takes_a_place_below_zero_counting_only_the_difference() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var stores = UseCase<IStoresSettingsEditor>(keeper);
        await stores.SaveAsync((await stores.GetAsync(Cancellation)) with { AllowsNegativeStock = true }, Cancellation);
        using var view = await ViewAsync(keeper, w.KeeperUser);
        var asked = new List<string>();
        view.ConfirmDelete.RegisterHandler(q =>
        {
            asked.Add(q.Input);
            q.SetOutput(true);
        });
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        form.Department = form.Departments.Single(d => d.Name == "Production");
        var line = form.NewLine();
        line.Item = form.Choices.Items.Single();
        form.Lines.Add(line);
        line.Quantity = 2m;

        await form.TransferCommand.ExecuteAsync();
        asked.Should().BeEmpty("2 bags are 50 of the 80 kg on A1");
        await form.ReopenCommand.ExecuteAsync();
        await view.LoadCommand.ExecuteAsync();
        asked.Clear();
        form.Lines.Single().Quantity = 4m;
        await form.TransferCommand.ExecuteAsync();

        asked.Should().ContainSingle().Which.Should().StartWith(
            "This takes stock below 0. Flour at Warehouse/A1: 30 kg on hand, 50 kg going out, leaving -20 kg.",
            "only the 2 bags more go now, against the 30 kg left");
        form.ErrorMessage.Should().BeNull();
        (await OnHandAsync(w)).Should().Be(40m);
    });

    [Test]
    public Task A_department_typed_that_isnt_one_is_offered_and_added() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var view = await ViewAsync(keeper, w.KeeperUser);
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        var asked = new List<string>();
        form.PromptForNewDepartment.RegisterHandler(q =>
        {
            asked.Add(q.Input);
            q.SetOutput(q.Input);
        });

        form.DepartmentPicker.Begin();
        form.DepartmentSearchText = "Packaging";
        form.DepartmentPicker.Pick(null);
        await form.DepartmentPicker.CommitAsync();
        await form.WhenIdleAsync();

        asked.Should().Equal("Packaging");
        (form.Department?.Name, form.SuccessMessage, form.ErrorMessage).Should().Be(("Packaging", "Packaging was added.", null));
        form.Departments.Select(d => d.Name).Should().Equal(["Kitchen", "Packaging", "Production"]);
    });

    private static async Task<decimal> OnHandAsync(World w) => (await UseCase<IStockQueries>(w.Keeper).GetItemStockAsync(w.Flour, Cancellation)).Total;

    private static async Task<MaterialTransfersState> ViewAsync(ServiceProvider services, SignedInUser user)
    {
        var current = new CurrentUserState();
        current.Set(user);
        var view = new MaterialTransfersState(
            new Transferring(UseCase<IMaterialTransferQueries>(services), UseCase<IMaterialTransferEditor>(services), UseCase<IDepartmentEditor>(services)), current, new InMemoryViewStateStore(), Clock, Logger);
        view.ConfirmDelete.RegisterHandler(q => q.SetOutput(true));
        await view.LoadCommand.ExecuteAsync();
        await view.WhenIdleAsync();
        return view;
    }

    private static async Task<StockReturnsState> ReturnsAsync(ServiceProvider services, SignedInUser user)
    {
        var current = new CurrentUserState();
        current.Set(user);
        var view = new StockReturnsState(UseCase<IStockReturnQueries>(services), UseCase<IStockReturnEditor>(services), current, new InMemoryViewStateStore(), Clock, Logger);
        view.ConfirmDelete.RegisterHandler(q => q.SetOutput(true));
        await view.LoadCommand.ExecuteAsync();
        await view.WhenIdleAsync();
        return view;
    }

    private sealed record World(ServiceProvider Keeper, SignedInUser KeeperUser, int Flour, int Kg, int Production);

    // Flour, issued in bags of 25 kg, 80 kg on its own shelf Warehouse/A1 and 60 kg on B2, from Mills Co.
    private async Task<World> WorldAsync()
    {
        var keeperUser = await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.MaterialTransfers, edit: true), Right(AccessArea.Returns, edit: true),
        ]);
        var keeper = UseCasesAs(keeperUser);
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "bag", "bag")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation);
        await UseCase<IDepartmentEditor>(keeper).SaveAsync(
            new([new DepartmentDetail(0, "Production", true), new DepartmentDetail(0, "Kitchen", true), new DepartmentDetail(0, "Utilities", false)], [], []), Cancellation);
        var production = (await UseCase<IDepartmentEditor>(keeper).GetAllAsync(Cancellation)).Single(d => d.Name == "Production").Id;
        var (kg, bag) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "bag").Id);
        var flour = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, null, null, bag, 25m, null, null, null, null, Location.WarehouseId, "A1", null, true, null, null, []), null), Cancellation);
        var mills = await UseCase<ISupplierEditor>(keeper).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(keeper), mills, new DateOnly(2026, 12, 9), Came(flour, kg, 80m, Location.WarehouseId, "A1", null),
            Came(flour, kg, 60m, Location.WarehouseId, "B2", null));
        return new World(keeper, Signed(keeperUser), flour, kg, production);
    }

    private static SignedInUser Signed(User user) =>
        new(user.Id, user.UserName, user.FullName, user.IsAdministrator, [.. user.Rights.Select(r => new AreaRight(r.Area, r.CanView, r.CanEdit))]);

    [Test]
    public Task A_transfer_adds_up_what_its_lines_cost_and_says_which_it_can_t() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await using (var db = CreateDbContext())
        {
            await db.Set<SupplierItem>().ExecuteDeleteAsync(Cancellation);
        }

        await SeedSupplierPriceAsync(w.Flour, (await UseCase<ISupplierEditor>(keeper).ListAsync(Cancellation)).Single().Id, 52.75m);
        using var view = await ViewAsync(keeper, w.KeeperUser);
        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        form.TotalText.Should().BeNull("nothing is typed");
        form.Department = form.Departments.Single(d => d.Name == "Production");
        var row = form.NewLine();
        form.Lines.Add(row);
        row.Item = form.Choices.Items.Single(i => i.Id == w.Flour);
        (form.UnitCostOf(row), form.AmountOf(row)).Should().Be((1318.75m, (decimal?)null), "a bag of 25 kg, none of it yet");
        form.TotalText.Should().BeNull();
        row.Quantity = 2m;
        row.Unit = form.UnitsFor(row).Single(u => u.Id == w.Kg);
        (form.UnitCostOf(row), form.AmountOf(row)).Should().Be((52.75m, 105.5m));
        form.TotalText.Should().Be(105.5m.ToString("N2", CultureInfo.CurrentCulture));

        await form.TransferCommand.ExecuteAsync();
        form.ErrorMessage.Should().BeNull();
        await using (var db = CreateDbContext())
        {
            await db.Set<SupplierItem>().ExecuteUpdateAsync(set => set.SetProperty(s => s.LastPrice, 2000m), Cancellation);
        }

        await view.LoadCommand.ExecuteAsync();
        form.UnitCostOf(form.Lines.Single()).Should().Be(52.75m, "what it left at");
        var printed = FormPrintouts.Of(form, new DateTime(2026, 12, 9)).Tables.Single();
        printed.Columns.Select(c => c.Header).Should().Equal("Item", "Quantity", "Unit", "Place", "Date", "Transferred", "Unit Cost", "Amount");
        printed.Total.Should().Equal("Total", "", "", "", "", "", "", 105.5m.ToString("N2", CultureInfo.CurrentCulture));
        printed.Note.Should().BeNull();

        await using (var db = CreateDbContext())
        {
            await db.Set<IssuedLine>().ExecuteUpdateAsync(set => set.SetProperty(l => l.SettledUnitCost, (decimal?)null).SetProperty(l => l.SettledCostFactor, (decimal?)null), Cancellation);
        }

        await form.ReopenCommand.ExecuteAsync();
        form.UnitCostOf(form.Lines.Single()).Should().Be(2000m, "one from before costs were kept takes today's once it's a draft again");
    });
}
