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
    public async Task Stock_on_hand_follows_each_item_to_its_place_whatever_its_case_and_drops_what_is_gone()
    {
        ReportMovement[] movements =
        [
            Move(Day1, StockMovementType.Receipt, item: 1, from: null, to: "Warehouse/A1", 75m),
            Move(Day1.AddHours(1), StockMovementType.Transfer, item: 1, from: "Warehouse/a1", to: "Chiller/B2", 10m),
            Move(Day1.AddHours(2), StockMovementType.Receipt, item: 2, from: null, to: "Warehouse/A1", 5m),
            Move(Day1.AddHours(3), StockMovementType.Release, item: 2, from: "Warehouse/A1", to: null, 5m, department: "Production"),
        ];

        ReportRules.OnHand(movements).Select(b => (b.ItemId, b.Place, b.Quantity)).Should().Equal((1, "Chiller/B2", 10m), (1, "Warehouse/A1", 65m));
        await Task.CompletedTask;
    }

    [Test]
    public async Task A_stock_card_opens_with_the_balance_before_its_first_day_and_a_transfer_leaves_it_as_it_was()
    {
        ReportMovement[] movements =
        [
            Move(Day1, StockMovementType.Receipt, item: 1, from: null, to: "Warehouse/A1", 75m),
            Move(Day1.AddDays(1), StockMovementType.Release, item: 1, from: "Warehouse/A1", to: null, 30m, department: "Production"),
            Move(Day1.AddDays(1).AddHours(1), StockMovementType.Transfer, item: 1, from: "Warehouse/A1", to: "Chiller/B2", 10m),
            Move(Day1.AddDays(2), StockMovementType.StoresReturn, item: 1, from: null, to: "Warehouse/A1", 2m, department: "production"),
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
    public async Task A_corrected_transfer_or_return_counts_against_what_it_corrects()
    {
        ReportMovement[] movements =
        [
            Move(Day1, StockMovementType.Release, item: 1, from: "Warehouse/A1", to: null, 30m, department: "Production"),
            Move(Day1.AddHours(1), StockMovementType.Release, item: 1, from: null, to: "Warehouse/A1", 5m, department: "Production"),
            Move(Day1.AddHours(2), StockMovementType.StoresReturn, item: 1, from: null, to: "Warehouse/A1", 4m, department: "Production"),
            Move(Day1.AddHours(3), StockMovementType.StoresReturn, item: 1, from: "Warehouse/A1", to: null, 1m, department: "Production"),
        ];

        ReportRules.Consumption(movements).Single().Should().Match<DepartmentUse>(u => u.Released == 25m && u.Returned == 3m && u.Consumed == 22m);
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
        ReportRules.Words(StockMovementType.StoresReturn).Should().Be("Return to storage");
        ReportRules.Words(StockMovementType.Release).Should().Be("Issue");
        ReportRules.Words(PurchaseOrderStatus.ClosedShort).Should().Be("Completed");
        (ReportRules.Words(PurchaseOrderStatus.PartlyReceived), ReportRules.Words(PurchaseOrderStatus.PartlyReceived, allIn: true))
            .Should().Be(("Partly received", "All received"), "everything came, but it is not completed yet");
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

    private static ReportMovement Move(DateTime at, StockMovementType type, int item, string? from, string? to, decimal quantity, string? department = null) =>
        new(at, type, item, from, to, quantity, "X-1", department);

    public static IEnumerable<Func<(decimal Quantity, decimal Factor, string Shown)>> Counted() =>
    [
        () => (1250.5m, 25m, "50 sk + 0.5 kg"),
        () => (50_000m, 25m, "2,000 sk"),
        () => (7.5m, 25m, "7.5 kg"),
        () => (0m, 25m, "0 sk"),
        () => (-82.5m, 25m, "-3 sk - 7.5 kg"),
        () => (-7.5m, 25m, "-7.5 kg"),
        () => (11m, 3m, "3 sk + 2 kg"),
        () => (1m, 0.25m, "4 sk"),

        // Stock is kept to 4 decimals: 5 sacks that came at once, 3 one by one, and 10 of a third.
        () => (83.3333m, 16.666667m, "5 sk"),
        () => (50.0001m, 16.666667m, "3 sk"),
        () => (3.3333m, 0.333333m, "10 sk"),
        () => (-83.3333m, 16.666667m, "-5 sk"),
        () => (84.3333m, 16.666667m, "5 sk + 1 kg"),
        () => (124.9999m, 25m, "4 sk + 24.9999 kg"),
    ];

    [Test]
    [MethodDataSource(nameof(Counted))]
    public async Task Stock_is_said_as_the_shelf_is_counted(decimal quantity, decimal factor, string shown)
    {
        ReportRules.InCountingUnit(quantity, "sk", factor, "kg").Should().Be(shown);
        ReportRules.InCountingUnit(quantity, null, null, "kg").Should().BeEmpty("it is counted in its standard unit, which Quantity is in");
        await Task.CompletedTask;
    }
}
