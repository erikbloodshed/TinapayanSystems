using AwesomeAssertions;
using Syncfusion.XlsIO;
using TinapayanSMS.ApplicationCore.Reports;
using TinapayanSMS.Components.Pages.Reports;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.Components.Tests.Pages.Reports;

/// <summary>
/// The Production report's workbook: a product's row with the orders' total, what's made and what's still to make, its
/// orders under it, and a product purchased in with nothing to count.
/// </summary>
public class ProductionWorkbookTests
{
    private static readonly DateOnly Wednesday = new(2026, 12, 9);

    [Test]
    public void Each_product_has_its_totals_then_its_orders_under_it()
    {
        ProductionOrderRow[] pandesalOrders =
        [
            new(1, "SO-2026-0001", "Kainan sa Kanto", new TimeOnly(6, 0), Fulfillment.Delivery, false, 300m),
            new(2, "SO-2026-0002", "Lito's Carinderia", null, Fulfillment.Pickup, true, 200m),
        ];
        var report = new ProductionReport(Wednesday, Wednesday,
        [
            new ProductionDay(
                Wednesday,
                [new ProductionProductRow(Wednesday, 1, "PAN-001", "Pandesal", "pc", true, 500m, 300m, 7, pandesalOrders)],
                [new ProductionProductRow(Wednesday, 3, "DRK-001", "Calamansi Juice", "bottle", false, 24m, 0m, null, [pandesalOrders[0] with { Quantity = 24m }])]),
        ]);

        using var engine = new ExcelEngine();
        using var stream = new MemoryStream(ProductionWorkbook.Of(report));
        var sheet = engine.Excel.Workbooks.Open(stream).Worksheets["Production"];

        Row(sheet, 1).Should().Equal("Needed On", "Made In-House", "Code", "Product", "Unit", "Ordered", "Produced", "Remaining", "Order", "Customer", "Needed At", "Pickup or Delivery", "Quantity");
        Row(sheet, 2)[1..8].Should().Equal("Yes", "PAN-001", "Pandesal", "pc", "500", "300", "200");
        Row(sheet, 3)[8..].Should().Equal("SO-2026-0001", "Kainan sa Kanto", "6:00 AM", "Delivery", "300");
        Row(sheet, 4)[8..].Should().Equal("SO-2026-0002", "Lito's Carinderia", "Any time", "Pickup, handed over", "200");
        Row(sheet, 5)[1..8].Should().Equal("No", "DRK-001", "Calamansi Juice", "bottle", "24", "", "");
        sheet.Range["A2"].DateTime.Should().Be(Wednesday.ToDateTime(TimeOnly.MinValue));
    }

    private static string[] Row(IWorksheet sheet, int row) =>
        [.. Enumerable.Range(1, 13).Select(column => sheet.Range[row, column].DisplayText)];
}
