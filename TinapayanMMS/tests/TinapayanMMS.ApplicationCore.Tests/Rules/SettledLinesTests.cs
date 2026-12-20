using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>SettledLines: a line settled by its form's button posts only what differs from what it last moved (docs/adr/0050).</summary>
public class SettledLinesTests
{
    private const int Flour = 1;
    private const int Sugar = 2;
    private const int Warehouse = 1;
    private const int Chiller = 2;

    [Test]
    public void A_new_line_moves_all_of_it_forward()
    {
        var line = Line(Flour, 10m, Warehouse, "A1");

        SettledLines.Waits(line).Should().BeTrue();
        Moves(line).Should().Equal((Flour, 10m, Warehouse, "A1", true));
    }

    [Test]
    public void A_settled_line_that_says_the_same_moves_nothing()
    {
        var line = Settled(Line(Flour, 10m, Warehouse, "A1"));

        SettledLines.Waits(line).Should().BeFalse();
        Moves(line).Should().BeEmpty();
    }

    [Test]
    public void A_line_raised_or_lowered_moves_only_the_difference()
    {
        var raised = Settled(Line(Flour, 10m, Warehouse, "A1"));
        raised.StandardQuantity = 12.5m;
        var lowered = Settled(Line(Sugar, 10m, Warehouse, "A1"));
        lowered.StandardQuantity = 4m;

        Moves(raised, lowered).Should().Equal((Flour, 2.5m, Warehouse, "A1", true), (Sugar, 6m, Warehouse, "A1", false));
    }

    [Test]
    public void A_line_moved_to_another_place_or_item_reverses_the_old_and_moves_the_new()
    {
        var moved = Settled(Line(Flour, 10m, Warehouse, "A1"));
        (moved.LocationId, moved.Sublocation) = (Chiller, "C1");
        var swapped = Settled(Line(Flour, 5m, Warehouse, "A1"));
        swapped.ItemId = Sugar;

        Moves(moved, swapped).Should().Equal(
            (Flour, 10m, Warehouse, "A1", false), (Flour, 10m, Chiller, "C1", true),
            (Flour, 5m, Warehouse, "A1", false), (Sugar, 5m, Warehouse, "A1", true));
    }

    [Test]
    public void A_shelf_in_another_case_is_the_same_place()
    {
        var line = Settled(Line(Flour, 10m, Warehouse, "a1"));
        line.Sublocation = "A1";

        SettledLines.Waits(line).Should().BeFalse("stock is kept by shelf whatever its case");
        Moves(line).Should().BeEmpty();
    }

    [Test]
    public void A_removed_line_takes_back_what_it_moved_and_a_never_settled_one_waits_for_nothing()
    {
        var removed = Settled(Line(Flour, 10m, Warehouse, "A1"));
        removed.Removed = true;
        var draft = Line(Sugar, 3m, Warehouse, "A1");
        draft.Removed = true;

        SettledLines.Waits(draft).Should().BeFalse();
        Moves(removed, draft).Should().Equal((Flour, 10m, Warehouse, "A1", false));
    }

    [Test]
    public void A_non_stocked_item_moves_nothing_either_way()
    {
        var line = Line(Flour, 10m, Warehouse, string.Empty);
        line.BringsStock = false;
        var settled = Settled(Line(Flour, 10m, Warehouse, string.Empty));
        settled.BringsStock = false;
        settled.SettledBringsStock = false;
        settled.StandardQuantity = 4m;

        SettledLines.Waits(line).Should().BeTrue();
        Moves(line, settled).Should().BeEmpty();
    }

    [Test]
    public void Settling_a_line_remembers_what_it_says()
    {
        var line = Line(Flour, 10m, Chiller, "C1");

        SettledLines.WasSettled(line).Should().BeFalse();
        SettledLines.Settle(line);

        (line.SettledItemId, line.SettledStandardQuantity, line.SettledLocationId, line.SettledSublocation, line.SettledBringsStock)
            .Should().Be((Flour, 10m, Chiller, "C1", true));
        SettledLines.WasSettled(line).Should().BeTrue();
        SettledLines.Waits(line).Should().BeFalse();
    }

    private static IssuedLine Line(int itemId, decimal quantity, int locationId, string sublocation) =>
        new() { ItemId = itemId, StandardQuantity = quantity, LocationId = locationId, Sublocation = sublocation };

    private static IssuedLine Settled(IssuedLine line)
    {
        SettledLines.Settle(line);
        return line;
    }

    private static List<(int Item, decimal Quantity, int Location, string Sublocation, bool Forward)> Moves(params IssuedLine[] lines) =>
        [.. SettledLines.Plan(lines).Select(m => (m.ItemId, m.Quantity, m.Place.LocationId, m.Place.Sublocation, m.Forward))];
}
