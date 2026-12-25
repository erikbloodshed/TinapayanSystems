using System.Text;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.Blazor.Grids;
using Tinapayan.Shared.Components.Controls;
using TinapayanMMS.Components.Printing;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Reports;
using ReportsPage = TinapayanMMS.Components.Pages.Reports.Reports;

namespace TinapayanMMS.Components.Tests.Pages.Reports;

/// <summary>Purchase Order Status's table, which draws only the rows in view: what's saved and printed of it is still every row.</summary>
public class OrderStatusTableTests
{
    private const int Rows = 300;

    [Test]
    public async Task A_table_that_draws_the_rows_in_view_exports_and_prints_every_row()
    {
        await using var context = AppServices.NewContext();
        context.Services.AddSingleton(StandInServer.Of<IReportQueries>((object)Enumerable.Range(1, Rows).Select(Row).ToArray()));
        context.RenderingAsTheWebView();
        var page = context.Render<ReportsPage>(parameters => parameters.Add(p => p.Name, "purchase-order-status"));
        await page.WaitForAssertionAsync(() => page.FindComponent<SfGrid<OrderStatusRow>>().Instance.TotalItemCount.Should().Be(Rows));
        var grid = page.FindComponent<SfGrid<OrderStatusRow>>().Instance;

        var drawn = await grid.GetCurrentViewRecordsAsync();
        var csv = await page.InvokeAsync(() => GridExports.CsvAsync(grid, new ExcelExportProperties()));
        var workbook = await page.InvokeAsync(() => GridExports.WorkbookAsync(grid, new ExcelExportProperties()));
        var printout = await page.InvokeAsync(() => GridPrints.PrintoutAsync(grid, "Purchase Order Status", [], new DateTime(2026, 12, 26)));

        drawn.Count.Should().BeLessThan(Rows, "only the rows in view are drawn");
        Encoding.UTF8.GetString(csv).Split('\n').Count(line => line.Contains("PO-", StringComparison.Ordinal)).Should().Be(Rows);
        (await OrdersInAsync(workbook)).Should().Be(Rows);
        printout.Tables.Single().Rows.Select(row => row[0]).Should().Equal(Enumerable.Range(1, Rows).Select(i => $"PO-{i:000}"));
    }

    private static async Task<int> OrdersInAsync(byte[] workbook)
    {
        await using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(workbook));
        using var strings = new StreamReader(await zip.GetEntry("xl/sharedStrings.xml")!.OpenAsync());
        return (await strings.ReadToEndAsync()).Split("PO-").Length - 1;
    }

    private static OrderStatusRow Row(int i) => new(
        i, $"PO-{i:000}", "Mills Co", new(2026, 12, 1), null, PurchaseOrderStatus.Placed, 1, "Flour", 5m, 0m, 0m, 5m, "kg", "Open");
}
