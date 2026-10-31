using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using AwesomeAssertions;
using TinapayanPreweigh.ApplicationCore.Planning;
using TinapayanPreweigh.UI.Printing;
using TinapayanPreweigh.UI.Tests.Fixtures;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Tests.Printing;

/// <summary>
/// The Plan screen's plan on paper, as TinapayanRMS's ProductPrintLayoutTests checked its Production Plan's printout: what
/// to make with its sales, the mixing sheet with each mix's ingredients, the purchase requisition with its totals, and the
/// notes; and a long plan running on to more pages.
/// </summary>
public class PlanPrintLayoutTests
{
    // An A4 page's printable area at 96 dpi, less 1 cm margins.
    private static readonly Size A4 = new(718, 1047);

    private static PlanPrintout Plan(int mixes = 1)
    {
        List<SheetRow> rows =
        [
            .. Enumerable.Range(1, mixes).Select(i => new SheetRow(
                i == 1 ? "Sweet Dough" : $"Dough {i}",
                "Ube Roll 40 pcs",
                2m,
                2000m,
                "10 pcs",
                [new SheetIngredientRow("Bread Flour", 1000m, 2000m)])),
        ];
        var sheet = PlanSheet.Empty with
        {
            Notes = ["Cheese Roll: its Filling has no weight per piece or yield yet, so it isn't planned."],
            Requisition = [new RequisitionRow(7, "Bread Flour", "Ingredient", 2000m, "g", 1m, "sack", 100m, 1250m)],
            TotalCost = 100m,
            TotalBuyCost = 1250m,
        };
        return new PlanPrintout(
            "Saturday",
            new DateOnly(2026, 11, 7),
            true,
            [new PlanPrintLine("Ube Roll", 40m, "40 pcs", 480m, 80m)],
            rows,
            sheet,
            new PlanMoney([new PlanSales(480m, 428.57m, 80m)], 480m, 80m, 18.75m, null),
            new DateTime(2026, 11, 6, 17, 0, 0));
    }

    [Fact]
    public void A_plan_prints_what_to_make_the_mixes_and_what_to_buy_with_its_totals() => StaThread.Run(() =>
    {
        var layout = new PlanPrintLayout(Plan(), A4);
        var texts = AllTexts(layout);

        layout.DocumentName.Should().Be("Production Plan — Saturday");
        texts.Should().ContainInConsecutiveOrder("To Make", "Product", "Units", "Pieces", "Sales", "Profit");
        texts.Should().ContainInConsecutiveOrder("Total", string.Empty, string.Empty, Money(480m), Money(80m));
        texts.Should().Contain(t => t.Contains("a profit margin of " + 18.75m.ToString("#,0.0", CultureInfo.CurrentCulture) + "%", StringComparison.Ordinal));
        texts.Should().ContainInConsecutiveOrder("Mixing Sheet", "Mix", "Batches", "Per Batch", "Weight (g)");
        texts.Should().Contain(t => t.StartsWith("Sweet Dough", StringComparison.Ordinal) && t.Contains("Ube Roll 40 pcs", StringComparison.Ordinal) && t.EndsWith("Spare 10 pcs", StringComparison.Ordinal));
        texts.Should().ContainInConsecutiveOrder("Purchase Requisition", "Raw Material", "Needed", "Buy", "Cost", "Buy Cost");
        texts.Should().ContainInConsecutiveOrder("Bread Flour", "2,000 g", "1 sack", Money(100m), Money(1250m));
        texts.Should().Contain("Cheese Roll: its Filling has no weight per piece or yield yet, so it isn't planned.");
        texts.Should().Contain(t => t.StartsWith("Each mix is made in half batches", StringComparison.Ordinal));
    });

    [Fact]
    public void A_long_mixing_sheet_runs_on_to_more_pages_under_its_heading_again() => StaThread.Run(() =>
    {
        var layout = new PlanPrintLayout(Plan(mixes: 60), A4);

        layout.PageCount.Should().BeGreaterThan(1);
        TextsOf(layout.BuildPage(2)).Should().Contain("Mixing Sheet");
    });

    private static string Money(decimal amount) => amount.ToString("#,0.00", CultureInfo.CurrentCulture);

    private static List<string> AllTexts(PlanPrintLayout layout) =>
        [.. Enumerable.Range(1, layout.PageCount).SelectMany(page => TextsOf(layout.BuildPage(page)))];

    /// <summary>Every text on a page in reading order, a text with runs read as all of them together.</summary>
    private static List<string> TextsOf(DependencyObject node)
    {
        List<string> texts = [];
        if (node is TextBlock block)
        {
            texts.Add(block.Inlines.Count > 0 ? string.Concat(block.Inlines.OfType<Run>().Select(r => r.Text)) : block.Text);
        }

        IEnumerable<DependencyObject> children = node switch
        {
            Panel panel => panel.Children.Cast<DependencyObject>(),
            Border { Child: { } child } => [child],
            Decorator { Child: { } child } => [child],
            ContentControl { Content: DependencyObject content } => [content],
            _ => Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(node)).Select(i => VisualTreeHelper.GetChild(node, i)),
        };
        foreach (var child in children)
        {
            texts.AddRange(TextsOf(child));
        }

        return texts;
    }
}
