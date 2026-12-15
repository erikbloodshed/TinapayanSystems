using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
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

/// <summary>Requisitions (docs/adr/0024, 0041): typed in from a department's slip, saved a draft, released all at once.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RequisitionEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    public async Task A_requisition_is_saved_a_draft_with_its_slips_number_and_one_from_before_that_waited_for_approval_reads_as_a_draft()
    {
        var w = await WorldAsync();
        using var requester = w.Requester;
        var id = await UseCase<IRequisitionEditor>(requester).SaveAsync(new RequisitionSaveRequest(Draft(w, 30m) with { SlipNumber = " 0412 " }, null), Cancellation);
        var saved = await UseCase<IRequisitionQueries>(requester).GetAsync(id, Cancellation);
        (saved.Number, saved.Status, saved.SlipNumber, saved.Lines.Single().StandardQuantity).Should().Be(((string?)null, RequisitionStatus.Draft, "0412", 30m));
        (await UseCase<IRequisitionQueries>(requester).ListAsync(Cancellation)).Single().SlipNumber.Should().Be("0412");
        requester.GetRequiredService<RecordedChanges>().Published.Should().Contain((Changes.ChangeArea.Requisitions, (long)id));

        await using (var db = CreateDbContext())
        {
            var waiting = await db.Requisitions.SingleAsync(r => r.Id == id, Cancellation);
            (waiting.Status, waiting.Number) = (RequisitionStatus.Submitted, "MRS-2026-0001");
            await db.SaveChangesAsync(Cancellation);
        }

        var before = await UseCase<IRequisitionQueries>(requester).GetAsync(id, Cancellation);
        before.Status.Should().Be(RequisitionStatus.Draft, "nothing waits for an approval now");
        var deleting = () => UseCase<IRequisitionEditor>(requester).DeleteAsync(id, Cancellation);
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("MRS-2026-0001 is numbered, so it's kept: cancel it instead.");
        await UseCase<IRequisitionEditor>(requester).CancelAsync(new RequisitionStep(id, before.UpdatedAt, "Batch moved"), Cancellation);
        (await UseCase<IRequisitionQueries>(requester).GetAsync(id, Cancellation)).Status.Should().Be(RequisitionStatus.Cancelled);
    }

    [Test]
    public async Task Only_what_a_requisition_partly_released_before_hasnt_taken_counts_against_reorder_stock()
    {
        var w = await WorldAsync();
        using var requester = w.Requester;
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(requester), new ReceiptDetail(0, null, ReceiptStatus.Draft, Today, w.Mills, null, null, null, null, null,
            [new ReceiptLineDetail(w.Flour, w.Kg, 100m, "L1", null, Location.WarehouseId, string.Empty, null, false, null)]));
        var id = await UseCase<IRequisitionEditor>(requester).SaveAsync(new RequisitionSaveRequest(Draft(w, 30m), null), Cancellation);
        (await UseCase<IPurchaseOrderQueries>(requester).ReorderAsync(Cancellation)).Should().BeEmpty("a draft holds nothing back: 100 kg is above the 80 kg reorder point");

        await using (var db = CreateDbContext())
        {
            var partly = await db.Requisitions.SingleAsync(r => r.Id == id, Cancellation);
            (partly.Status, partly.Number) = (RequisitionStatus.PartlyReleased, "MRS-2026-0001");
            await db.SaveChangesAsync(Cancellation);
        }

        (await UseCase<IPurchaseOrderQueries>(requester).ReorderAsync(Cancellation)).Single().Name.Should().Be("Flour", "100 kg less the 30 kg still to go is at or below 80 kg");
    }

    [Test]
    public async Task A_requisition_names_a_department_in_use_and_a_draft_is_deleted()
    {
        var w = await WorldAsync();
        using var requester = w.Requester;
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
        0, null, RequisitionStatus.Draft, Today, Today, w.Production, Location.WarehouseId, null, null, 0, null, null, [new RequisitionLineDetail(0, w.Flour, w.Kg, kilos)]);

    private sealed record World(ServiceProvider Requester, int Kg, int Flour, int Mills, int Production);

    private async Task<World> WorldAsync()
    {
        var requesterUser = await SeedUserAsync("requester", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.PurchaseOrders), Right(AccessArea.Requisitions, edit: true),
        ]);
        var requester = UseCasesAs(requesterUser);
        await UseCase<IUnitOfMeasureEditor>(requester).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(requester).GetAllAsync(Cancellation)).Single().Id;
        var mills = await UseCase<UseCases.Suppliers.ISupplierEditor>(requester).SaveAsync(
            new UseCases.Suppliers.SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(requester).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, null, null, null, null, 80m, 100m, mills, null, null, string.Empty, false, null, null, true, null, null, []), null), Cancellation);
        return new World(requester, kg, flour, mills, await SeedDepartmentAsync("Production"));
    }
}
