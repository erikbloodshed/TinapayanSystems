using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>The reports' figures, folded from the movement log, and CSV as Excel writes it.</summary>
public class ReportRulesTests
{
    private static readonly DateTime Day1 = new(2026, 12, 1, 9, 0, 0);

    [Test]
    public async Task Stock_on_hand_follows_each_lot_to_its_place_and_drops_what_is_gone()
    {
        ReportMovement[] movements =
        [
            Move(Day1, StockMovementType.Receipt, lot: 1, from: null, to: "Warehouse/A1", 75m),
            Move(Day1.AddHours(1), StockMovementType.Transfer, lot: 1, from: "Warehouse/A1", to: "Chiller/B2", 10m),
            Move(Day1.AddHours(2), StockMovementType.Receipt, lot: 2, from: null, to: "Warehouse/A1", 5m, expiry: new DateOnly(2027, 1, 1)),
            Move(Day1.AddHours(3), StockMovementType.Release, lot: 2, from: "Warehouse/A1", to: null, 5m, department: "Production"),
        ];

        ReportRules.OnHand(movements).Select(b => (b.LotNumber, b.Place, b.Quantity)).Should().Equal(("L1", "Chiller/B2", 10m), ("L1", "Warehouse/A1", 65m));
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_stock_card_opens_with_the_balance_before_its_first_day_and_a_transfer_leaves_it_as_it_was()
    {
        ReportMovement[] movements =
        [
            Move(Day1, StockMovementType.Receipt, lot: 1, from: null, to: "Warehouse/A1", 75m),
            Move(Day1.AddDays(1), StockMovementType.Release, lot: 1, from: "Warehouse/A1", to: null, 30m, department: "Production"),
            Move(Day1.AddDays(1).AddHours(1), StockMovementType.Transfer, lot: 1, from: "Warehouse/A1", to: "Chiller/B2", 10m),
            Move(Day1.AddDays(2), StockMovementType.StoresReturn, lot: 1, from: null, to: "Warehouse/A1", 2m, department: "production"),
        ];

        var (opening, lines) = ReportRules.Card(movements, Day1.Date.AddDays(1));
        var (noneSince, none) = ReportRules.Card(movements, Day1.Date.AddDays(5));

        opening.Should().Be(75m);
        lines.Select(l => (l.In, l.Out, l.Balance)).Should().Equal((0m, 30m, 45m), (0m, 0m, 45m), (2m, 0m, 47m));
        (noneSince, none.Count).Should().Be((47m, 0));
        ReportRules.Consumption(movements).Single().Should().Match<DepartmentUse>(u => u.Department == "Production" && u.Released == 30m && u.Returned == 2m && u.Consumed == 28m);
        await Task.CompletedTask;
    }

    [Test]
    public async Task What_is_still_to_come_and_what_is_low()
    {
        ReportRules.StillToCome(PurchaseOrderStatus.PartlyReceived, 100m, 75m).Should().Be(25m);
        ReportRules.StillToCome(PurchaseOrderStatus.ClosedShort, 100m, 75m).Should().Be(0m);
        ReportRules.StillToCome(PurchaseOrderStatus.Placed, 100m, 120m).Should().Be(0m);
        ReportRules.IsLow(80m, 80m).Should().BeTrue();
        ReportRules.IsLow(80.0001m, 80m).Should().BeFalse();
        ReportRules.IsLow(0m, null).Should().BeFalse("an item with no reorder point is never low");
        ReportRules.InPurchasingUnits(35.5m, "sk", 25m).Should().Be("1.42 sk");
        ReportRules.InPurchasingUnits(35.5m, null, null).Should().BeEmpty();
        ReportRules.Words(StockMovementType.StoresReturn).Should().Be("Return to stores");
        ReportRules.Words(PurchaseOrderStatus.ClosedShort).Should().Be("Completed");
        (ReportRules.Words(PurchaseOrderStatus.PartlyReceived), ReportRules.Words(PurchaseOrderStatus.PartlyReceived, allIn: true))
            .Should().Be(("Partly received", "All received"), "everything came, but it isn't completed yet");
        await Task.CompletedTask;
    }

    [Test]
    public async Task CSV_quotes_what_needs_it_and_reads_it_back()
    {
        string[] fields = ["Flour, bread", "say \"hi\"", "two\nlines", "plain", ""];

        var line = CsvFormat.Line(fields);
        var rows = CsvFormat.Parse(line + "\r\n\r\nx,y\r\n");

        line.Should().Be("\"Flour, bread\",\"say \"\"hi\"\"\",\"two\nlines\",plain,");
        rows.Should().HaveCount(2, "a blank line is skipped");
        rows[0].Should().Equal(fields);
        rows[1].Should().Equal("x", "y");
        await Task.CompletedTask;
    }

    private static ReportMovement Move(
        DateTime at, StockMovementType type, int lot, string? from, string? to, decimal quantity, DateOnly? expiry = null, string? department = null) =>
        new(at, type, 1, lot, $"L{lot}", expiry, from, to, quantity, "X-1", department);
}
