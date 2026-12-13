using Tinapayan.Shared.Components.Controls;
using TinapayanSMS.ApplicationCore.Reports;
using TinapayanSMS.Presentation.Reports;
using TinapayanSMS.Presentation.Shared;

namespace TinapayanSMS.Components.Pages.Reports;

/// <summary>
/// The Production report as a workbook, one sheet: each day's products, the ones made here first, a row each with the
/// orders' total, what's made and what's still to make, and its orders under it (grouped, to fold away). Every row carries
/// its day and product, so the sheet filters and pivots as it is.
/// </summary>
public static class ProductionWorkbook
{
    public static byte[] Of(ProductionReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var rows = new List<object?[]>();
        var orderRows = new HashSet<int>();
        foreach (var product in report.Days.SelectMany(d => d.Made.Concat(d.NotMade)))
        {
            var day = product.Day.ToDateTime(TimeOnly.MinValue);
            var madeHere = product.IsMadeHere ? "Yes" : "No";
            rows.Add(
            [
                day, madeHere, new ExcelCell(product.Code, Bold: true), new ExcelCell(product.Product, Bold: true), product.Unit,
                ExcelWorkbook.Quantity(product.Ordered, bold: true),
                product.IsMadeHere ? ExcelWorkbook.Quantity(product.Produced) : null,
                product.IsMadeHere ? ExcelWorkbook.Quantity(product.StillToMake) : null,
                null, null, null, null, null,
            ]);
            foreach (var order in product.Orders)
            {
                orderRows.Add(rows.Count);
                rows.Add(
                [
                    day, madeHere, product.Code, product.Product, product.Unit, null, null, null,
                    order.OrderNumber, order.Customer, ReportsState.NeededAtText(order.NeededAt),
                    ReportsState.FulfillmentText(order.Fulfillment) + (order.IsHandedOver ? ", handed over" : string.Empty),
                    ExcelWorkbook.Quantity(order.Quantity),
                ]);
            }
        }

        return ExcelWorkbook.Build(DateText.ExcelFormat, new ExcelSheet(
            "Production",
            ["Needed On", "Made Here", "Code", "Product", "Unit", "Ordered", "Produced", "Still to Make", "Order", "Customer", "Needed At", "Pickup or Delivery", "Quantity"],
            [.. Enumerable.Repeat<string?>(null, 13)],
            rows)
        {
            DetailRows = orderRows,
        });
    }
}
