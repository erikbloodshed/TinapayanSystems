using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Serilog;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.Presentation.Requisitions;
using TinapayanMMS.Presentation.Tests.Fixtures;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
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
        form.JobOrder = "PS-2026-0012";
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
    public Task A_rejected_requisition_shows_why_and_is_typed_into_again() => UiThread.RunAsync(async () =>
    {
        var w = await WorldAsync();
        using var requester = w.Requester;
        using var supervisor = w.Supervisor;
        using var lineView = await ViewAsync(requester, w.RequesterUser);
        await lineView.List.NewFormCommand.ExecuteAsync();
        var form = lineView.Form!;
        form.JobOrder = "PS-2026-0013";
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

    private static async Task<RequisitionsState> ViewAsync(ServiceProvider services, SignedInUser user)
    {
        var current = new CurrentUserState();
        current.Set(user);
        var view = new RequisitionsState(UseCase<IRequisitionQueries>(services), UseCase<IRequisitionEditor>(services), current, Clock, Logger);
        view.ConfirmDelete.RegisterHandler(q => q.SetOutput(true));
        await view.LoadCommand.ExecuteAsync();
        await view.WhenIdleAsync();
        return view;
    }

    private sealed record World(ServiceProvider Requester, ServiceProvider Supervisor, SignedInUser RequesterUser, SignedInUser SupervisorUser);

    private async Task<World> WorldAsync()
    {
        var requesterUser = await SeedUserAsync("requester", rights:
            [Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Requisitions, edit: true, approve: true)]);
        var supervisorUser = await SeedUserAsync("supervisor", rights: [Right(AccessArea.Requisitions, approve: true)]);
        // The real clock, as Purchase Orders' tests: a save on one PC must show as saved since on the other.
        var requester = UseCasesAs(requesterUser);
        var supervisor = UseCasesAs(supervisorUser);
        await UseCase<IUnitOfMeasureEditor>(requester).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg"), new UnitOfMeasureDetail(0, "bag", "bag")], [], []), Cancellation);
        var units = await UseCase<IUnitOfMeasureEditor>(requester).GetAllAsync(Cancellation);
        var (kg, bag) = (units.Single(u => u.Abbreviation == "kg").Id, units.Single(u => u.Abbreviation == "bag").Id);
        await UseCase<IItemEditor>(requester).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, null, null, bag, 25m, null, null, null, null, Location.WarehouseId, string.Empty, false, null, null, true, null, null, []), null), Cancellation);
        return new World(requester, supervisor, Signed(requesterUser), Signed(supervisorUser));
    }

    private static SignedInUser Signed(User user) =>
        new(user.Id, user.UserName, user.FullName, user.IsAdministrator, [.. user.Rights.Select(r => new AreaRight(r.Area, r.CanView, r.CanEdit, r.CanApprove))]);
}
