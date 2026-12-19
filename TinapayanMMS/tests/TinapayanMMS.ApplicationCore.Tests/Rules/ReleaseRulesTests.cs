using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>ReleaseRules.ProposePlaces: where it's issued from first, then elsewhere, flagged (docs/adr/0049).</summary>
public class ReleaseRulesTests
{
    private const int Warehouse = 1;
    private const int Chiller = 2;

    [Test]
    public void A_release_takes_from_where_its_issued_from_first_the_most_there_first_then_elsewhere_flagged()
    {
        StockAtPlace[] places =
        [
            Place(Warehouse, "B2", 20m),
            Place(Chiller, "C1", 50m),
            Place(Warehouse, "B3", 30m),
        ];

        var picks = ReleaseRules.ProposePlaces(places, Warehouse, string.Empty, 60m);

        picks.Select(p => (p.Place.Place, p.Quantity, p.IsElsewhere))
            .Should().Equal(("Warehouse/B3", 30m, false), ("Warehouse/B2", 20m, false), ("Chiller/C1", 10m, true));
    }

    [Test]
    public void The_items_own_shelf_goes_first_where_its_issued_from_whatever_its_case()
    {
        StockAtPlace[] places =
        [
            Place(Warehouse, "B9", 40m),
            Place(Warehouse, "A1", 10m),
        ];

        var picks = ReleaseRules.ProposePlaces(places, Warehouse, "a1", 25m);

        picks.Select(p => (p.Place.Sublocation, p.Quantity)).Should().Equal(("A1", 10m), ("B9", 15m));
    }

    [Test]
    public void A_shortage_leaves_the_rest_untaken_and_a_place_with_nothing_or_less_is_passed_over()
    {
        StockAtPlace[] places =
        [
            Place(Warehouse, "A1", 5m),
            Place(Warehouse, "A2", 0m),
            Place(Warehouse, "A3", -4m),
            Place(Chiller, string.Empty, 3m),
        ];

        var picks = ReleaseRules.ProposePlaces(places, Warehouse, "A1", 20m);

        picks.Select(p => (p.Place.Place, p.Quantity)).Should().Equal(("Warehouse/A1", 5m), ("Chiller", 3m));
        picks.Sum(p => p.Quantity).Should().Be(8m, "only 8 can be taken of the 20 needed");
    }

    private static StockAtPlace Place(int location, string sublocation, decimal quantity) =>
        new(7, location, location == Warehouse ? "Warehouse" : "Chiller", sublocation, quantity);
}
