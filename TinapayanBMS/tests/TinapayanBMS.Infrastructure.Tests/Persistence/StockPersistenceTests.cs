using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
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
    private static readonly DateOnly Expiry = new(2027, 3, 1);

    private StockRepository CreateRepository() => new(CreateDbContextFactory());

    private Task AddFlourAsync() => AddLotAsync("GM-1101", 25000m, Expiry);

    [Test]
    public async Task The_lots_are_read_earliest_expiry_first_without_those_used_up()
    {
        await AddStockSetupAsync();
        await AddFlourAsync();
        await AddLotAsync("GM-1102", 5000m, new DateOnly(2027, 2, 1));
        await AddLotAsync("GM-1100", 1000m, new DateOnly(2027, 1, 1));
        await AddLotAsync("GM-1100", -1000m, new DateOnly(2027, 1, 1));

        (await CreateRepository().GetLotsAsync(Cancellation)).Should().Equal(
            new StockLot(1, "Flour", "GM-1102", new DateOnly(2027, 2, 1), 5000m), new StockLot(1, "Flour", "GM-1101", Expiry, 25000m));
    }

    [Test]
    public async Task A_loss_comes_off_its_lot_initialled_by_QA_and_never_beyond_what_the_card_has()
    {
        await AddStockSetupAsync();
        var repository = CreateRepository();
        await AddFlourAsync();

        await repository.RecordLossAsync(new StockLoss(1, "gm-1101", Expiry, 1500m, " Torn sack ", "Dana Go", "Carla Diaz"), Arrived.AddDays(1), Cancellation);
        var beyond = () => repository.RecordLossAsync(new StockLoss(1, "GM-1101", Expiry, 30000m, "Spilled", "Dana Go", "Carla Diaz"), Arrived, Cancellation);
        var notQa = () => repository.RecordLossAsync(new StockLoss(1, "GM-1101", Expiry, 10m, "Spilled", "Dana Go", "Pia Santos"), Arrived, Cancellation);

        (await repository.GetLotsAsync(Cancellation)).Single().Grams.Should().Be(23500m, "the lot is matched ignoring case");
        var loss = (await repository.GetCardAsync(1, Cancellation))[^1];
        (loss.Kind, loss.Quantity, loss.Reason, loss.ConfirmedBy).Should().Be((StockMovementKind.Loss, -1500m, "Torn sack", "Carla Diaz"));
        (await beyond.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Pre-weigh's card has 23,500 g of Flour, lot GM-1101, so 30,000 g cannot be taken*");
        (await notQa.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Pia Santos is not an active QA*");
    }

    [Test]
    public async Task The_materials_are_the_copys_purchased_ingredients()
    {
        await AddStockSetupAsync();

        var materials = await CreateRepository().GetMaterialsAsync(Cancellation);

        materials.Should().Equal(new StockMaterial(1, "Flour", "Dry Goods"), new StockMaterial(2, "Sugar", "Dry Goods"));
    }

    [Test]
    public async Task An_adjustment_changes_the_card_only_once_investigated_approved_and_posted()
    {
        await AddStockSetupAsync();
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        await AddStaffAsync("Uma Lim", StaffRoles.UpperManagement);
        var repository = CreateRepository();
        await AddFlourAsync();
        var lot = (await repository.GetLotsAsync(Cancellation)).Single();

        var number = await repository.RaiseAdjustmentAsync(lot, 24000m, "Dana Go", Arrived.AddDays(1), Cancellation);
        var sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        var postEarly = () => repository.PostAdjustmentAsync(sar.Id, sar.Version, "Dana Go", Arrived, Cancellation);
        (await postEarly.Should().ThrowAsync<BusinessRuleException>()).WithMessage("SAR-2026-0001 is to investigate*");
        var decideEarly = () => repository.DecideAdjustmentAsync(sar.Id, sar.Version, true, "Uma Lim", Arrived, Cancellation);
        await decideEarly.Should().ThrowAsync<BusinessRuleException>();
        await repository.InvestigateAdjustmentAsync(sar.Id, sar.Version, "A torn sack not recorded as a loss", "Ana Reyes", Arrived.AddDays(1), Cancellation);
        var stale = () => repository.InvestigateAdjustmentAsync(sar.Id, sar.Version, "Again", "Ana Reyes", Arrived, Cancellation);
        await stale.Should().ThrowAsync<BusinessRuleException>();
        sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        var notManagement = () => repository.DecideAdjustmentAsync(sar.Id, sar.Version, true, "Ana Reyes", Arrived, Cancellation);
        (await notManagement.Should().ThrowAsync<BusinessRuleException>()).WithMessage("Ana Reyes is not an active Upper Management*");
        await repository.DecideAdjustmentAsync(sar.Id, sar.Version, true, "Uma Lim", Arrived.AddDays(1), Cancellation);
        (await repository.GetLotsAsync(Cancellation)).Single().Grams.Should().Be(25000m, "nothing changes the card before it is posted");
        sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        await repository.PostAdjustmentAsync(sar.Id, sar.Version, "Dana Go", Arrived.AddDays(2), Cancellation);

        number.Should().Be("SAR-2026-0001");
        (await repository.GetLotsAsync(Cancellation)).Single().Grams.Should().Be(24000m);
        var posted = (await repository.GetCardAsync(1, Cancellation))[^1];
        (posted.Kind, posted.Quantity, posted.Reference, posted.Reason, posted.By, posted.ConfirmedBy).Should().Be(
            (StockMovementKind.Adjustment, -1000m, "SAR-2026-0001", "A torn sack not recorded as a loss", "Dana Go", "Uma Lim"));
        StockAdjustmentRules.StepOf((await repository.GetAdjustmentsAsync(Cancellation)).Single()).Should().Be(AdjustmentStep.Posted);
    }

    [Test]
    public async Task The_first_count_of_a_lot_no_card_has_is_an_adjustment_from_nothing()
    {
        await AddStockSetupAsync();
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        await AddStaffAsync("Uma Lim", StaffRoles.UpperManagement);
        var repository = CreateRepository();

        await repository.RaiseAdjustmentAsync(new StockLot(1, "Flour", "GM-1", Expiry, 0m), 12000m, "Dana Go", Arrived, Cancellation);
        var sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        await repository.InvestigateAdjustmentAsync(sar.Id, sar.Version, "On the shelf when the cards were started", "Ana Reyes", Arrived, Cancellation);
        sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        await repository.DecideAdjustmentAsync(sar.Id, sar.Version, true, "Uma Lim", Arrived, Cancellation);
        sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        await repository.PostAdjustmentAsync(sar.Id, sar.Version, "Dana Go", Arrived, Cancellation);

        sar.CardGrams.Should().Be(0m);
        (await repository.GetLotsAsync(Cancellation)).Should().Equal(new StockLot(1, "Flour", "GM-1", Expiry, 12000m));
    }

    [Test]
    public async Task A_count_that_matches_its_card_raises_nothing_and_a_declined_request_is_never_posted()
    {
        await AddStockSetupAsync();
        await AddStaffAsync("Ana Reyes", StaffRoles.ProductionPlanner);
        await AddStaffAsync("Uma Lim", StaffRoles.UpperManagement);
        var repository = CreateRepository();
        await AddFlourAsync();
        var lot = (await repository.GetLotsAsync(Cancellation)).Single();

        var same = () => repository.RaiseAdjustmentAsync(lot, 25000m, "Dana Go", Arrived, Cancellation);
        var notCustodian = () => repository.RaiseAdjustmentAsync(lot, 26000m, "Pia Santos", Arrived, Cancellation);
        await repository.RaiseAdjustmentAsync(lot, 26000m, "Dana Go", Arrived, Cancellation);
        var sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        await repository.InvestigateAdjustmentAsync(sar.Id, sar.Version, "Counted twice", "Ana Reyes", Arrived, Cancellation);
        sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        await repository.DecideAdjustmentAsync(sar.Id, sar.Version, false, "Uma Lim", Arrived, Cancellation);
        sar = (await repository.GetAdjustmentsAsync(Cancellation)).Single();
        var post = () => repository.PostAdjustmentAsync(sar.Id, sar.Version, "Dana Go", Arrived, Cancellation);

        (await same.Should().ThrowAsync<BusinessRuleException>()).WithMessage("The count is what the card has*");
        await notCustodian.Should().ThrowAsync<BusinessRuleException>();
        (await post.Should().ThrowAsync<BusinessRuleException>()).WithMessage("SAR-2026-0001 is declined*");
        (await repository.GetLotsAsync(Cancellation)).Single().Grams.Should().Be(25000m);
    }
}
