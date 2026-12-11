using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>What a wastage or adjustment line must have, and the movements Stock Control's forms make.</summary>
public class StockControlRulesTests
{
    [Test]
    public async Task Wastage_is_always_taken_out_and_needs_its_lot_and_reason()
    {
        var typedAsPositive = Line(lotId: 1, change: 2.123456m, reason: WastageReason.Spilled);
        var noLot = Line(lotId: null, change: -1m, reason: WastageReason.Spilled);
        var noReason = Line(lotId: 1, change: -1m, reason: null);

        StockControlRules.Check(AdjustmentKind.Wastage, typedAsPositive, tracksExpiry: true).Should().BeNull();
        typedAsPositive.Change.Should().Be(-2.1235m, "it's taken out, to 4 decimals");
        StockControlRules.Check(AdjustmentKind.Wastage, noLot, tracksExpiry: true).Should().Be("Line 1: pick the item and the lot, at its place.");
        StockControlRules.Check(AdjustmentKind.Wastage, noReason, tracksExpiry: true).Should().Be("Line 1: pick why it was wasted.");
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_new_lot_only_brings_stock_in_named_and_dated_when_the_item_expires()
    {
        var found = Line(lotId: null, change: 5m, lotNumber: " FOUND ", expiry: new DateOnly(2027, 1, 1));
        var takingOut = Line(lotId: null, change: -5m, lotNumber: "X");
        var unnamed = Line(lotId: null, change: 5m);
        var undated = Line(lotId: null, change: 5m, lotNumber: "X");
        var nothing = Line(lotId: 1, change: 0m);

        StockControlRules.Check(AdjustmentKind.Adjustment, found, tracksExpiry: true).Should().BeNull();
        found.LotNumber.Should().Be("FOUND");
        StockControlRules.Check(AdjustmentKind.Adjustment, takingOut, tracksExpiry: false).Should().StartWith("Line 1: a new lot only brings stock in.");
        StockControlRules.Check(AdjustmentKind.Adjustment, unnamed, tracksExpiry: false).Should().StartWith("Line 1: type the new lot's number");
        StockControlRules.Check(AdjustmentKind.Adjustment, undated, tracksExpiry: true).Should().Be("Line 1: the item tracks expiry, so type the new lot's expiry.");
        StockControlRules.Check(AdjustmentKind.Adjustment, undated, tracksExpiry: false).Should().BeNull();
        StockControlRules.Check(AdjustmentKind.Adjustment, nothing, tracksExpiry: false).Should().StartWith("Line 1: type the new quantity or the difference");
        await Task.CompletedTask;
    }

    [Test]
    public async Task Each_form_moves_stock_the_way_its_change_points()
    {
        var adjustment = new StockAdjustment { Id = 4, Kind = AdjustmentKind.Adjustment, Number = "ADJ-2026-0001" };
        var sheet = new CountSheet { Id = 5, Number = "CS-2026-0001" };
        var transfer = new StockTransfer { Id = 6, Number = "ST-2026-0001" };

        var outOfStock = StockControlRules.Posting(adjustment, Line(lotId: 1, change: -3m), 1);
        var intoStock = StockControlRules.Posting(adjustment, Line(lotId: null, change: 3m), 9);
        var countedShort = StockControlRules.Posting(sheet, new CountSheetLine { ItemId = 1, LotId = 1, LocationId = 1, Sublocation = "A1", Snapshot = 30m, Counted = 24m });
        var countedAsExpected = StockControlRules.Posting(sheet, new CountSheetLine { ItemId = 1, LotId = 1, LocationId = 1, Snapshot = 30m, Counted = 30m });
        var notCounted = StockControlRules.Posting(sheet, new CountSheetLine { ItemId = 1, LotId = 1, LocationId = 1, Snapshot = 30m });
        var moved = StockControlRules.Posting(transfer, new StockTransferLine
        {
            ItemId = 1, LotId = 1, FromLocationId = 1, FromSublocation = "A1", ToLocationId = 2, ToSublocation = "C1", Quantity = 7m,
        });

        (outOfStock.Type, outOfStock.Quantity, outOfStock.From?.Sublocation, outOfStock.To).Should().Be((StockMovementType.Adjustment, 3m, "A1", null));
        (intoStock.LotId, intoStock.From, intoStock.To?.LocationId).Should().Be((9, null, 1));
        (countedShort?.Type, countedShort?.Quantity, countedShort?.From?.Sublocation, countedShort?.FormNumber).Should().Be((StockMovementType.Count, 6m, "A1", "CS-2026-0001"));
        countedAsExpected.Should().BeNull();
        notCounted.Should().BeNull();
        (moved.From?.LocationId, moved.To?.LocationId, moved.To?.Sublocation, moved.Quantity).Should().Be((1, 2, "C1", 7m));
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_transfer_goes_somewhere_else()
    {
        var samePlace = new StockTransferLine { SortOrder = 2, ItemId = 1, LotId = 1, FromLocationId = 1, FromSublocation = "A1", ToLocationId = 1, ToSublocation = " a1 ", Quantity = 1m };
        var otherShelf = new StockTransferLine { SortOrder = 1, ItemId = 1, LotId = 1, FromLocationId = 1, FromSublocation = "A1", ToLocationId = 1, ToSublocation = "B2", Quantity = 1m };

        StockControlRules.Check(samePlace).Should().StartWith("Line 2: it goes to the place it's already at.");
        StockControlRules.Check(otherShelf).Should().BeNull();
        await Task.CompletedTask;
    }

    private static StockAdjustmentLine Line(int? lotId, decimal change, WastageReason? reason = null, string lotNumber = "", DateOnly? expiry = null) => new()
    {
        SortOrder = 1, ItemId = 1, LotId = lotId, LocationId = 1, Sublocation = "A1", Change = change, WastageReason = reason, LotNumber = lotNumber, ExpiryDate = expiry,
    };
}
