using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>ReleaseRules.ProposeLots: earliest expiry first where it's issued from, then elsewhere, never a lot out of date (docs/adr/0023).</summary>
public class ReleaseRulesTests
{
    private const int Warehouse = 1;
    private const int Chiller = 2;
    private static readonly DateOnly Needed = new(2026, 12, 10);

    [Test]
    public void A_release_takes_the_earliest_expiry_first_where_its_issued_from_then_elsewhere_flagged()
    {
        LotAtPlace[] lots =
        [
            Lot(1, "L1", new(2027, 3, 1), Warehouse, "A1", 30m),
            Lot(2, "L2", new(2027, 2, 1), Warehouse, "B2", 20m),
            Lot(3, "L3", new(2027, 1, 15), Chiller, "C1", 50m),
        ];

        var picks = ReleaseRules.ProposeLots(lots, Warehouse, "A1", Needed, 60m);

        picks.Select(p => (p.Lot.LotNumber, p.Quantity, p.IsElsewhere)).Should().Equal(("L2", 20m, false), ("L1", 30m, false), ("L3", 10m, true));
    }

    [Test]
    public void A_lot_out_of_date_on_the_day_its_needed_is_left_and_a_shortage_leaves_the_rest_untaken()
    {
        LotAtPlace[] lots =
        [
            Lot(1, "OLD", new(2026, 12, 9), Warehouse, "A1", 40m),
            Lot(2, "TODAY", Needed, Warehouse, "A1", 5m),
            Lot(3, "NONE", null, Warehouse, "A1", 3m),
        ];

        var picks = ReleaseRules.ProposeLots(lots, Warehouse, "A1", Needed, 20m);

        picks.Select(p => (p.Lot.LotNumber, p.Quantity)).Should().Equal(("TODAY", 5m), ("NONE", 3m));
        picks.Sum(p => p.Quantity).Should().Be(8m, "only 8 can be taken of the 20 needed");
    }

    [Test]
    public void Between_lots_of_one_expiry_the_earliest_received_goes_first_then_the_items_own_shelf()
    {
        LotAtPlace[] lots =
        [
            Lot(1, "LATER", new(2027, 1, 1), Warehouse, "A1", 10m, received: new(2026, 12, 5)),
            Lot(2, "SHELF", new(2027, 1, 1), Warehouse, "A1", 10m, received: new(2026, 12, 1)),
            Lot(3, "OTHER", new(2027, 1, 1), Warehouse, "B9", 10m, received: new(2026, 12, 1)),
        ];

        var picks = ReleaseRules.ProposeLots(lots, Warehouse, "a1", Needed, 25m);

        picks.Select(p => (p.Lot.LotNumber, p.Quantity)).Should().Equal(("SHELF", 10m), ("OTHER", 10m), ("LATER", 5m));
    }

    private static LotAtPlace Lot(int id, string number, DateOnly? expiry, int location, string sublocation, decimal quantity, DateOnly? received = null) =>
        new(7, id, number, expiry, received ?? new DateOnly(2026, 12, 1), location, location == Warehouse ? "Warehouse" : "Chiller", sublocation, quantity);
}
