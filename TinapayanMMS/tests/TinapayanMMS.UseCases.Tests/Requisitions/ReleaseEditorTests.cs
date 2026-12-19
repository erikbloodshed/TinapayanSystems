using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Purchasing;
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
    public async Task A_draft_is_released_all_at_once_on_the_proposed_lots_with_the_department_and_numbered_as_it_goes()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, ("L1", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", 30m), ("L2", new DateOnly(2027, 2, 1), Location.WarehouseId, "B2", 20m),
            ("L3", new DateOnly(2027, 1, 15), w.Chiller, "C1", 50m));
        var id = await DraftAsync(w, w.Production, 60m);

        var plan = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(id, Cancellation);
        var line = plan.Lines.Single();
        line.Proposed.Select(p => (Lot(line, p.LotId), p.Quantity, p.IsElsewhere)).Should().Equal(("L2", 20m, false), ("L1", 30m, false), ("L3", 10m, true));
        var part = () => UseCase<IReleaseEditor>(keeper).PostAsync(Request(plan, "Juan", [.. line.Proposed.Take(2)]), Cancellation);
        await part.Should().ThrowAsync<BusinessRuleException>().WithMessage("Flour: 50 picked of the 60 to release. A requisition is released all at once*");
        var tooMuch = () => UseCase<IReleaseEditor>(keeper).PostAsync(Request(plan, "Juan", [.. line.Proposed.Take(2), line.Proposed[2] with { Quantity = 11m }]), Cancellation);
        await tooMuch.Should().ThrowAsync<BusinessRuleException>().WithMessage("Flour: 61 is more than the 60 to release.");
        await UseCase<IReleaseEditor>(keeper).PostAsync(Request(plan, "Juan", [.. line.Proposed]), Cancellation);
        var released = await UseCase<IRequisitionQueries>(keeper).GetAsync(id, Cancellation);
        var again = () => UseCase<IReleaseEditor>(keeper).PostAsync(
            new ReleaseRequest(id, released.UpdatedAt, Today, "Juan", null, [new ReleasePick(released.Lines.Single().Id, 1, Location.WarehouseId, "A1", 1m)]), Cancellation);

        (released.Number, released.Status, released.Lines.Single().ReleasedStandardQuantity).Should().Be(("MRS-2026-0001", RequisitionStatus.Released, 60m));
        (await UseCase<IReleaseQueries>(keeper).GetPlanAsync(id, Cancellation)).Earlier.Single().Should().Match<ReleaseSummary>(r => r.Number == "MIS-2026-0001" && r.ReceivedBy == "Juan");
        await again.Should().ThrowAsync<BusinessRuleException>().WithMessage("MRS-2026-0001 is released, so nothing is released against it.");
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(40m);
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation)).Where(c => c.Type == StockMovementType.Release)
            .Select(c => (c.FormNumber, c.Department, c.Out)).Should().BeEquivalentTo(
                [("MIS-2026-0001", "Production", 20m), ("MIS-2026-0001", "Production", 30m), ("MIS-2026-0001", "Production", 10m)]);
    }

    [Test]
    public async Task A_lot_out_of_date_on_the_day_or_with_nothing_at_the_place_is_refused()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, ("SOON", new DateOnly(2026, 12, 20), Location.WarehouseId, "A1", 10m));
        var id = await DraftAsync(w, w.Production, 5m);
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
        await ReceiveAsync(w, ("L1", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", 40m));
        var plans = new List<ReleasePlan>();
        foreach (var department in new[] { w.Production, w.Kitchen })
        {
            plans.Add(await UseCase<IReleaseQueries>(keeper).GetPlanAsync(await DraftAsync(w, department, 30m), Cancellation));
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
    public async Task Where_the_shop_allows_it_a_release_takes_a_lot_below_zero_and_the_receipt_typed_in_after_puts_it_right()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await AllowNegativeStockAsync(w);
        await ReceiveAsync(w, ("L1", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", 10m));
        var first = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(await DraftAsync(w, w.Production, 10m), Cancellation);
        await UseCase<IReleaseEditor>(keeper).PostAsync(Request(first, "Juan", [.. first.Lines.Single().Proposed]), Cancellation);

        // The next delivery has come but its receipt isn't typed in yet, so the lot is at 0: it's still picked, by hand,
        // as nothing is proposed from a place with nothing at it.
        var second = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(await DraftAsync(w, w.Kitchen, 5m), Cancellation);
        var emptied = second.Lines.Single().Lots.Single();
        await UseCase<IReleaseEditor>(keeper).PostAsync(
            Request(second, "Maria", [new ProposedPick(emptied.LotId, emptied.LocationId, emptied.Sublocation, 5m, false)]), Cancellation);
        var owed = (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total;
        await ReceiveAsync(w, ("L1", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", 20m));

        second.AllowsNegativeStock.Should().BeTrue("the plan tells the Release panel to warn instead of leaving the server to refuse it");
        emptied.Quantity.Should().Be(0m, "the lot is still there to pick, at nothing");
        second.Lines.Single().Proposed.Should().BeEmpty("nothing is proposed from a place with nothing at it");
        owed.Should().Be(-5m);
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Total.Should().Be(15m);
    }

    [Test]
    public async Task With_negative_stock_off_a_lot_with_nothing_at_its_place_is_out_of_the_panel_altogether()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, ("L1", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", 10m));
        var first = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(await DraftAsync(w, w.Production, 10m), Cancellation);
        await UseCase<IReleaseEditor>(keeper).PostAsync(Request(first, "Juan", [.. first.Lines.Single().Proposed]), Cancellation);

        var second = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(await DraftAsync(w, w.Kitchen, 5m), Cancellation);

        second.AllowsNegativeStock.Should().BeFalse();
        second.Lines.Single().Lots.Should().BeEmpty("a lot at 0 is nothing to pick while the shop refuses a place below 0");
    }

    [Test]
    public async Task What_comes_back_goes_to_the_lot_and_place_it_left_and_never_more_than_is_still_out()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, ("L1", new DateOnly(2027, 3, 1), Location.WarehouseId, "A1", 50m));
        var plan = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(await DraftAsync(w, w.Production, 30m), Cancellation);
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

    [Test]
    public async Task A_line_typed_in_a_unit_that_doesnt_divide_its_standard_one_is_released_from_what_is_on_hand()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "pack", "pk")], [], []), Cancellation);
        var pack = (await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "pk").Id;
        var eggs = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "Eggs", null, null, w.Kg, null, null, pack, 3m, null, null, null, null, Location.WarehouseId, "A1", false, null, null, true, null, null, []), null), Cancellation);
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(keeper), w.Mills, Today, Came(eggs, w.Kg, 11m, "E-1", null, Location.WarehouseId, "A1", null));
        var id = await UseCase<IRequisitionEditor>(keeper).SaveAsync(new RequisitionSaveRequest(new RequisitionDetail(
            0, null, RequisitionStatus.Draft, Today, Today.AddDays(1), w.Production, Location.WarehouseId, null, null, 0, null, null,
            [new RequisitionLineDetail(0, eggs, pack, 3.6667m)]), null), Cancellation);

        var plan = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(id, Cancellation);
        await UseCase<IReleaseEditor>(keeper).PostAsync(Request(plan, "Juan", plan.Lines.Single().Proposed), Cancellation);

        (plan.Lines.Single().Remaining, plan.Lines.Single().Proposed.Single().Quantity).Should().Be((11.0001m, 11m), "3.6667 packs of 3 is 11.0001, and 11 is on hand");
        (await UseCase<IRequisitionQueries>(keeper).GetAsync(id, Cancellation)).Status.Should().Be(RequisitionStatus.Released);
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(eggs, Cancellation)).Total.Should().Be(0m);
    }

    [Test]
    public async Task A_non_stocked_item_is_released_with_no_lot_from_where_it_is_issued_and_takes_nothing_out_of_stock()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        var gas = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new ItemDetail(
            0, "LPG", null, null, w.Kg, null, null, null, null, null, null, null, null, null, string.Empty, false, null, null, true, null, null, [])
            with { InventoryType = InventoryType.NonStocked }, null), Cancellation);
        var id = await UseCase<IRequisitionEditor>(keeper).SaveAsync(new RequisitionSaveRequest(new RequisitionDetail(
            0, null, RequisitionStatus.Draft, Today, Today.AddDays(1), w.Production, w.Chiller, null, null, 0, null, null,
            [new RequisitionLineDetail(0, gas, w.Kg, 11m)]), null), Cancellation);

        var plan = await UseCase<IReleaseQueries>(keeper).GetPlanAsync(id, Cancellation);
        var line = plan.Lines.Single();
        var withALot = () => UseCase<IReleaseEditor>(keeper).PostAsync(Request(plan, "Juan", [line.Proposed.Single() with { LotId = 1 }]), Cancellation);
        await withALot.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: LPG isn't stocked, so it's released with no lot.*");
        await UseCase<IReleaseEditor>(keeper).PostAsync(Request(plan, "Juan", line.Proposed), Cancellation);

        (line.IsStocked, line.Lots.Count).Should().Be((false, 0));
        line.Proposed.Should().Equal(new ProposedPick(null, w.Chiller, string.Empty, 11m, false));
        (await UseCase<IRequisitionQueries>(keeper).GetAsync(id, Cancellation)).Status.Should().Be(RequisitionStatus.Released);
        await using var db = CreateDbContext();
        (await db.StockMovements.AsNoTracking().CountAsync(Cancellation)).Should().Be(0);
        (await db.Set<ReleaseLine>().AsNoTracking().SingleAsync(Cancellation)).Should().Match<ReleaseLine>(l => l.LotId == null && l.LocationId == w.Chiller && l.Quantity == 11m);
    }

    private static string Lot(ReleasePlanLine line, int? lotId) => line.Lots.First(l => l.LotId == lotId).LotNumber;

    // Settings → Stock and Purchasing's negative stock (docs/adr/0022), as the shop's administrator turns it on.
    private static async Task AllowNegativeStockAsync(World w)
    {
        var stores = UseCase<IStoresSettingsEditor>(w.Keeper);
        var stored = await stores.GetAsync(Cancellation);
        await stores.SaveAsync(stored with { AllowsNegativeStock = true }, Cancellation);
    }

    private static ReleaseRequest Request(ReleasePlan plan, string receivedBy, IReadOnlyList<ProposedPick> picks) => new(
        plan.RequisitionId, plan.SavedAt, Today, receivedBy, null,
        [.. picks.Select(p => new ReleasePick(plan.Lines.Single().RequisitionLineId, p.LotId, p.LocationId, p.Sublocation, p.Quantity))]);

    private static StoresReturnSaveRequest Return(int id, int departmentId, int releaseLineId, decimal quantity) =>
        new(new StoresReturnDetail(id, null, ReceiptStatus.Draft, Today, departmentId, null, null, null, null, [new StoresReturnLineDetail(releaseLineId, quantity)]), null);

    private async Task ReceiveAsync(World w, params (string Lot, DateOnly Expiry, int LocationId, string Sublocation, decimal Kilos)[] lots) =>
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(w.Keeper), w.Mills, Today, [.. lots.Select(l => Came(w.Flour, w.Kg, l.Kilos, l.Lot, l.Expiry, l.LocationId, l.Sublocation))]);

    // A requisition of flour for the department, typed in by the keeper and saved; its id.
    private static Task<int> DraftAsync(World w, int departmentId, decimal kilos) =>
        UseCase<IRequisitionEditor>(w.Keeper).SaveAsync(new RequisitionSaveRequest(new RequisitionDetail(
            0, null, RequisitionStatus.Draft, Today, Today.AddDays(1), departmentId, Location.WarehouseId, null, null, 0, null, null,
            [new RequisitionLineDetail(0, w.Flour, w.Kg, kilos)]), null), Cancellation);

    private sealed record World(ServiceProvider Keeper, User KeeperUser, int Kg, int Flour, int Mills, int Chiller, int Production, int Kitchen);

    private async Task<World> WorldAsync()
    {
        var keeperUser = await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.Requisitions, edit: true), Right(AccessArea.Releases, edit: true), Right(AccessArea.Returns, edit: true),
        ]);
        var keeper = UseCasesAs(keeperUser);
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation)).Single().Id;
        await UseCase<ILocationEditor>(keeper).SaveAsync(new([new LocationDetail(0, "Chiller", true, [])], [], []), Cancellation);
        var chiller = (await UseCase<ILocationEditor>(keeper).GetAllAsync(Cancellation)).Single(l => l.Name == "Chiller").Id;
        var mills = await UseCase<ISupplierEditor>(keeper).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, null, null, null, null, null, null, null, null, Location.WarehouseId, "A1", true, null, null, true, null, null, []), null), Cancellation);
        return new World(keeper, keeperUser, kg, flour, mills, chiller, await SeedDepartmentAsync("Production"), await SeedDepartmentAsync("Kitchen"));
    }
}
