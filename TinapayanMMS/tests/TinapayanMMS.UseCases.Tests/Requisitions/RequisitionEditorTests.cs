using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Requisitions;

/// <summary>Requisitions (docs/adr/0024): raised for a department, approved or rejected by someone else with the right.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RequisitionEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    public async Task The_requester_cant_approve_their_own_and_the_supervisor_approves_less_than_was_asked()
    {
        var w = await WorldAsync();
        using var requester = w.Requester;
        using var supervisor = w.Supervisor;
        var id = await UseCase<IRequisitionEditor>(requester).SubmitAsync(new RequisitionSaveRequest(Draft(w, 30m), null), Cancellation);
        var submitted = await UseCase<IRequisitionQueries>(requester).GetAsync(id, Cancellation);
        (submitted.Number, submitted.Status, submitted.Lines.Single().StandardQuantity).Should().Be(("MRS-2026-0001", RequisitionStatus.Submitted, 30m));
        (await UseCase<IApprovalQueries>(supervisor).GetWaitingAsync(Cancellation)).Requisitions.Should().Be(1);
        (await UseCase<IApprovalQueries>(requester).GetWaitingAsync(Cancellation)).Requisitions.Should().Be(0, "nobody waits on their own");

        var own = () => UseCase<IRequisitionEditor>(requester).ApproveAsync(new RequisitionApproval(id, submitted.UpdatedAt, []), Cancellation);
        await own.Should().ThrowAsync<BusinessRuleException>().WithMessage("You raised MRS-2026-0001, so someone else approves it.");
        var tooMuch = () => UseCase<IRequisitionEditor>(supervisor).ApproveAsync(
            new RequisitionApproval(id, submitted.UpdatedAt, [new ApprovedLine(submitted.Lines.Single().Id, 31m)]), Cancellation);
        await tooMuch.Should().ThrowAsync<BusinessRuleException>().WithMessage("Flour: approve from 0 to the 30 asked.");
        await UseCase<IRequisitionEditor>(supervisor).ApproveAsync(
            new RequisitionApproval(id, submitted.UpdatedAt, [new ApprovedLine(submitted.Lines.Single().Id, 20m)]), Cancellation);

        var approved = await UseCase<IRequisitionQueries>(requester).GetAsync(id, Cancellation);
        (approved.Status, approved.ApprovedBy, approved.Lines.Single().ApprovedStandardQuantity).Should().Be((RequisitionStatus.Approved, "supervisor (test)", (decimal?)20m));
        requester.GetRequiredService<RecordedChanges>().Published.Should().Contain((Changes.ChangeArea.Requisitions, (long)id));
    }

    [Test]
    public async Task What_an_approved_requisition_hasnt_taken_counts_against_reorder_stock()
    {
        var w = await WorldAsync();
        using var requester = w.Requester;
        using var supervisor = w.Supervisor;
        await UseCase<IReceiptEditor>(requester).PostAsync(new ReceiptSaveRequest(new ReceiptDetail(0, null, ReceiptStatus.Draft, Today, w.Mills, null, null, null, null, null,
            [new ReceiptLineDetail(w.Flour, w.Kg, 100m, "L1", null, Location.WarehouseId, string.Empty, null, false, null)]), null), Cancellation);
        (await UseCase<IPurchaseOrderQueries>(requester).ReorderAsync(Cancellation)).Should().BeEmpty("100 kg is above the 80 kg reorder point");

        var id = await UseCase<IRequisitionEditor>(requester).SubmitAsync(new RequisitionSaveRequest(Draft(w, 30m), null), Cancellation);
        var submitted = await UseCase<IRequisitionQueries>(requester).GetAsync(id, Cancellation);
        await UseCase<IRequisitionEditor>(supervisor).ApproveAsync(new RequisitionApproval(id, submitted.UpdatedAt, []), Cancellation);

        (await UseCase<IPurchaseOrderQueries>(requester).ReorderAsync(Cancellation)).Single().Name.Should().Be("Flour", "100 kg less the 30 kg promised is at or below 80 kg");
    }

    [Test]
    public async Task A_rejected_requisition_says_why_is_changed_and_submitted_again_and_one_never_released_is_cancelled()
    {
        var w = await WorldAsync();
        using var requester = w.Requester;
        using var supervisor = w.Supervisor;
        var id = await UseCase<IRequisitionEditor>(requester).SubmitAsync(new RequisitionSaveRequest(Draft(w, 30m), null), Cancellation);
        var submitted = await UseCase<IRequisitionQueries>(requester).GetAsync(id, Cancellation);

        var noReason = () => UseCase<IRequisitionEditor>(supervisor).RejectAsync(new RequisitionStep(id, submitted.UpdatedAt), Cancellation);
        await noReason.Should().ThrowAsync<BusinessRuleException>().WithMessage("Type why it's rejected.");
        await UseCase<IRequisitionEditor>(supervisor).RejectAsync(new RequisitionStep(id, submitted.UpdatedAt, "Too much for one batch"), Cancellation);
        var rejected = await UseCase<IRequisitionQueries>(requester).GetAsync(id, Cancellation);
        await UseCase<IRequisitionEditor>(requester).SubmitAsync(
            new RequisitionSaveRequest(rejected with { Lines = [rejected.Lines.Single() with { Quantity = 15m }] }, rejected.UpdatedAt), Cancellation);
        var again = await UseCase<IRequisitionQueries>(requester).GetAsync(id, Cancellation);
        await UseCase<IRequisitionEditor>(requester).CancelAsync(new RequisitionStep(id, again.UpdatedAt, "Batch moved"), Cancellation);

        (rejected.Status, rejected.Reason).Should().Be((RequisitionStatus.Rejected, "Too much for one batch"));
        (again.Number, again.Status, again.Lines.Single().StandardQuantity).Should().Be(("MRS-2026-0001", RequisitionStatus.Submitted, 15m));
        (await UseCase<IRequisitionQueries>(requester).GetAsync(id, Cancellation)).Status.Should().Be(RequisitionStatus.Cancelled);
        var deleting = () => UseCase<IRequisitionEditor>(requester).DeleteAsync(id, Cancellation);
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("MRS-2026-0001 has been submitted, so it's kept*");
    }

    [Test]
    public async Task A_requisition_names_a_department_in_use_and_a_draft_is_deleted()
    {
        var w = await WorldAsync();
        using var requester = w.Requester;
        using var _ = w.Supervisor;
        var retired = await SeedDepartmentAsync("Utilities", isActive: false);
        var editor = UseCase<IRequisitionEditor>(requester);

        var noDepartment = () => editor.SaveAsync(new RequisitionSaveRequest(Draft(w, 1m) with { DepartmentId = 0 }, null), Cancellation);
        var outOfUse = () => editor.SaveAsync(new RequisitionSaveRequest(Draft(w, 1m) with { DepartmentId = retired }, null), Cancellation);
        await noDepartment.Should().ThrowAsync<BusinessRuleException>().WithMessage("Pick the department asking for it.");
        await outOfUse.Should().ThrowAsync<BusinessRuleException>().WithMessage("Utilities is out of use (Settings → Departments): pick another.");
        var id = await editor.SaveAsync(new RequisitionSaveRequest(Draft(w, 1m), null), Cancellation);
        (await UseCase<IRequisitionQueries>(requester).ListAsync(Cancellation)).Single().Department.Should().Be("Production");
        await UseCase<IDepartmentEditor>(requester).SaveAsync(new([], [new DepartmentDetail(w.Production, "Production", false)], []), Cancellation);
        var stillNamed = await UseCase<IRequisitionQueries>(requester).GetAsync(id, Cancellation);
        await editor.SaveAsync(new RequisitionSaveRequest(stillNamed with { Remarks = "Kept on its department" }, stillNamed.UpdatedAt), Cancellation);
        var deleting = () => UseCase<IDepartmentEditor>(requester).SaveAsync(new([], [], [w.Production]), Cancellation);
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("Production is named on a requisition, so it can't be deleted: untick Active to take it out of use.");
        await editor.DeleteAsync(id, Cancellation);
        await UseCase<IDepartmentEditor>(requester).SaveAsync(new([], [], [w.Production, retired]), Cancellation);

        (await UseCase<IRequisitionQueries>(requester).ListAsync(Cancellation)).Should().BeEmpty();
        (await UseCase<IDepartmentEditor>(requester).GetAllAsync(Cancellation)).Should().BeEmpty("a department nothing names is deleted");
    }

    private static RequisitionDetail Draft(World w, decimal kilos) => new(
        0, null, RequisitionStatus.Draft, Today, Today.AddDays(1), w.Production, Location.WarehouseId, null, null, 0, null, null, null, null,
        [new RequisitionLineDetail(0, w.Flour, w.Kg, kilos)]);

    private sealed record World(ServiceProvider Requester, ServiceProvider Supervisor, int Kg, int Flour, int Mills, int Production);

    private async Task<World> WorldAsync()
    {
        var requesterUser = await SeedUserAsync("requester", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.PurchaseOrders), Right(AccessArea.Requisitions, edit: true, approve: true),
        ]);
        var supervisorUser = await SeedUserAsync("supervisor", rights: [Right(AccessArea.Requisitions, approve: true)]);
        var requester = UseCasesAs(requesterUser);
        var supervisor = UseCasesAs(supervisorUser);
        await UseCase<IUnitOfMeasureEditor>(requester).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(requester).GetAllAsync(Cancellation)).Single().Id;
        var mills = await UseCase<UseCases.Suppliers.ISupplierEditor>(requester).SaveAsync(
            new UseCases.Suppliers.SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(requester).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, null, null, null, null, 80m, 100m, mills, null, null, string.Empty, false, null, null, true, null, null, []), null), Cancellation);
        return new World(requester, supervisor, kg, flour, mills, await SeedDepartmentAsync("Production"));
    }
}
