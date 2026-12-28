using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Tests.Common.Fixtures;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.MaterialTransfers;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Reports;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.UseCases.Suppliers;
using TinapayanMMS.UseCases.Tests.Fixtures;

namespace TinapayanMMS.UseCases.Tests.MaterialTransfers;

/// <summary>
/// Material transfers (docs/adr/0050): saved as drafts that move no stock, numbered like an order; Transfer deducts their
/// lines and locks them; Reopen unlocks them, and the next Transfer moves only what changed.
/// </summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class MaterialTransferEditorTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateOnly Today = new(2026, 12, 9);

    [Test]
    public async Task Save_numbers_a_new_transfer_by_its_years_series_and_moves_no_stock()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, (Location.WarehouseId, "A1", 50m));

        var first = await Editor(w).SaveAsync(New(w, Line(w, 10m)), Cancellation);
        var second = await Editor(w).SaveAsync(New(w, Line(w, 5m)), Cancellation);
        var nextYear = await Editor(w).SaveAsync(New(w, Line(w, 5m)) with { Transfer = New(w, Line(w, 5m)).Transfer with { TransferredOn = new(2027, 1, 4) } }, Cancellation);

        (await Get(w, first)).Should().Match<MaterialTransferDetail>(t => t.Number == "MT-2026-0001" && t.Status == MaterialTransferStatus.Draft);
        (await Get(w, second)).Number.Should().Be("MT-2026-0002");
        (await Get(w, nextYear)).Number.Should().Be("MT-2027-0001");
        (await OnHandAsync(w)).Should().Be(50m);
        (await UseCase<IMaterialTransferQueries>(keeper).ListAsync(Cancellation)).Should().OnlyContain(t => t.Waits && t.Department == "Production");
    }

    [Test]
    public async Task A_quantity_that_rounds_to_0_is_refused_not_saved_as_0()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;

        var save = () => Editor(w).SaveAsync(New(w, Line(w, 0.00004m)), Cancellation);

        await save.Should().ThrowAsync<BusinessRuleException>().WithMessage("Line 1: type how much of Flour is transferred, above 0.");
    }

    [Test]
    public async Task Transfer_deducts_the_lines_from_their_places_with_the_department_and_locks_it()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, (Location.WarehouseId, "A1", 50m), (w.Chiller, "C1", 20m));

        var id = await Editor(w).TransferAsync(New(w, Line(w, 10m), Line(w, 4m, w.Chiller, "C1")), Cancellation);
        var transferred = await Get(w, id);
        var save = () => Editor(w).SaveAsync(new(transferred, transferred.UpdatedAt), Cancellation);
        var again = () => Editor(w).TransferAsync(new(transferred, transferred.UpdatedAt), Cancellation);

        transferred.Status.Should().Be(MaterialTransferStatus.Transferred);
        transferred.Lines.Select(l => (l.SettledStandardQuantity, l.SettledLocationId)).Should().Equal((10m, Location.WarehouseId), (4m, w.Chiller));
        (await OnHandAsync(w)).Should().Be(56m);
        (await UseCase<IStockQueries>(keeper).GetStockCardAsync(w.Flour, Cancellation)).Where(c => c.Type == StockMovementType.Release)
            .Select(c => (c.FormNumber, c.Department, c.Out)).Should().BeEquivalentTo([("MT-2026-0001", "Production", 10m), ("MT-2026-0001", "Production", 4m)]);
        await save.Should().ThrowAsync<BusinessRuleException>().WithMessage("MT-2026-0001 is transferred, so it doesn't change: reopen it first.");
        await again.Should().ThrowAsync<BusinessRuleException>().WithMessage("MT-2026-0001 is transferred, so it doesn't change: reopen it first.");
        (await UseCase<IMaterialTransferQueries>(keeper).ListAsync(Cancellation)).Single().Waits.Should().BeFalse();
    }

    [Test]
    public async Task After_a_reopen_transfer_moves_only_what_changed_and_nothing_when_nothing_did()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, (Location.WarehouseId, "A1", 50m), (w.Chiller, "C1", 20m));
        var id = await Editor(w).TransferAsync(New(w, Line(w, 10m), Line(w, 4m), Line(w, 3m)), Cancellation);

        var reopened = await ReopenAsync(w, id);
        (await OnHandAsync(w)).Should().Be(53m, "reopening moves no stock");
        await Editor(w).TransferAsync(new(reopened, reopened.UpdatedAt), Cancellation);
        (await OnHandAsync(w)).Should().Be(53m, "nothing changed");

        reopened = await ReopenAsync(w, id);
        var edited = reopened with
        {
            Lines =
            [
                reopened.Lines[0] with { Quantity = 6m },
                reopened.Lines[1] with { LocationId = w.Chiller, Sublocation = "C1" },
            ],
        };
        await Editor(w).SaveAsync(new(edited, reopened.UpdatedAt), Cancellation);
        var saved = await Get(w, id);
        (await OnHandAsync(w)).Should().Be(53m, "a save moves no stock");
        saved.Lines.Should().HaveCount(3).And.ContainSingle(l => l.Removed, "the line taken off waits for Transfer to put its stock back");
        await Editor(w).TransferAsync(new(saved, saved.UpdatedAt), Cancellation);

        var places = (await UseCase<IStockQueries>(keeper).GetItemStockAsync(w.Flour, Cancellation)).Places;
        places.Select(p => (p.LocationId, p.Quantity)).Should().BeEquivalentTo([(Location.WarehouseId, 44m), (w.Chiller, 16m)],
            "6 of 50 left the warehouse, 4 left the chiller instead, and the line taken off came back");
        (await Get(w, id)).Should().Match<MaterialTransferDetail>(t => t.Status == MaterialTransferStatus.Transferred && t.Lines.Count == 2);
    }

    [Test]
    public async Task Transfer_never_takes_a_place_below_zero_and_a_non_stocked_item_moves_nothing()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, (Location.WarehouseId, "A1", 5m));
        var bags = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "Paper bags", null, null, w.Kg, null, null, null, null, null, null, null, null, Location.WarehouseId, string.Empty, null, true, null, null, [],
            InventoryType: InventoryType.NonStocked), null), Cancellation);

        var tooMuch = () => Editor(w).TransferAsync(New(w, Line(w, 6m)), Cancellation);
        await tooMuch.Should().ThrowAsync<BusinessRuleException>().WithMessage("*Flour*");
        (await OnHandAsync(w)).Should().Be(5m, "nothing of a refused transfer is kept");

        var id = await Editor(w).TransferAsync(New(w, Line(w, 2m) with { ItemId = bags, Sublocation = "Z9" }), Cancellation);
        (await Get(w, id)).Lines.Single().Should().Match<IssuedLineDetail>(l => !l.BringsStock && l.Sublocation == string.Empty && l.SettledStandardQuantity == 2m);
        (await UseCase<IStockQueries>(keeper).GetItemStockAsync(bags, Cancellation)).Total.Should().Be(0m);
    }

    [Test]
    public async Task Only_a_transfer_that_never_moved_stock_is_deleted_and_one_taken_back_in_full_can_be()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, (Location.WarehouseId, "A1", 50m));
        var draft = await Editor(w).SaveAsync(New(w, Line(w, 1m)), Cancellation);
        var id = await Editor(w).TransferAsync(New(w, Line(w, 10m)), Cancellation);
        var transferred = await Get(w, id);

        await Editor(w).DeleteAsync(new(draft, (await Get(w, draft)).UpdatedAt), Cancellation);
        var delete = () => Editor(w).DeleteAsync(new(id, transferred.UpdatedAt), Cancellation);
        await delete.Should().ThrowAsync<BusinessRuleException>().WithMessage("MT-2026-0002 has moved stock, so it's kept.*");

        var reopened = await ReopenAsync(w, id);
        await Editor(w).TransferAsync(new(reopened with { Lines = [] }, reopened.UpdatedAt), Cancellation);
        var emptied = await Get(w, id);
        (emptied.Status, emptied.Lines.Count, await OnHandAsync(w)).Should().Be((MaterialTransferStatus.Draft, 0, 50m));
        await Editor(w).DeleteAsync(new(id, emptied.UpdatedAt), Cancellation);
        (await UseCase<IMaterialTransferQueries>(keeper).ListAsync(Cancellation)).Should().BeEmpty();
    }

    [Test]
    public async Task Its_department_stays_once_it_moved_stock_and_a_stale_form_is_refused()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, (Location.WarehouseId, "A1", 50m));
        var id = await Editor(w).TransferAsync(New(w, Line(w, 10m)), Cancellation);
        var opened = await Get(w, id);
        var reopened = await ReopenAsync(w, id);

        var stale = () => Editor(w).SaveAsync(new(opened, opened.UpdatedAt), Cancellation);
        var otherDepartment = () => Editor(w).SaveAsync(new(reopened with { DepartmentId = w.Kitchen }, reopened.UpdatedAt), Cancellation);

        await stale.Should().ThrowAsync<BusinessRuleException>().WithMessage("*MT-2026-0001*");
        await otherDepartment.Should().ThrowAsync<BusinessRuleException>().WithMessage("MT-2026-0001's materials went to its department, so the department stays.");
    }

    [Test]
    public async Task Consumption_per_department_counts_a_corrected_transfer_once()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, (Location.WarehouseId, "A1", 50m));
        var id = await Editor(w).TransferAsync(New(w, Line(w, 10m)), Cancellation);
        var reopened = await ReopenAsync(w, id);
        await Editor(w).TransferAsync(new(reopened with { Lines = [reopened.Lines[0] with { Quantity = 7m }] }, reopened.UpdatedAt), Cancellation);

        var use = await UseCase<IReportQueries>(keeper).ConsumptionAsync(new(2000, 1, 1), new(2100, 1, 1), Cancellation);

        use.Single().Should().Match<ConsumptionRow>(r => r.Department == "Production" && r.Released == 7m);
    }

    [Test]
    public async Task Someone_without_the_right_can_neither_see_nor_transfer()
    {
        var w = await WorldAsync();
        var looker = await SeedUserAsync("looker", rights: [Right(AccessArea.MaterialTransfers)]);
        using var viewer = UseCasesAs(looker);
        using var stranger = UseCasesAs(await SeedUserAsync("stranger"));

        await UseCase<IMaterialTransferQueries>(viewer).ListAsync(Cancellation);
        var save = () => UseCase<IMaterialTransferEditor>(viewer).SaveAsync(New(w, Line(w, 1m)), Cancellation);
        var list = () => UseCase<IMaterialTransferQueries>(stranger).ListAsync(Cancellation);

        await save.Should().ThrowAsync<NoRightException>();
        await list.Should().ThrowAsync<NoRightException>();
    }

    // As if nothing had come in at a price: what's received without one leaves its supplier listed.
    private async Task UnpriceAsync()
    {
        await using var db = CreateDbContext();
        await db.Set<SupplierItem>().ExecuteDeleteAsync(Cancellation);
    }

    private static IMaterialTransferEditor Editor(World w) => UseCase<IMaterialTransferEditor>(w.Keeper);

    private static Task<MaterialTransferDetail> Get(World w, int id) => UseCase<IMaterialTransferQueries>(w.Keeper).GetAsync(id, Cancellation);

    private static async Task<MaterialTransferDetail> ReopenAsync(World w, int id)
    {
        await Editor(w).ReopenAsync(new(id, (await Get(w, id)).UpdatedAt), Cancellation);
        return await Get(w, id);
    }

    private static async Task<decimal> OnHandAsync(World w) => (await UseCase<IStockQueries>(w.Keeper).GetItemStockAsync(w.Flour, Cancellation)).Total;

    private static MaterialTransferSaveRequest New(World w, params IssuedLineDetail[] lines) => new(
        new MaterialTransferDetail(0, string.Empty, MaterialTransferStatus.Draft, Today, w.Production, Location.WarehouseId, "PS-12", "Juan", null, 0, null, null, lines),
        null);

    private static IssuedLineDetail Line(World w, decimal kilos, int? locationId = null, string sublocation = "A1") =>
        new(0, w.Flour, w.Kg, kilos, locationId ?? Location.WarehouseId, sublocation, Today);

    private async Task ReceiveAsync(World w, params (int LocationId, string Sublocation, decimal Kilos)[] places) =>
        await ReceiveOnAnOrderAsync(UseCase<IPurchaseOrderStockEditor>(w.Keeper), w.Mills, Today, [.. places.Select(p => Came(w.Flour, w.Kg, p.Kilos, p.LocationId, p.Sublocation))]);

    private sealed record World(ServiceProvider Keeper, int Kg, int Flour, int Mills, int Chiller, int Production, int Kitchen);

    private async Task<World> WorldAsync()
    {
        var keeperUser = await SeedUserAsync("keeper", rights:
        [
            Right(AccessArea.Items, edit: true), Right(AccessArea.Settings, edit: true), Right(AccessArea.Suppliers, edit: true), Right(AccessArea.Receiving, edit: true),
            Right(AccessArea.PurchaseOrders, edit: true), Right(AccessArea.MaterialTransfers, edit: true), Right(AccessArea.Reports),
        ]);
        var keeper = UseCasesAs(keeperUser);
        await UseCase<IUnitOfMeasureEditor>(keeper).SaveAsync(new([new UnitOfMeasureDetail(0, "kilogram", "kg")], [], []), Cancellation);
        var kg = (await UseCase<IUnitOfMeasureEditor>(keeper).GetAllAsync(Cancellation)).Single().Id;
        await UseCase<ILocationEditor>(keeper).SaveAsync(new([new LocationDetail(0, "Chiller", true, [])], [], []), Cancellation);
        var chiller = (await UseCase<ILocationEditor>(keeper).GetAllAsync(Cancellation)).Single(l => l.Name == "Chiller").Id;
        var mills = await UseCase<ISupplierEditor>(keeper).SaveAsync(
            new SupplierSaveRequest(new(0, "Mills Co", null, null, null, null, null, null, null, null, true, null), null), Cancellation);
        var flour = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(new(
            0, "Flour", null, null, kg, null, null, null, null, null, null, null, null, Location.WarehouseId, "A1", null, true, null, null, []), null), Cancellation);
        return new World(keeper, kg, flour, mills, chiller, await SeedDepartmentAsync("Production"), await SeedDepartmentAsync("Kitchen"));
    }

    [Test]
    public async Task Transfer_sets_what_each_line_costs_and_a_later_price_leaves_it()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, (Location.WarehouseId, "A1", 50m));
        await UnpriceAsync();
        await SeedSupplierPriceAsync(w.Flour, w.Mills, 52.75m);
        var units = UseCase<IUnitOfMeasureEditor>(keeper);
        await units.SaveAsync(new([new UnitOfMeasureDetail(0, "bag", "bg")], [], []), Cancellation);
        var bag = (await units.GetAllAsync(Cancellation)).Single(u => u.Abbreviation == "bg").Id;
        var flour = await UseCase<IItemQueries>(keeper).GetAsync(w.Flour, Cancellation);
        await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(flour with { IssuingUnitId = bag, IssuingFactor = 5m }, flour.UpdatedAt), Cancellation);

        var id = await Editor(w).SaveAsync(New(w, Line(w, 10m) with { SettledUnitCost = 1m, SettledCostFactor = 1m }, Line(w, 2m) with { UnitId = bag }), Cancellation);
        var draft = await Get(w, id);
        await Editor(w).TransferAsync(new(draft, draft.UpdatedAt), Cancellation);
        var transferred = await Get(w, id);
        await PriceAsync(60m);
        var choices = await UseCase<IMaterialTransferQueries>(keeper).GetChoicesAsync(Cancellation);
        var reopened = await ReopenAsync(w, id);
        var edited = reopened with { Lines = [reopened.Lines[0] with { UnitId = bag, Quantity = 1m }, reopened.Lines[1], Line(w, 3m)] };
        await Editor(w).TransferAsync(new(edited, reopened.UpdatedAt), Cancellation);

        draft.Lines.Should().OnlyContain(l => l.SettledUnitCost == null, "a draft has none yet, whatever a window sends");
        transferred.Lines.Select(l => (l.SettledUnitCost, l.SettledCostFactor)).Should().Equal((52.75m, 1m), (52.75m, 1m));
        choices.Costs.Should().Equal(new ItemCost(w.Flour, 60m, 1m));
        (await Get(w, id)).Lines.Select(l => l.SettledUnitCost).Should().Equal([52.75m, 52.75m, 60m], "what left at 52.75 a kilo stays at it, by the bag too; the line added is at the price now");

        // Another item picked by mistake and saved, then the first again: nothing moved, so nothing costs otherwise.
        var sugar = await UseCase<IItemEditor>(keeper).SaveAsync(new ItemSaveRequest(flour with { Id = 0, Name = "Sugar", UpdatedAt = null }, null), Cancellation);
        reopened = await ReopenAsync(w, id);
        await Editor(w).SaveAsync(new(reopened with { Lines = [reopened.Lines[0] with { ItemId = sugar, UnitId = w.Kg }, .. reopened.Lines.Skip(1)] }, reopened.UpdatedAt), Cancellation);
        var mistaken = await Get(w, id);
        await Editor(w).TransferAsync(new(mistaken with { Lines = [mistaken.Lines[0] with { ItemId = w.Flour, UnitId = bag }, .. mistaken.Lines.Skip(1)] }, mistaken.UpdatedAt), Cancellation);
        (await Get(w, id)).Lines.Select(l => l.SettledUnitCost).Should().Equal(52.75m, 52.75m, 60m);

        async Task PriceAsync(decimal price)
        {
            await using var db = CreateDbContext();
            await db.Set<SupplierItem>().ExecuteUpdateAsync(set => set.SetProperty(s => s.LastPrice, price), Cancellation);
        }
    }

    [Test]
    public async Task A_line_with_no_price_known_has_no_cost_and_takes_one_when_it_s_transferred_again()
    {
        var w = await WorldAsync();
        using var keeper = w.Keeper;
        await ReceiveAsync(w, (Location.WarehouseId, "A1", 50m));
        await UnpriceAsync();

        var id = await Editor(w).TransferAsync(New(w, Line(w, 10m)), Cancellation);
        (await Get(w, id)).Lines.Single().SettledUnitCost.Should().BeNull();
        await SeedSupplierPriceAsync(w.Flour, w.Mills, 52.75m);
        (await Get(w, id)).Lines.Single().SettledUnitCost.Should().BeNull("it's locked");
        var reopened = await ReopenAsync(w, id);
        await Editor(w).TransferAsync(new(reopened, reopened.UpdatedAt), Cancellation);

        (await Get(w, id)).Lines.Single().SettledUnitCost.Should().Be(52.75m);
        (await OnHandAsync(w)).Should().Be(40m);
    }
}
