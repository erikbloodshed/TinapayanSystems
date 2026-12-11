using AwesomeAssertions;
using TinapayanBMS.Components.Printing;
using TinapayanBMS.Components.Tests.Fixtures;
using TinapayanBMS.Presentation.Batches;

namespace TinapayanBMS.Components.Tests.Printing;

/// <summary>The Batches screen's kit sheet on paper: a table for each kit with a Weighed column, a share's naming the kits.</summary>
public class KitSheetPrintoutTests
{
    [Test]
    public async Task A_kit_sheet_has_a_table_for_each_kit_and_a_shares_names_its_lines_kits()
    {
        await using var context = AppServices.NewContext();
        var sheet = new KitSheet(
            "Sweet Dough + Ube Flavour",
            "Dough · 2 batches · 2,100 g",
            [
                new KitSheetTable("Main Kit · 1,200 g", [new KitSheetLine("Flour", 1200m)]),
                new KitSheetTable("Ube Roll: per 1,000 g of Sweet Dough taken", [new KitSheetLine("Ube Flavour", 50m, "Wet")], ShowsKit: true),
            ],
            ["Ube Bun no longer uses Sweet Dough."],
            new DateTime(2026, 12, 7, 6, 0, 0));

        var printed = context.Render<KitSheetPrintout>(parameters => parameters.Add(p => p.Sheet, sheet));

        printed.Find("h1").TextContent.Should().Be("Kit Sheet: Sweet Dough + Ube Flavour");
        printed.Find(".print-muted").TextContent.Should().Be("Dough · 2 batches · 2,100 g · Printed Mon 7 Dec 2026, 6:00 AM");
        printed.Find(".print-small").TextContent.Should().Be("Ube Bun no longer uses Sweet Dough.");
        printed.FindAll("h2").Select(h => h.TextContent).Should().Equal("Main Kit · 1,200 g", "Ube Roll: per 1,000 g of Sweet Dough taken");
        var tables = printed.FindAll("table");
        tables[0].QuerySelectorAll("th").Select(th => th.TextContent).Should().Equal("Ingredient", "Grams", "Weighed");
        tables[0].QuerySelectorAll("tbody td").Select(td => td.TextContent).Should().Equal("Flour", "1,200", "");
        tables[1].QuerySelectorAll("th").Select(th => th.TextContent).Should().Equal("Ingredient", "Grams", "Kit", "Weighed");
        tables[1].QuerySelectorAll("tbody td").Select(td => td.TextContent).Should().Equal("Ube Flavour", "50", "Wet", "");
    }
}
