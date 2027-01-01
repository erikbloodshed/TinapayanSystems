using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>What a wastage or adjustment line must have, and the movements Stock Control's forms make.</summary>
public class StockControlRulesTests
{
    [Test]
    public async Task Wastage_is_always_taken_out_and_needs_its_place_and_reason()
    {
        var typedAsPositive = Line(change: 2.123456m, reason: WastageReason.Spilled);
        var nowhere = Line(change: -1m, reason: WastageReason.Spilled, locationId: 0);
        var noReason = Line(change: -1m, reason: null);

        StockControlRules.Check(AdjustmentKind.Wastage, typedAsPositive).Should().BeNull();
        typedAsPositive.Change.Should().Be(-2.1235m, "it is taken out, to 4 decimals");
        StockControlRules.Check(AdjustmentKind.Wastage, nowhere).Should().Be("Line 1: select the item and its place.");
        StockControlRules.Check(AdjustmentKind.Wastage, noReason).Should().Be("Line 1: select why it was wasted.");
        await Task.CompletedTask;
    }

    [Test]
    public async Task An_adjustment_changes_a_places_stock_either_way_and_never_by_nothing()
    {
        var found = Line(change: 5m, reason: WastageReason.Spilled, sublocation: " B2 ");
        var takingOut = Line(change: -5m);
        var nothing = Line(change: 0m);

        StockControlRules.Check(AdjustmentKind.Adjustment, found).Should().BeNull();
        (found.Sublocation, found.WastageReason).Should().Be(("B2", (WastageReason?)null), "an adjustment has no wastage reason");
        StockControlRules.Check(AdjustmentKind.Adjustment, takingOut).Should().BeNull();
        StockControlRules.Check(AdjustmentKind.Adjustment, nothing).Should().StartWith("Line 1: type the new quantity or the difference");
        await Task.CompletedTask;
    }

    [Test]
    public async Task Each_form_moves_stock_the_way_its_change_points()
    {
        var adjustment = new StockAdjustment { Id = 4, Kind = AdjustmentKind.Adjustment, Number = "ADJ-2026-0001" };
        var sheet = new CountSheet { Id = 5, Number = "CS-2026-0001" };
        var transfer = new StockTransfer { Id = 6, Number = "ST-2026-0001" };

        var outOfStock = StockControlRules.Posting(adjustment, Line(change: -3m));
        var intoStock = StockControlRules.Posting(adjustment, Line(change: 3m));
        var counted = StockControlRules.Postings(
            sheet,
            [
                new CountSheetLine { ItemId = 1, LocationId = 1, Sublocation = "A1", Snapshot = 30m, Counted = 24m },
                new CountSheetLine { ItemId = 2, LocationId = 1, Snapshot = 30m, Counted = 30m },
                new CountSheetLine { ItemId = 3, LocationId = 1, Snapshot = 30m },
            ],
            []);
        var moved = StockControlRules.Posting(transfer, new StockTransferLine
        {
            ItemId = 1, FromLocationId = 1, FromSublocation = "A1", ToLocationId = 2, ToSublocation = "C1", Quantity = 7m,
        });

        (outOfStock.Type, outOfStock.Quantity, outOfStock.From?.Sublocation, outOfStock.To).Should().Be((StockMovementType.Adjustment, 3m, "A1", null));
        (intoStock.Quantity, intoStock.From, intoStock.To?.LocationId).Should().Be((3m, null, 1));
        var countedShort = counted.Should().ContainSingle("one counted as expected, or not at all, moves nothing").Which;
        (countedShort.Type, countedShort.Quantity, countedShort.From?.Sublocation, countedShort.FormNumber, countedShort.Remarks)
            .Should().Be((StockMovementType.Count, 6m, "A1", "CS-2026-0001", null));
        (moved.From?.LocationId, moved.To?.LocationId, moved.To?.Sublocation, moved.Quantity).Should().Be((1, 2, "C1", 7m));
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_count_completed_again_moves_only_what_changed_since_it_last_posted()
    {
        var sheet = new CountSheet { Id = 5, Number = "CS-2026-0001" };
        IReadOnlyList<CountPosted> posted = [new(1, 1, "A1", -6m), new(2, 1, string.Empty, 4m), new(3, 1, string.Empty, 1m), new(4, 1, string.Empty, -2m)];
        IReadOnlyList<CountSheetLine> lines =
        [
            new() { ItemId = 1, LocationId = 1, Sublocation = "a1", Snapshot = 30m, Counted = 25m },
            new() { ItemId = 2, LocationId = 1, Snapshot = 10m, Counted = 14m },
            new() { ItemId = 3, LocationId = 1, Snapshot = 10m },
            new() { ItemId = 1, LocationId = 1, Sublocation = "B2", Snapshot = 5m, Counted = 3m },
        ];

        var again = StockControlRules.Postings(sheet, lines, posted);
        var cancelled = StockControlRules.Postings(sheet, [], posted);

        again.Select(p => (p.ItemId, In: p.To is not null, p.Quantity, IsCorrection: p.Remarks is not null)).Should().Equal(
            [(1, true, 1m, true), (3, false, 1m, true), (1, false, 2m, false), (4, true, 2m, true)],
            "one more found, the same as before, its count rubbed out, a new line, and one taken off");
        cancelled.Select(p => (p.ItemId, In: p.To is not null, p.Quantity)).Should().Equal((1, true, 6m), (2, false, 4m), (3, false, 1m), (4, true, 2m));
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_transfer_goes_somewhere_else()
    {
        var samePlace = new StockTransferLine { SortOrder = 2, ItemId = 1, FromLocationId = 1, FromSublocation = "A1", ToLocationId = 1, ToSublocation = " a1 ", Quantity = 1m };
        var otherShelf = new StockTransferLine { SortOrder = 1, ItemId = 1, FromLocationId = 1, FromSublocation = "A1", ToLocationId = 1, ToSublocation = "B2", Quantity = 1m };

        StockControlRules.Check(samePlace).Should().StartWith("Line 2: it goes to the place it is already at.");
        StockControlRules.Check(otherShelf).Should().BeNull();
        await Task.CompletedTask;
    }

    private static StockAdjustmentLine Line(decimal change, WastageReason? reason = null, int locationId = 1, string sublocation = "A1") => new()
    {
        SortOrder = 1, ItemId = 1, LocationId = locationId, Sublocation = sublocation, Change = change, WastageReason = reason,
    };

    [Test]
    public async Task A_count_by_the_pack_is_its_packs_and_what_s_loose()
    {
        StockControlRules.CountedOf(3m, 7.5m, 25m).Should().Be(82.5m);
        StockControlRules.CountedOf(3m, null, 25m).Should().Be(75m);
        StockControlRules.CountedOf(null, 7.5m, 25m).Should().Be(7.5m, "only an opened pack was left");
        StockControlRules.CountedOf(0m, null, 25m).Should().Be(0m, "none were there, which is a count");
        StockControlRules.CountedOf(null, null, 25m).Should().BeNull("a line left blank is not counted");
        await Task.CompletedTask;
    }

    [Test]
    public async Task An_item_is_counted_in_a_unit_it_has_and_else_in_its_standard_one()
    {
        var flour = new Item { Name = "Flour", StandardUnitId = 1, PurchasingUnitId = 2, PurchasingFactor = 25m, CountsIn = CountedIn.PurchasingUnit };
        ItemRules.CountingUnitOf(flour).Should().Be((2, 25m));

        flour.CountsIn = CountedIn.IssuingUnit;
        ItemRules.CountingUnitOf(flour).Should().BeNull("it has no issuing unit");
        ItemRules.Normalize(flour);
        flour.CountsIn.Should().Be(CountedIn.StandardUnit);

        (flour.CountsIn, flour.PurchasingUnitId) = (CountedIn.PurchasingUnit, 1);
        ItemRules.Normalize(flour);
        (flour.PurchasingUnitId, flour.CountsIn).Should().Be((null, CountedIn.StandardUnit), "its purchasing unit is its standard one");
        await Task.CompletedTask;
    }
}
