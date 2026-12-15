using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Returns;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.Requisitions;

/// <summary>Releases (MIS) against approved requisitions, and returns to stores (RTS) of what they took (docs/adr/0023, 0024).</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ReleaseEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    public async Task A_release_takes_the_proposed_lots_with_the_department_and_counts_against_the_requisition()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var supervisor = w.Supervisor;
        await ReceiveAsync(w, ("L1", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", 30m), ("L2", new DateOnly(2027, 2, 1), Location.WarehouseId, "B2", 20m),
            ("L3", new DateOnly(2027, 1, 15), w.Chiller, "C1", 50m));
        var id = await ApprovedAsync(w, w.Production, 60m);

        var plan = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(id, Cancellation);
        var line = plan.Lines.Single();
        line.Proposed.Select(p => (Lot(line, p.LotId), p.Quantity, p.IsElsewhere)).Should().Equal(("L2", 20m, false), ("L1", 30m, false), ("L3", 10m, true));
        await UseCase<IReleaseEditor>(keeper).PostAsync(Request(plan, "Juan", [.. line.Proposed.Take(2)]), Cancellation);
        var partly = await UseCase<IRequisitionQueries>(keeper).GetAsync(id, Cancellation);
        var rest = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(id, Cancellation);
        var tooMuch = () => UseCase<IReleaseEditor>(keeper).PostAsync(Request(rest, "Juan", [rest.Lines.Single().Proposed.Single() with { Quantity = 11m }]), Cancellation);
        await tooMuch.Should().ThrowAsync<BusinessRuleException>().WithMessage("Flour: 11 is more than the 10 still to be released.");
        await UseCase<IReleaseEditor>(keeper).PostAsync(Request(rest, "Juan", [.. rest.Lines.Single().Proposed]), Cancellation);
        var released = await UseCase<IRequisitionQueries>(keeper).GetAsync(id, Cancellation);
        var again = () => UseCase<IReleaseEditor>(keeper).PostAsync(
            new ReleaseRequest(id, released.UpdatedAt, Today, "Juan", null, [new ReleasePick(released.Lines.Single().Id, 1, Location.WarehouseId, "A1", 1m)]), Cancellation);

        (partly.Status, partly.Lines.Single().ReleasedStandardQuantity).Should().Be((RequisitionStatus.PartlyReleased, 50m));
        (rest.Lines.Single().Remaining, rest.Earlier.Single().Number, rest.Earlier.Single().ReceivedBy).Should().Be((10m, "MIS-2026-0001", "Juan"));
        (released.Status, released.Lines.Single().ReleasedStandardQuantity).Should().Be((RequisitionStatus.Released, 60m));
        await again.Should().ThrowAsync<BusinessRuleException>().WithMessage("MRS-2026-0001 is released, so nothing is released against it.");
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(40m);
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation)).Where(c => c.Type == StockMovementType.Release)
            .Select(c => (c.FormNumber, c.Department, c.Out)).Should().BeEquivalentTo(
                [("MIS-2026-0001", "Production", 20m), ("MIS-2026-0001", "Production", 30m), ("MIS-2026-0002", "Production", 10m)]);
    }

    [Test]
    public async Task A_lot_out_of_date_on_the_day_or_with_nothing_at_the_place_is_refused()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var supervisor = w.Supervisor;
        await ReceiveAsync(w, ("SOON", new DateOnly(2026, 12, 20), Location.WarehouseId, "A1", 10m));
        var id = await ApprovedAsync(w, w.Production, 5m);
        var plan = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(id, Cancellation);
        var pick = plan.Lines.Single().Proposed.Single();

        var late = () => UseCase<IReleaseEditor>(keeper).PostAsync(Request(plan, "Juan", [pick]) with { ReleasedOn = new DateOnly(2026, 12, 21) }, Cancellation);
        var elsewhere = () => UseCase<IReleaseEditor>(keeper).PostAsync(Request(plan, "Juan", [pick with { LocationId = w.Chiller }]), Cancellation);
        var nobody = () => UseCase<IReleaseEditor>(keeper).PostAsync(Request(plan, " ", [pick]), Cancellation);

        await late.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: lot SOON of Flour expired on Dec 20, 2026. Pick another lot.");
        await elsewhere.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: that lot of Flour has nothing left at that place. Pick another.");
        await nobody.Should().ThrowAsync<BusinessRuleException>().WithMessage("Type who received the materials.");
    }

    [Test]
    public async Task Two_releases_of_one_lot_at_once_never_take_it_below_zero()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var supervisor = w.Supervisor;
        await ReceiveAsync(w, ("L1", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", 40m));
        var plans = new List<ReleasePlan>();
        foreach (var department in new[] { w.Production, w.Kitchen })
        {
            plans.Add(await UseCase<IReleaseQueries>(keeper).GetPlanAsync(await ApprovedAsync(w, department, 30m), Cancellation));
        }

        // Each on a PC of its own: its own connection and transaction.
        using var otherPc = UseCasesAs(w.KeeperUser);
        var posts = new[] { (Pc: keeper, Plan: plans[0]), (Pc: otherPc, Plan: plans[1]) }
            .Select(p => Task.Run(async () =>
            {
                try
                {
                    await UseCase<IReleaseEditor>(p.Pc).PostAsync(Request(p.Plan, "Juan", [.. p.Plan.Lines.Single().Proposed]), Cancellation);
                    return null;
                }
                catch (BusinessRuleException e)
                {
                    return e.Message;
                }
            }))
            .ToList();
        var outcomes = await Task.WhenAll(posts);

        outcomes.Count(o => o is null).Should().Be(1, "one of them takes 30 of the 40");
        outcomes.Single(o => o is not null).Should().StartWith("Only 10 kg of Flour lot L1 is at Warehouse/A1");
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(10m);
    }

    [Test]
    public async Task What_comes_back_goes_to_the_lot_and_place_it_left_and_never_more_than_is_still_out()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        using var supervisor = w.Supervisor;
        await ReceiveAsync(w, ("L1", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", 50m));
        var plan = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(await ApprovedAsync(w, w.Production, 30m), Cancellation);
        await UseCase<IReleaseEditor>(keeper).PostAsync(Request(plan, "Juan", [.. plan.Lines.Single().Proposed]), Cancellation);
        var out1 = (await UseCase<IStoresReturnQueries>(keeper).GetChoicesAsync(Cancellation)).Lines.Single();
        var returns = UseCase<IStoresReturnEditor>(keeper);

        var draft = await returns.SaveAsync(Return(0, w.Production, out1.ReleaseLineId, 2m), Cancellation);
        await returns.PostAsync(Return(draft, w.Production, out1.ReleaseLineId, 2m), Cancellation);
        var tooMuch = () => returns.PostAsync(Return(0, w.Production, out1.ReleaseLineId, 29m), Cancellation);
        var otherDepartment = () => returns.PostAsync(Return(0, w.Kitchen, out1.ReleaseLineId, 1m), Cancellation);
        var noDepartment = () => returns.PostAsync(Return(0, 0, out1.ReleaseLineId, 1m), Cancellation);
        var deleting = () => returns.DeleteAsync(draft, Cancellation);

        (out1.ReleaseNumber, out1.Department, out1.LotNumber, out1.Location, out1.Sublocation, out1.StillOut).Should().Be(("MIS-2026-0001", "Production", "L1", "Warehouse", "A1", 30m));
        await tooMuch.Should().ThrowAsync<BusinessRuleException>().WithMessage("Only 28 of Flour, lot L1, from MIS-2026-0001 is still out.");
        await otherDepartment.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: MIS-2026-0001 went to Production, not the department this return comes back from.");
        await noDepartment.Should().ThrowAsync<BusinessRuleException>().WithMessage("Pick the department it comes back from.");
        await deleting.Should().ThrowAsync<BusinessRuleException>().WithMessage("A posted return never changes*");
        (await UseCase<IStoresReturnQueries>(keeper).GetAsync(draft, Cancellation)).Number.Should().Be("RTS-2026-0001");
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Lots.Single().Should().Match<StockLotLine>(
            l => l.LotNumber == "L1" && l.Place == "Warehouse/A1" && l.Quantity == 22m);
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation))[^1].Should().Match<StockCardLine>(
            c => c.Type == StockMovementType.StoresReturn && c.In == 2m && c.Department == "Production");
    }

    private static string Lot(ReleasePlanLine line, int lotId) => line.Lots.First(l => l.LotId == lotId).LotNumber;

    private static ReleaseRequest Request(ReleasePlan plan, string receivedBy, IReadOnlyList<ProposedPick> picks) => new(
        plan.RequisitionId, plan.SavedAt, Today, receivedBy, null,
        [.. picks.Select(p => new ReleasePick(plan.Lines.Single().RequisitionLineId, p.LotId, p.LocationId, p.Sublocation, p.Quantity))]);

    private static StoresReturnSaveRequest Return(int id, int departmentId, int releaseLineId, decimal quantity) =>
        new(new StoresReturnDetail(id, null, ReceiptStatus.Draft, Today, departmentId, null, null, null, null, [new StoresReturnLineDetail(releaseLineId, quantity)]), null);

    private async Task ReceiveAsync(World w, params (string Lot, DateOnly Expiry, int LocationId, string Sublocation, decimal Kilos)[] lots) =>
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(w.Keeper), new ReceiptDetail(0, null, ReceiptStatus.Draft, Today, w.Mills, null, null, null, null, null,
            [.. lots.Select(l => new ReceiptLineDetail(w.Flour, w.Kg, l.Kilos, l.Lot, l.Expiry, l.LocationId, l.Sublocation, null, false, null))]));

    // A requisition of flour for the department, raised by the keeper and approved in full by the supervisor; its id.
    private static async Task<int> ApprovedAsync(World w, int departmentId, decimal kilos)
    {
        var id = await UseCase<IRequisitionEditor>(w.Keeper).SubmitAsync(new RequisitionSaveRequest(new RequisitionDetail(
            0, null, RequisitionStatus.Draft, Today, Today.AddDays(1), departmentId, Location.WarehouseId, null, null, 0, null, null, null, null,
            [new RequisitionLineDetail(0, w.Flour, w.Kg, kilos)]), null), Cancellation);
        var submitted = await UseCase<IRequisitionQueries>(w.Keeper).GetAsync(id, Cancellation);
        await UseCase<IRequisitionEditor>(w.Supervisor).ApproveAsync(new RequisitionApproval(id, submitted.UpdatedAt, []), Cancellation);
        return id;
    }

    private sealed record World(ServiceProvider Keeper, ServiceProvider Supervisor, User KeeperUser, int Kg, int Flour, int Mills, int Chiller, int Production, int Kitchen);

    private async Task<World> WorldAsync()
    {
        var keeperUser = await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.Requisitions, edit: true), Right(AccessArea.Releases, edit: true), Right(AccessArea.Returns, edit: true),
        ]);
        var supervisorUser = await SeedUserAsync("supervisor", rights: [Right(AccessArea.Requisitions, approve: true)]);
        var keeper = UseCasesAs(keeperUser);
        var supervisor = UseCasesAs(supervisorUser);
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation)).Single().Id;
        await UseCase<ILocationEditor>(keeper).SaveAsync(new([new LocationDetail(0, "Chiller", true, [])], [], []), Cancellation);
        var chiller = (await UseCase<ILocationEditor>(keeper).GetAllAsync(Cancellation)).Single(l => l.Name == "Chiller").Id;
        var mills = await UseCase<ISupplierEditor>(keeper).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "F1", "Flour", null, null, kg, null, null, null, null, null, null, null, null, Location.WarehouseId, "A1", true, null, null, true, null, null, []), null), Cancellation);
        return new World(keeper, supervisor, keeperUser, kg, flour, mills, chiller, await SeedDepartmentAsync("Production"), await SeedDepartmentAsync("Kitchen"));
    }
}
