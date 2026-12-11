using AwesomeAssertions;
using Syncfusion.XlsIO;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.Components.Pages.Plan;
using TinapayanBMS.Presentation.Plan;

namespace TinapayanBMS.Components.Tests.Printing;

/// <summary>
/// The Plan view's Excel workbook read back with XlsIO: what to make, the mixing sheet with each mix's ingredients grouped
/// under it to fold away, and the purchase requisition, as the WPF app's export wrote them.
/// </summary>
public class PlanWorkbookTests
{
    [Test]
    public void The_plan_its_mixing_sheet_with_the_ingredients_under_each_mix_and_the_requisition_are_a_sheet_each()
    {
        var line = new PlanLineRow(101, "Plain Roll", 30m, 1, () => { });
        SheetRow[] mixes =
        [
            new("Sweet Dough", "Plain Roll 30 pcs", 1m, 1000m, "10 pcs", [new("Flour", 600m, 600m), new("Water", 400m, 400m)]),
            new("Ube Filling", "Ube Roll 10 pcs", 0.5m, 200m, string.Empty, [new("Ube", 200m, 100m)]),
        ];
        RequisitionRow[] requisition = [new(1, "Flour", "Ingredient", 600m, "g", 1m, "sack", 30m, 1250m)];

        using var engine = new ExcelEngine();
        using var stream = new MemoryStream(PlanWorkbook.Plan([line], mixes, requisition));
        var workbook = engine.Excel.Workbooks.Open(stream);

        // Its own sheets first: unlicensed, as in a test, XlsIO adds an evaluation sheet after them.
        workbook.Worksheets.Select(s => s.Name).Take(3).Should().Equal("Plan", "Mixing Sheet", "Purchase Requisition");
        workbook.Worksheets[0].Range["A2"].Text.Should().Be("Plain Roll");
        workbook.Worksheets[0].Range["B2"].Number.Should().Be(30);
        var sheet = workbook.Worksheets[1];
        Enumerable.Range(2, 5).Select(row => sheet.Range[row, 1].Text.Trim()).Should().Equal("Sweet Dough", "Flour", "Water", "Ube Filling", "Ube");
        sheet.Range["D3"].Number.Should().Be(600, "an ingredient's grams a batch");
        Enumerable.Range(2, 5).Select(row => sheet.Range[row, 1].RowGroupLevel).Should().Equal(0, 1, 1, 0, 1);
        workbook.Worksheets[2].Range["A2"].Text.Should().Be("Flour");
    }
}
