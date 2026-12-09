using AwesomeAssertions;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Server.Tests.Requisitions;

/// <summary>The requisitions over the wire: each method's round trip, the requester and the supervisor on PCs of their own.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RequisitionWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    public async Task A_requisition_goes_over_the_wire_through_its_steps()
    {
        await SeedUserAsync("requester", rights: [Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Requisitions, edit: true)]);
        await SeedUserAsync("supervisor", rights: [Right(AccessArea.Requisitions, approve: true)]);
        using var line = NewPc();
        await On<ISignIn>(line).SignInAsync(new SignInRequest("requester", TestPassword, "LINE"), Cancellation);
        using var office = NewPc();
        await On<ISignIn>(office).SignInAsync(new SignInRequest("supervisor", TestPassword, "OFFICE"), Cancellation);
        await On<IUnitOfMeasureEditor>(line).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await On<IUnitOfMeasureEditor>(line).GetAllAsync(Cancellation)).Single().Id;
        var flour = await On<IItemEditor>(line).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null, []), null), Cancellation);
        var draft = new RequisitionDetail(0, null, RequisitionStatus.Draft, new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 10), "PS-2026-0012", Location.WarehouseId, null, null,
            0, null, null, null, null, [new RequisitionLineDetail(0, flour, kg, 30m)]);

        (await On<IRequisitionQueries>(line).GetChoicesAsync(Cancellation)).Items.Single().Name.Should().Be("Flour");
        var deleted = await On<IRequisitionEditor>(line).SaveAsync(new RequisitionSaveRequest(draft, null), Cancellation);
        await On<IRequisitionEditor>(line).DeleteAsync(deleted, Cancellation);
        var id = await On<IRequisitionEditor>(line).SubmitAsync(new RequisitionSaveRequest(draft, null), Cancellation);
        (await On<IApprovalQueries>(office).GetWaitingAsync(Cancellation)).Requisitions.Should().Be(1);
        var submitted = await On<IRequisitionQueries>(office).GetAsync(id, Cancellation);
        await On<IRequisitionEditor>(office).RejectAsync(new RequisitionStep(id, submitted.UpdatedAt, "Not today"), Cancellation);
        var rejected = await On<IRequisitionQueries>(line).GetAsync(id, Cancellation);
        await On<IRequisitionEditor>(line).SubmitAsync(new RequisitionSaveRequest(rejected, rejected.UpdatedAt), Cancellation);
        var again = await On<IRequisitionQueries>(office).GetAsync(id, Cancellation);
        await On<IRequisitionEditor>(office).ApproveAsync(new RequisitionApproval(id, again.UpdatedAt, [new ApprovedLine(again.Lines.Single().Id, 25m)]), Cancellation);
        var approved = await On<IRequisitionQueries>(line).GetAsync(id, Cancellation);
        await On<IRequisitionEditor>(line).CloseShortAsync(new RequisitionStep(id, approved.UpdatedAt, "Batch cancelled"), Cancellation);

        (await On<IRequisitionQueries>(line).ListAsync(Cancellation)).Single().Should().Match<RequisitionSummary>(
            r => r.Number == "MRS-2026-0001" && r.Status == RequisitionStatus.ClosedShort && r.JobOrder == "PS-2026-0012");
        approved.Lines.Single().ApprovedQuantity.Should().Be(25m);
    }
}
