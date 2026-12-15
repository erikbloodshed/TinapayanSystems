using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.Client.Connection;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Returns;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.Server.Tests.Requisitions;

/// <summary>The requisitions over the wire: each method's round trip, typed in on a PC of its own and released.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class RequisitionWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    public async Task A_requisition_goes_over_the_wire_saved_and_cancelled_and_an_old_app_submitting_saves_it()
    {
        await SeedUserAsync("requester", rights: [Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Requisitions, edit: true)]);
        using var line = NewPc();
        await On<ISignIn>(line).SignInAsync(new SignInRequest("requester", TestPassword, "LINE"), Cancellation);
        await On<IUnitOfMeasureEditor>(line).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await On<IUnitOfMeasureEditor>(line).GetAllAsync(Cancellation)).Single().Id;
        await On<IDepartmentEditor>(line).SaveAsync(new([new DepartmentDetail(0, "Production", true)], [], []), Cancellation);
        var production = (await On<IDepartmentEditor>(line).GetAllAsync(Cancellation)).Single().Id;
        var flour = await On<IItemEditor>(line).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null, []), null), Cancellation);
        var draft = new RequisitionDetail(0, null, RequisitionStatus.Draft, new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 9), production, Location.WarehouseId, null, null,
            0, null, null, [new RequisitionLineDetail(0, flour, kg, 30m)], "0412");

        var choices = await On<IRequisitionQueries>(line).GetChoicesAsync(Cancellation);
        (choices.Items.Single().Name, choices.Departments.Single().Name).Should().Be(("Flour", "Production"));
        var deleted = await On<IRequisitionEditor>(line).SaveAsync(new RequisitionSaveRequest(draft, null), Cancellation);
        await On<IRequisitionEditor>(line).DeleteAsync(deleted, Cancellation);
        var submitted = await line.GetRequiredService<ServerConnection>().PostAsync(
            "/api/v1/requisitions/submit", new RequisitionSaveRequest(draft, null), RequisitionsWireJson.Default.RequisitionSaveRequest, RequisitionsWireJson.Default.IdResult, Cancellation);

        submitted.Id.Should().BePositive();
        (await On<IRequisitionQueries>(line).ListAsync(Cancellation)).Single().Should().Match<RequisitionSummary>(
            r => r.Number == null && r.Status == RequisitionStatus.Draft && r.Department == "Production" && r.SlipNumber == "0412");
    }

    [Test]
    public async Task A_release_and_a_return_to_stores_go_over_the_wire()
    {
        await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.Requisitions, edit: true), Right(AccessArea.Releases, edit: true), Right(AccessArea.Returns, edit: true),
        ]);
        using var store = NewPc();
        await On<ISignIn>(store).SignInAsync(new SignInRequest("keeper", TestPassword, "STORE"), Cancellation);
        var today = new DateOnly(2026, 12, 9);
        await On<IUnitOfMeasureEditor>(store).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await On<IUnitOfMeasureEditor>(store).GetAllAsync(Cancellation)).Single().Id;
        await On<IDepartmentEditor>(store).SaveAsync(new([new DepartmentDetail(0, "Kitchen", true)], [], []), Cancellation);
        var kitchen = (await On<IDepartmentEditor>(store).GetAllAsync(Cancellation)).Single().Id;
        var mills = await On<ISupplierEditor>(store).SaveAsync(new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await On<IItemEditor>(store).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, null, null, null, null, null, null, null, null, Location.WarehouseId, "A1", true, null, null, true, null, null, []), null), Cancellation);
        await ReceiveOnAnOrderAsync(On<IPurchaseOrderStockEditor>(store), new ReceiptDetail(0, null, ReceiptStatus.Draft, today, mills, null, null, null, null, null,
            [new ReceiptLineDetail(flour, kg, 50m, "L1", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", null, false, null)]));
        var id = await On<IRequisitionEditor>(store).SaveAsync(new RequisitionSaveRequest(new RequisitionDetail(
            0, null, RequisitionStatus.Draft, today, today, kitchen, Location.WarehouseId, null, null, 0, null, null,
            [new RequisitionLineDetail(0, flour, kg, 30m)]), null), Cancellation);

        var plan = await On<IReleaseQueries>(store).GetPlanAsync(id, Cancellation);
        var pick = plan.Lines.Single().Proposed.Single();
        await On<IReleaseEditor>(store).PostAsync(new ReleaseRequest(id, plan.SavedAt, today, "Juan", "Morning batch",
            [new ReleasePick(plan.Lines.Single().RequisitionLineId, pick.LotId, pick.LocationId, pick.Sublocation, pick.Quantity)]), Cancellation);
        var choices = await On<IStoresReturnQueries>(store).GetChoicesAsync(Cancellation);
        var line = choices.Lines.Single();
        var draft = new StoresReturnDetail(0, null, ReceiptStatus.Draft, today, kitchen, null, null, null, null, [new StoresReturnLineDetail(line.ReleaseLineId, 2m)]);
        var deleted = await On<IStoresReturnEditor>(store).SaveAsync(new StoresReturnSaveRequest(draft, null), Cancellation);
        await On<IStoresReturnEditor>(store).DeleteAsync(deleted, Cancellation);
        var posted = await On<IStoresReturnEditor>(store).PostAsync(new StoresReturnSaveRequest(draft, null), Cancellation);

        (pick.Quantity, line.ReleaseNumber, line.Department, line.StillOut).Should().Be((30m, "MIS-2026-0001", "Kitchen", 30m));
        (await On<IRequisitionQueries>(store).GetAsync(id, Cancellation)).Status.Should().Be(RequisitionStatus.Released);
        (await On<IStoresReturnQueries>(store).ListAsync(Cancellation)).Single().Should().Match<StoresReturnSummary>(r => r.Id == posted && r.Number == "RTS-2026-0001" && r.Department == "Kitchen");
        (await On<IStoresReturnQueries>(store).GetAsync(posted, Cancellation)).Lines.Single().Quantity.Should().Be(2m);
    }
}
