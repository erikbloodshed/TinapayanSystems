using AwesomeAssertions;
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

/// <summary>The Requisitions view over the use cases in process: production raises one, a supervisor approves it in part.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RequisitionsStateTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly TestClock Clock = new(new DateTime(2026, 12, 9, 8, 0, 0));
    private static readonly ILogger Logger = new LoggerConfiguration().CreateLogger();

    [Test]
    public Task A_new_line_starts_in_the_issuing_unit_and_the_supervisor_not_the_requester_approves_less_than_was_asked() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var requester = w.Requester;
        using var supervisor = w.Supervisor;
        using var lineView = await ViewAsync(requester, w.RequesterUser);

        await lineView.List.NewFormCommand.ExecuteAsync();
        var form = lineView.Form!;
        form.Departments.Select(d => d.Name).Should().Equal(["Kitchen", "Production"], "a department out of use isn't offered");
        form.Department = form.Departments.Single(d => d.Name == "Production");
        form.IssueFrom!.Name.Should().Be("Warehouse");
        var line = form.NewLine();
        line.Item = form.Choices.Items.Single();
        form.Lines.Add(line);
        line.Unit!.Abbreviation.Should().Be("bag", "a requisition starts in the item's issuing unit");
        line.Quantity = 6m;
        await form.SubmitCommand.ExecuteAsync();

        form.ErrorMessage.Should().BeNull();
        (form.Number, form.Status, form.CanDecide, form.CanEditLines).Should().Be(("MRS-2026-0001", RequisitionStatus.Submitted, false, false));
        lineView.List.Tree.Folder(RequisitionsState.ToApproveFolder).Children.Should().ContainSingle();
        using var officeView = await ViewAsync(supervisor, w.SupervisorUser);
        officeView.OpenRecord(form.EditingId);
        await Settle.UntilAsync(officeView.Form!, () => officeView.Form!.AreDetailsReady && officeView.Form.EditingId == form.EditingId);
        var decision = officeView.Form!;
        (decision.CanDecide, decision.ShowsApproved, decision.Lines.Single().ApprovedQuantity).Should().Be((true, true, (decimal?)6m));
        decision.Lines.Single().ApprovedQuantity = 4m;
        decision.HasUnsavedChanges.Should().BeFalse("the approved quantity isn't the requisition's to save");
        await decision.ApproveCommand.ExecuteAsync();
        decision.ErrorMessage.Should().BeNull();
        await lineView.LoadCommand.ExecuteAsync();
        await lineView.Form!.WhenIdleAsync();

        (lineView.Form.Status, lineView.Form.Lines.Single().ApprovedQuantity, lineView.Form.ApprovedText).Should().Match<(RequisitionStatus, decimal?, string?)>(
            t => t.Item1 == RequisitionStatus.Approved && t.Item2 == 4m && t.Item3!.StartsWith("supervisor (test)", StringComparison.Ordinal));
        lineView.List.Tree.Folder(RequisitionsState.ToReleaseFolder).Children.Should().ContainSingle();
        (await UseCase<IRequisitionQueries>(requester).GetAsync(form.EditingId, Cancellation)).Lines.Single().ApprovedStandardQuantity.Should().Be(100m, "4 bags of 25 kg");
    });

    [Test]
    public Task A_department_typed_that_isnt_one_is_offered_and_added_and_one_out_of_use_is_pointed_to() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var requester = w.Requester;
        using var supervisor = w.Supervisor;
        using var view = await ViewAsync(requester, w.RequesterUser);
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
    public Task A_rejected_requisition_shows_why_and_is_typed_into_again() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var requester = w.Requester;
        using var supervisor = w.Supervisor;
        using var lineView = await ViewAsync(requester, w.RequesterUser);
        await lineView.List.NewFormCommand.ExecuteAsync();
        var form = lineView.Form!;
        form.Department = form.Departments.Single(d => d.Name == "Kitchen");
        var line = form.NewLine();
        line.Item = form.Choices.Items.Single();
        line.Quantity = 2m;
        form.Lines.Add(line);
        await form.SubmitCommand.ExecuteAsync();

        using var officeView = await ViewAsync(supervisor, w.SupervisorUser);
        officeView.OpenRecord(form.EditingId);
        await Settle.UntilAsync(officeView.Form!, () => officeView.Form!.AreDetailsReady && officeView.Form.EditingId == form.EditingId);
        officeView.Form!.AskReason.RegisterHandler(q => q.SetOutput("Use yesterday's leftovers"));
        await officeView.Form.RejectCommand.ExecuteAsync();
        await lineView.LoadCommand.ExecuteAsync();
        await lineView.Form!.WhenIdleAsync();

        (lineView.Form.Status, lineView.Form.Reason, lineView.Form.CanEditLines, lineView.Form.ShowsApproved).Should().Be(
            (RequisitionStatus.Rejected, "Use yesterday's leftovers", true, false));
        lineView.List.Tree.Folder(RequisitionsState.RejectedFolder).Children.Should().ContainSingle();
    });

    [Test]
    public Task The_release_panel_proposes_the_earliest_expiry_first_and_posting_it_shows_what_was_released_and_a_return_brings_some_back() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var requester = w.Requester;
        using var supervisor = w.Supervisor;
        var bag = (await UseCase<IRequisitionQueries>(requester).GetChoicesAsync(Cancellation)).Units.Single(u => u.Abbreviation == "bag").Id;
        var id = await UseCase<IRequisitionEditor>(requester).SubmitAsync(new RequisitionSaveRequest(new RequisitionDetail(
            0, null, RequisitionStatus.Draft, new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 10), w.Production, Location.WarehouseId, null, null, 0, null, null, null, null,
            [new RequisitionLineDetail(0, w.Flour, bag, 4m)]), null), Cancellation);
        var submitted = await UseCase<IRequisitionQueries>(requester).GetAsync(id, Cancellation);
        await UseCase<IRequisitionEditor>(supervisor).ApproveAsync(new RequisitionApproval(id, submitted.UpdatedAt, []), Cancellation);
        using var view = await ViewAsync(requester, w.RequesterUser);
        view.OpenRecord(id);
        await Settle.UntilAsync(view.Form!, () => view.Form!.AreDetailsReady && view.Form.EditingId == id);
        var form = view.Form!;

        form.CanRelease.Should().BeTrue();
        await form.ReleaseCommand.ExecuteAsync();
        await form.Release.WhenIdleAsync();
        form.Release.Rows.Select(r => (r.Lot!.LotNumber, r.Quantity)).Should().Equal(("SOON", (decimal?)80m), ("LATE", (decimal?)20m));
        form.Release.Totals.Single().Should().Be(("Flour: 100 kg to release, 100 kg picked", false));
        form.Release.ConfirmDelete.RegisterHandler(q => q.SetOutput(true));
        form.Release.ReceivedBy = "Juan";
        await form.Release.PostCommand.ExecuteAsync();
        await form.WhenIdleAsync();

        form.Release.ErrorMessage.Should().BeNull();
        (form.IsReleasing, form.Status, form.SuccessMessage).Should().Be((false, RequisitionStatus.Released, "MIS-2026-0001 is posted: its lots are out of stock."));
        form.ReleasedTextOf(form.Lines.Single()).Should().Be("4", "4 bags of 25 kg");

        using var returns = new StoresReturnsState(UseCase<IStoresReturnQueries>(requester), UseCase<IStoresReturnEditor>(requester), Clock, Logger);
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
        (await UseCase<IStockQueries>(requester).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(45m, "140 received, 100 released, 5 back");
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

    private sealed record World(ServiceProvider Requester, ServiceProvider Supervisor, SignedInUser RequesterUser, SignedInUser SupervisorUser, int Flour, int Production);

    private async Task<World> WorldAsync()
    {
        var requesterUser = await SeedUserAsync("requester", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.Requisitions, edit: true, approve: true), Right(AccessArea.Releases, edit: true), Right(AccessArea.Returns, edit: true),
        ]);
        var supervisorUser = await SeedUserAsync("supervisor", rights: [Right(AccessArea.Requisitions, approve: true)]);
        // The real clock, as Purchase Orders' tests: a save on one PC must show as saved since on the other.
        var requester = UseCasesAs(requesterUser);
        var supervisor = UseCasesAs(supervisorUser);
        await UseCase<IUnitOfMeasureEditor>(requester).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "bag", "bag")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(requester).GetAllAsync(Cancellation);
        await UseCase<IDepartmentEditor>(requester).SaveAsync(
            new([new DepartmentDetail(0, "Production", true), new DepartmentDetail(0, "Kitchen", true), new DepartmentDetail(0, "Utilities", false)], [], []), Cancellation);
        var production = (await UseCase<IDepartmentEditor>(requester).GetAllAsync(Cancellation)).Single(d => d.Name == "Production").Id;
        var (kg, bag) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "bag").Id);
        var flour = await UseCase<IItemEditor>(requester).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, null, null, bag, 25m, null, null, null, null, Location.WarehouseId, "A1", true, null, null, true, null, null, []), null), Cancellation);
        var mills = await UseCase<ISupplierEditor>(requester).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(requester), new ReceiptDetail(0, null, ReceiptStatus.Draft, new DateOnly(2026, 12, 9), mills, null, null, null, null, null,
        [
            new ReceiptLineDetail(flour, kg, 60m, "LATE", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", null, false, null),
            new ReceiptLineDetail(flour, kg, 80m, "SOON", new DateOnly(2027, 1, 1), Location.WarehouseId, "A1", null, false, null),
        ]));
        return new World(requester, supervisor, Signed(requesterUser), Signed(supervisorUser), flour, production);
    }

    private static SignedInUser Signed(User user) =>
        new(user.Id, user.UserName, user.FullName, user.IsAdministrator, [.. user.Rights.Select(r => new AreaRight(r.Area, r.CanView, r.CanEdit, r.CanApprove))]);
}
