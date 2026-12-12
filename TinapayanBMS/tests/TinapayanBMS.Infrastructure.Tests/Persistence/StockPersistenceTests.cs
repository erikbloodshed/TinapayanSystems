using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Infrastructure.Repositories;
using TinapayanBMS.Infrastructure.Tests.Fixtures;
using TinapayanBMS.Tests.Common.Fixtures;

namespace TinapayanBMS.Infrastructure.Tests.Persistence;

[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class StockPersistenceTests(DatabaseFixture fixture) : PersistenceTestBase(fixture)
{
    private static readonly DateTime Arrived = new(2026, 12, 1, 8, 30, 0);

    private StockRepository CreateRepository() => new(CreateDbContextFactory());

    private static StockReceipt Delivery(int locationId, string by, params StockReceiptLine[] lines) =>
        new() { ReceivedAt = Arrived, LocationId = locationId, Supplier = "Golden Mills", DeliveryReference = "DR 5512", ReceivedBy = by, Lines = [.. lines] };

    private static StockReceiptLine Line(int material, decimal grams, string lot, int expiryMonth = 3, bool accepted = true, string? reason = null) =>
        new() { RmsMaterialId = material, Quantity = grams, Lot = lot, Expiry = new DateOnly(2027, expiryMonth, 1), IsAccepted = accepted, RejectReason = reason };

    [Test]
    public async Task A_delivery_is_numbered_and_only_what_passed_its_check_goes_onto_the_cards()
    {
        var warehouse = await AddStockSetupAsync();
        var repository = CreateRepository();

        var first = await repository.ReceiveAsync(
            Delivery(warehouse, "Pia Santos", Line(1, 50000m, "GM-1101"), Line(2, 10000m, "SG-7", reason: "Wet sacks", accepted: false)),
            Cancellation);
        var second = await repository.ReceiveAsync(Delivery(warehouse, "Pia Santos", Line(1, 25000m, "GM-1102", expiryMonth: 2)), Cancellation);

        first.Should().Be("RR-2026-0001");
        second.Should().Be("RR-2026-0002");
        (await repository.GetLotsAsync(Cancellation)).Select(l => (l.MaterialName, l.Lot, l.Grams, l.LocationName))
            .Should().Equal([("Flour", "GM-1102", 25000m, "Warehouse"), ("Flour", "GM-1101", 50000m, "Warehouse")], "earliest expiry first; the wet sugar was rejected");
        var card = await repository.GetCardAsync(1, warehouse, Cancellation);
        card.Select(m => (m.Kind, m.Quantity, m.Reference, m.By)).Should().Equal(
            (StockMovementKind.Receipt, 50000m, "RR-2026-0001", "Pia Santos"),
            (StockMovementKind.Receipt, 25000m, "RR-2026-0002", "Pia Santos"));
        var receipts = await repository.GetReceiptsAsync(10, Cancellation);
        receipts.Select(r => r.Number).Should().Equal("RR-2026-0002", "RR-2026-0001");
        receipts[1].Lines.Select(l => (l.MaterialName, l.IsAccepted, l.RejectReason)).Should().Equal(("Flour", true, null), ("Sugar", false, "Wet sacks"));
    }

    [Test]
    public async Task Bulk_is_received_by_the_PW_Officer_and_what_comes_straight_to_pre_weigh_by_a_Storekeeper()
    {
        var warehouse = await AddStockSetupAsync();
        var repository = CreateRepository();

        var storekeeperInWarehouse = () => repository.ReceiveAsync(Delivery(warehouse, "Dana Go", Line(1, 1000m, "A")), Cancellation);
        var officerInPreWeigh = () => repository.ReceiveAsync(Delivery(StockLocation.PreWeighId, "Pia Santos", Line(1, 1000m, "A")), Cancellation);

        (await storekeeperInWarehouse.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Dana Go isn't an active P&W Officer*");
        await officerInPreWeigh.Should().ThrowAsync<BusinessRuleException>();
        (await repository.ReceiveAsync(Delivery(StockLocation.PreWeighId, "Fe Ramos", Line(1, 1000m, "A")), Cancellation)).Should().Be("RR-2026-0001");
    }

    [Test]
    public async Task A_line_must_be_a_purchased_ingredient_of_the_copy()
    {
        var warehouse = await AddStockSetupAsync();

        var made = () => CreateRepository().ReceiveAsync(Delivery(warehouse, "Pia Santos", Line(3, 1000m, "A")), Cancellation);

        (await made.Should().ThrowAsync<BusinessRuleException>()).WithMessage("A line's material isn't a purchased ingredient*");
    }

    [Test]
    public async Task A_loss_comes_off_its_lot_initialled_by_QA_and_never_beyond_what_the_card_has()
    {
        var warehouse = await AddStockSetupAsync();
        var repository = CreateRepository();
        await repository.ReceiveAsync(Delivery(warehouse, "Pia Santos", Line(1, 25000m, "GM-1101")), Cancellation);
        var expiry = new DateOnly(2027, 3, 1);

        await repository.RecordLossAsync(new StockLoss(warehouse, 1, "gm-1101", expiry, 1500m, " Torn sack ", "Pia Santos", "Carla Diaz"), Arrived.AddDays(1), Cancellation);
        var beyond = () => repository.RecordLossAsync(new StockLoss(warehouse, 1, "GM-1101", expiry, 30000m, "Spilled", "Pia Santos", "Carla Diaz"), Arrived, Cancellation);
        var notQa = () => repository.RecordLossAsync(new StockLoss(warehouse, 1, "GM-1101", expiry, 10m, "Spilled", "Pia Santos", "Dana Go"), Arrived, Cancellation);

        (await repository.GetLotsAsync(Cancellation)).Single().Grams.Should().Be(23500m, "the lot is matched ignoring case");
        var loss = (await repository.GetCardAsync(1, warehouse, Cancellation))[^1];
        (loss.Kind, loss.Quantity, loss.Reason, loss.ConfirmedBy).Should().Be((StockMovementKind.Loss, -1500m, "Torn sack", "Carla Diaz"));
        (await beyond.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Warehouse's card has 23,500 g of Flour, lot GM-1101, so 30,000 g can't be taken*");
        (await notQa.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Dana Go isn't an active QA*");
    }

    [Test]
    public async Task Locations_are_added_and_renamed_and_kept_while_they_have_cards()
    {
        var warehouse = await AddStockSetupAsync();
        var repository = CreateRepository();
        var cold = await repository.SaveLocationAsync(new StockLocation { Name = " Cold Room " }, Cancellation);
        var spare = await repository.SaveLocationAsync(new StockLocation { Name = "Spare" }, Cancellation);
        await repository.ReceiveAsync(Delivery(cold, "Pia Santos", Line(1, 1000m, "A")), Cancellation);
        var opened = (await repository.GetLocationsAsync(Cancellation)).Single(l => l.Id == cold);
        await repository.SaveLocationAsync(new StockLocation { Id = cold, Name = "Chiller 1", Store = StockStore.Primary, IsActive = true, Version = opened.Version }, Cancellation);

        await repository.DeleteLocationAsync(spare, Cancellation);
        var withCards = () => repository.DeleteLocationAsync(cold, Cancellation);
        var preWeigh = () => repository.DeleteLocationAsync(StockLocation.PreWeighId, Cancellation);
        var twice = () => repository.SaveLocationAsync(new StockLocation { Name = "warehouse" }, Cancellation);
        var stale = () => repository.SaveLocationAsync(new StockLocation { Id = cold, Name = "Chiller 2", Store = StockStore.Primary, IsActive = true, Version = opened.Version }, Cancellation);

        (await repository.GetLocationsAsync(Cancellation)).Select(l => (l.Name, l.Store)).Should().Equal(
            ("Pre-weigh", StockStore.PreWeigh), ("Chiller 1", StockStore.Primary), ("Warehouse", StockStore.Primary));
        (await withCards.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Chiller 1 has stock cards*");
        await preWeigh.Should().ThrowAsync<BusinessRuleException>();
        (await twice.Should().ThrowAsync<BusinessRuleException>()).WithMessage("There's a location called warehouse already.");
        await stale.Should().ThrowAsync<SavedSinceException>();
        warehouse.Should().NotBe(cold);
    }

    [Test]
    public async Task The_materials_are_the_copys_purchased_ingredients_with_what_theyre_bought_in()
    {
        await AddStockSetupAsync();

        var materials = await CreateRepository().GetMaterialsAsync(Cancellation);

        materials.Should().Equal(new StockMaterial(1, "Flour", "Dry Goods", "bag", 25000m, 1250m), new StockMaterial(2, "Sugar", "Dry Goods", null, 1m));
    }

    [Test]
    public async Task A_receipt_and_its_card_lines_are_one_transaction()
    {
        var warehouse = await AddStockSetupAsync();
        var refused = () => CreateRepository().ReceiveAsync(Delivery(warehouse, "Pia Santos", Line(1, 1000m, "A"), Line(1, 500m, "a")), Cancellation);

        (await refused.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Flour's lot a is on two lines*");
        await using var dbContext = CreateDbContext();
        (await dbContext.StockReceipts.CountAsync(Cancellation), await dbContext.StockMovements.CountAsync(Cancellation)).Should().Be((0, 0));
    }

    [Test]
    public async Task An_adjustment_changes_the_card_only_once_investigated_approved_and_posted()
    {
        var warehouse = await AddStockSetupAsync();
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        await AddStaffAsync("Uma Lim", StaffRoles.UpperManagement);
        var repository = CreateRepository();
        await repository.ReceiveAsync(Delivery(warehouse, "Pia Santos", Line(1, 25000m, "GM-1101")), Cancellation);
        var lot = (await repository.GetLotsAsync(Cancellation)).Single();

        var number = await repository.RaiseAdjustmentAsync(lot, 24000m, "Pia Santos", Arrived.AddDays(1), Cancellation);
        var sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        var postEarly = () => repository.PostAdjustmentAsync(sar.Id, sar.Version, "Pia Santos", Arrived, Cancellation);
        (await postEarly.Should().ThrowAsync<BusinessRuleException>()).WithMessage("SAR-2026-0001 is to investigate*");
        var decideEarly = () => repository.DecideAdjustmentAsync(sar.Id, sar.Version, true, "Uma Lim", Arrived, Cancellation);
        await decideEarly.Should().ThrowAsync<BusinessRuleException>();
        await repository.InvestigateAdjustmentAsync(sar.Id, sar.Version, "A torn sack not recorded as a loss", "Ana Reyes", Arrived.AddDays(1), Cancellation);
        var stale = () => repository.InvestigateAdjustmentAsync(sar.Id, sar.Version, "Again", "Ana Reyes", Arrived, Cancellation);
        await stale.Should().ThrowAsync<BusinessRuleException>();
        sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        var notManagement = () => repository.DecideAdjustmentAsync(sar.Id, sar.Version, true, "Ana Reyes", Arrived, Cancellation);
        (await notManagement.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Ana Reyes isn't an active Upper Management*");
        await repository.DecideAdjustmentAsync(sar.Id, sar.Version, true, "Uma Lim", Arrived.AddDays(1), Cancellation);
        (await repository.GetLotsAsync(Cancellation)).Single().Grams.Should().Be(25000m, "nothing changes the card before it's posted");
        sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        await repository.PostAdjustmentAsync(sar.Id, sar.Version, "Pia Santos", Arrived.AddDays(2), Cancellation);

        number.Should().Be("SAR-2026-0001");
        (await repository.GetLotsAsync(Cancellation)).Single().Grams.Should().Be(24000m);
        var posted = (await repository.GetCardAsync(1, warehouse, Cancellation))[^1];
        (posted.Kind, posted.Quantity, posted.Reference, posted.Reason, posted.By, posted.ConfirmedBy).Should().Be(
            (StockMovementKind.Adjustment, -1000m, "SAR-2026-0001", "A torn sack not recorded as a loss", "Pia Santos", "Uma Lim"));
        StockAdjustmentRules.StepOf((await repository.GetAdjustmentsAsync(Cancellation)).Single()).Should().Be(AdjustmentStep.Posted);
    }

    [Test]
    public async Task A_count_that_matches_its_card_raises_nothing_and_a_declined_request_is_never_posted()
    {
        var warehouse = await AddStockSetupAsync();
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        await AddStaffAsync("Uma Lim", StaffRoles.UpperManagement);
        var repository = CreateRepository();
        await repository.ReceiveAsync(Delivery(warehouse, "Pia Santos", Line(1, 25000m, "GM-1101")), Cancellation);
        var lot = (await repository.GetLotsAsync(Cancellation)).Single();

        var same = () => repository.RaiseAdjustmentAsync(lot, 25000m, "Pia Santos", Arrived, Cancellation);
        var notCustodian = () => repository.RaiseAdjustmentAsync(lot, 26000m, "Dana Go", Arrived, Cancellation);
        await repository.RaiseAdjustmentAsync(lot, 26000m, "Pia Santos", Arrived, Cancellation);
        var sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        await repository.InvestigateAdjustmentAsync(sar.Id, sar.Version, "Counted twice", "Ana Reyes", Arrived, Cancellation);
        sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        await repository.DecideAdjustmentAsync(sar.Id, sar.Version, false, "Uma Lim", Arrived, Cancellation);
        sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        var post = () => repository.PostAdjustmentAsync(sar.Id, sar.Version, "Pia Santos", Arrived, Cancellation);

        (await same.Should().ThrowAsync<BusinessRuleException>()).WithMessage("The count is what the card has*");
        await notCustodian.Should().ThrowAsync<BusinessRuleException>();
        (await post.Should().ThrowAsync<BusinessRuleException>()).WithMessage("SAR-2026-0001 is declined*");
        (await repository.GetLotsAsync(Cancellation)).Single().Grams.Should().Be(25000m);
    }
}
