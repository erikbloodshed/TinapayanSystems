using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using Tinapayan.Shared.Testing.Screens;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Requisitions;
using TinapayanMMS.Presentation.Returns;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Returns;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Tests.Requisitions;

/// <summary>The Requisitions view over the use cases in process: a department's slip typed in and released at once.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RequisitionsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly TestClock Clock = new(new DateTime(2026, 12, 9, 8, 0, 0));
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    [Test]
    public Task A_slip_typed_in_starts_in_the_issuing_unit_and_Release_saves_it_proposes_the_earliest_expiry_first_and_numbers_it() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var view = await ViewAsync(keeper, w.KeeperUser);

        await view.List.NewFormCommand.ExecuteAsync();
        var form = view.Form!;
        form.Departments.Select(d => d.Name).Should().Equal(["Kitchen", "Production"], "a department out of use isn't offered");
        form.Department = form.Departments.Single(d => d.Name == "Production");
        form.SlipNumber = "0412";
        form.IssueFrom!.Name.Should().Be("Warehouse");
        var line = form.NewLine();
        line.Item = form.Choices.Items.Single();
        form.Lines.Add(line);
        line.Unit!.Abbreviation.Should().Be("bag", "a requisition starts in the item's issuing unit");
        line.Quantity = 4m;
        form.CanRelease.Should().BeTrue("Release saves it first");
        await form.ReleaseCommand.ExecuteAsync();
        await form.Release.WhenIdleAsync();

        form.ErrorMessage.Should().BeNull();
        (form.EditingId > 0, form.Number, form.CanEditLines).Should().Be((true, (string?)null, false), "saved, and held as it is while the panel shows");
        form.Release.Rows.Select(r => (r.Lot!.LotNumber, r.Quantity)).Should().Equal(("SOON", (decimal?)80m), ("LATE", (decimal?)20m));
        form.Release.Totals.Single().Should().Be(("Flour: 100 kg to release, 100 kg picked", false));
        form.Release.ConfirmDelete.RegisterHandler(q => q.SetOutput(true));
        form.Release.ReceivedBy = "Juan";
        await form.Release.PostCommand.ExecuteAsync();
        await form.WhenIdleAsync();

        form.Release.ErrorMessage.Should().BeNull();
        (form.IsReleasing, form.Status, form.Number, form.SlipNumber).Should().Be((false, RequisitionStatus.Released, "MRS-2026-0001", "0412"));
        form.SuccessMessage.Should().Be("MRS-2026-0001 is released as MIS-2026-0001: its lots are out of stock.");
        form.ReleasedTextOf(form.Lines.Single()).Should().Be("4", "4 bags of 25 kg");
        await view.LoadCommand.ExecuteAsync();
        view.List.Tree.Folder(RequisitionsState.ReleasedFolder).Children.Should().ContainSingle();

        using var returns = new StoresReturnsState(UseCase<IStoresReturnQueries>(keeper), UseCase<IStoresReturnEditor>(keeper), Clock, Logger);
        returns.ConfirmDelete.RegisterHandler(q => q.SetOutput(true));
        await returns.LoadCommand.ExecuteAsync();
        await returns.List.NewFormCommand.ExecuteAsync();
        var back = returns.Form!;
        back.Departments.Select(d => d.Name).Should().Equal("Production");
        back.Department = back.Departments.Single();
        var row = back.NewLine();
        row.Released = back.ReleasedFor(row).Single(l => l.LotNumber == "LATE");
        row.Quantity = 5m;
        back.Lines.Add(row);
        back.ReleasedText(row.Released).Should().Be("MIS-2026-0001 · Flour · LATE · Warehouse/A1 · 20 kg out");
        await back.PostCommand.ExecuteAsync();

        back.ErrorMessage.Should().BeNull();
        back.Number.Should().Be("RTS-2026-0001");
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(45m, "140 received, 100 released, 5 back");
    });

    [Test]
    public Task A_department_typed_that_isnt_one_is_offered_and_added_and_one_out_of_use_is_pointed_to() => UiThread.RunAsync(async () =>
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

        form.DepartmentPicker.Begin();
        form.DepartmentSearchText = "utilities";
        form.DepartmentPicker.Pick(null);
        await form.DepartmentPicker.CommitAsync();

        asked.Should().ContainSingle("a department out of use isn't added again");
        form.Department!.Name.Should().Be("Packaging");
        form.ErrorMessage.Should().Be("Utilities is out of use. Tick Active on it in Settings → Departments to raise requisitions for it again.");
    });

    [Test]
    public Task One_from_before_that_waited_for_approval_is_to_release_and_is_cancelled_with_why() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var bag = (await UseCase<IRequisitionQueries>(keeper).GetChoicesAsync(Cancellation)).Units.Single(u => u.Abbreviation == "bag").Id;
        var id = await UseCase<IRequisitionEditor>(keeper).SaveAsync(new RequisitionSaveRequest(new RequisitionDetail(
            0, null, RequisitionStatus.Draft, new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 9), w.Production, Location.WarehouseId, null, null, 0, null, null,
            [new RequisitionLineDetail(0, w.Flour, bag, 2m)]), null), Cancellation);
        await using (var db = CreateDbContext())
        {
            await db.Requisitions.Where(r => r.Id == id).ExecuteUpdateAsync(set => set.SetProperty(r => r.Status, RequisitionStatus.Submitted).SetProperty(r => r.Number, "MRS-2026-0001"), Cancellation);
        }

        using var view = await ViewAsync(keeper, w.KeeperUser);
        view.List.Tree.Folder(RequisitionsState.ToReleaseFolder).Children.Should().ContainSingle();
        view.OpenRecord(id);
        await Settle.UntilAsync(view.Form!, () => view.Form!.AreDetailsReady && view.Form.EditingId == id);
        var form = view.Form!;

        (form.Status, form.CanEditLines, form.CanRelease, form.CancelCommand.CanExecute(), form.DeleteCommand.CanExecute()).Should().Be(
            (RequisitionStatus.Draft, true, true, true, false));
        form.AskReason.RegisterHandler(q => q.SetOutput("Made from yesterday's leftovers"));
        await form.CancelCommand.ExecuteAsync();
        await view.LoadCommand.ExecuteAsync();

        view.List.Tree.Folder(RequisitionsState.CancelledFolder).Children.Should().ContainSingle();
    });

    private static async Task<RequisitionsState> ViewAsync(ServiceProvider services, SignedInUser user)
    {
        var current = new CurrentUserState();
        current.Set(user);
        var view = new RequisitionsState(
            new Requisitioning(UseCase<IRequisitionQueries>(services), UseCase<IRequisitionEditor>(services), UseCase<IDepartmentEditor>(services)), new Releasing(UseCase<IReleaseQueries>(services), UseCase<IReleaseEditor>(services), Logger), current,
            Clock, Logger);
        view.ConfirmDelete.RegisterHandler(q => q.SetOutput(true));
        await view.LoadCommand.ExecuteAsync();
        await view.WhenIdleAsync();
        return view;
    }

    private sealed record World(ServiceProvider Keeper, SignedInUser KeeperUser, int Flour, int Production);

    private async Task<World> WorldAsync()
    {
        var keeperUser = await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.Requisitions, edit: true), Right(AccessArea.Releases, edit: true), Right(AccessArea.Returns, edit: true),
        ]);
        var keeper = UseCasesAs(keeperUser);
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "bag", "bag")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation);
        await UseCase<IDepartmentEditor>(keeper).SaveAsync(
            new([new DepartmentDetail(0, "Production", true), new DepartmentDetail(0, "Kitchen", true), new DepartmentDetail(0, "Utilities", false)], [], []), Cancellation);
        var production = (await UseCase<IDepartmentEditor>(keeper).GetAllAsync(Cancellation)).Single(d => d.Name == "Production").Id;
        var (kg, bag) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "bag").Id);
        var flour = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, null, null, bag, 25m, null, null, null, null, Location.WarehouseId, "A1", true, null, null, true, null, null, []), null), Cancellation);
        var mills = await UseCase<ISupplierEditor>(keeper).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(keeper), new ReceiptDetail(0, null, ReceiptStatus.Draft, new DateOnly(2026, 12, 9), mills, null, null, null, null, null,
        [
            new ReceiptLineDetail(flour, kg, 60m, "LATE", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", null, false, null),
            new ReceiptLineDetail(flour, kg, 80m, "SOON", new DateOnly(2027, 1, 1), Location.WarehouseId, "A1", null, false, null),
        ]));
        return new World(keeper, Signed(keeperUser), flour, production);
    }

    private static SignedInUser Signed(User user) =>
        new(user.Id, user.UserName, user.FullName, user.IsAdministrator, [.. user.Rights.Select(r => new AreaRight(r.Area, r.CanView, r.CanEdit, r.CanApprove))]);
}
