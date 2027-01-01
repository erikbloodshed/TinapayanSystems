using System.Globalization;
using System.Text;
using AngleSharp.Dom;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Workspace;
using Tinapayan.Shared.Testing.Components;
using TinapayanMMS.Components.Pages.Reports;
using TinapayanMMS.Components.Printing;
using TinapayanMMS.Components.Shared;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Reports;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Reports;
using ReportsPage = TinapayanMMS.Components.Pages.Reports.Reports;

namespace TinapayanMMS.Components.Tests.Pages.Reports;

/// <summary>
/// The reports' tables (ReportTable, a LineGrid only to read): what each shows, with empty rows under it; what opens from a
/// row; the order and the filters kept between visits; and what's saved and printed, every row its filters leave, drawn or not.
/// </summary>
public class ReportTablesTests
{
    private static readonly DateTime Now = new(2026, 12, 26);

    private static readonly StockOnHandRow[] OnHand =
    [
        new(1, "Flour", "Dry Goods", "Warehouse", 1250.5m, "kg", "50 sk + 0.5 kg"),
        new(2, "Eggs", "Dairy", "Cold Room, Shelf 2", 30m, "pc", ""),
        new(3, "Butter \"Gold\"", "Dairy", "Cold Room, Shelf 1", 4m, "kg", ""),
    ];

    private static OrderStatusRow Order(int i) => new(
        i, $"PO-{i:000}", "Mills Co", new(2026, 12, 1), null, PurchaseOrderStatus.Placed, 1, "Flour", 5m, 0m, 0m, 5m, "kg", "Open");

    private static BunitContext NewContext(params object[] answers)
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton(StandInServer.Of<IReportQueries>(answers));
        return context.RenderingAsTheWebView();
    }

    private static async Task<IRenderedComponent<ReportsPage>> ShowAsync(BunitContext context, string report, int rows)
    {
        var page = context.Render<ReportsPage>(parameters => parameters.Add(p => p.Name, report));
        await page.WaitForAssertionAsync(() => RowsOf(page).Should().HaveCount(rows));
        return page;
    }

    private static List<string[]> RowsOf(IRenderedComponent<ReportsPage> page) =>
        [.. page.FindAll(".report-lines tbody tr:not(.fill-row)").Select(row => row.Children.Select(cell => cell.TextContent.Trim()).ToArray())];

    private static string[] Items(IRenderedComponent<ReportsPage> page) => [.. RowsOf(page).Select(row => row[0])];

    private static string Shown(decimal value) => value.ToString("#,0.####", CultureInfo.CurrentCulture);

    private static string Shown(DateOnly day) => day.ToString(DateField.Format, CultureInfo.CurrentCulture);

    // Finds an element and sends it an event in one turn of the page's dispatcher: a redraw the screen has queued, which makes
    // its handlers anew, then can't come between the two.
    private static Task OnAsync(IRenderedComponent<ReportsPage> page, string selector, Func<IElement, Task> send, int index = 0) =>
        page.InvokeAsync(() => send(page.FindAll(selector)[index]));

    [Test]
    public async Task Stock_on_Hand_is_every_item_at_every_place()
    {
        await using var context = NewContext((object)OnHand);
        var page = await ShowAsync(context, "stock-on-hand", 3);

        Headings(page).Should().Equal("Item", "Category", "Place", "Quantity", "Unit", "In Counting Unit");
        RowsOf(page)[0].Should().Equal("Flour", "Dry Goods", "Warehouse", Shown(1250.5m), "kg", "50 sk + 0.5 kg");
        page.FindAll(".report-lines tr.fill-row").Should().ContainSingle("empty rows go on to the card's foot");
    }

    [Test]
    public async Task The_Stock_Card_is_the_movements_with_the_balance_after_each()
    {
        var at = new DateTime(2026, 12, 20, 15, 5, 0);
        await using var context = NewContext(
            new ReportItemChoice[] { new(1, "Flour", "kg", true) },
            new StockCardReport(10m, [new(at, StockMovementType.Receipt, "PO-001", 1000m, 0m, 1010m, null, "Warehouse", null, "Received")], 1010m, "kg"));
        context.Services.GetRequiredService<ReportsState>().CardItemId = 1;
        var page = await ShowAsync(context, "stock-card", 1);

        Headings(page).Should().Equal("When", "What", "Form", "In", "Out", "Balance", "From", "To", "Department");
        RowsOf(page)[0].Should().Equal(at.ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture), "Received", "PO-001", Shown(1000m), "0", Shown(1010m), "", "Warehouse", "");
    }

    [Test]
    public async Task Consumption_is_what_each_department_took_less_what_it_returned()
    {
        await using var context = NewContext((object)new ConsumptionRow[] { new("Bakery", 1, "Flour", 12m, 2m, 10m, "kg") });
        var page = await ShowAsync(context, "consumption", 1);

        Headings(page).Should().Equal("Department", "Item", "Transferred", "Returned", "Consumed", "Unit");
        RowsOf(page)[0].Should().Equal("Bakery", "Flour", "12", "2", "10", "kg");
    }

    [Test]
    public async Task Low_Stock_is_what_is_at_its_reorder_point()
    {
        await using var context = NewContext((object)new LowStockRow[] { new(1, "Flour", "Dry Goods", 5m, 0m, 80m, null, "kg", "Mills Co") });
        var page = await ShowAsync(context, "low-stock", 1);

        Headings(page).Should().Equal("Item", "Category", "On Hand", "On Order", "Reorder Point", "Reorder Qty", "Unit", "Supplier");
        RowsOf(page)[0].Should().Equal("Flour", "Dry Goods", "5", "0", "80", "", "kg", "Mills Co");
    }

    [Test]
    public async Task Purchase_Order_Status_is_each_orders_lines()
    {
        await using var context = NewContext((object)new[] { Order(1) with { ExpectedOn = new(2026, 12, 9) } });
        var page = await ShowAsync(context, "purchase-order-status", 1);

        Headings(page).Should().Equal("Order", "Supplier", "Date", "Expected", "Step", "Item", "Ordered", "Received", "Returned", "Outstanding", "Unit");
        RowsOf(page)[0].Should().Equal("PO-001", "Mills Co", Shown(new DateOnly(2026, 12, 1)), Shown(new DateOnly(2026, 12, 9)), "Open", "Flour", "5", "0", "0", "5", "kg");
    }

    private static string[] Headings(IRenderedComponent<ReportsPage> page) => [.. page.FindAll(".report-lines .sort-heading").Select(heading => heading.TextContent)];

    [Test]
    public async Task An_items_name_or_a_double_click_opens_it_and_on_an_orders_line_the_order()
    {
        await using var context = NewContext(OnHand, new[] { Order(7) });
        var workspace = context.Services.GetRequiredService<WorkspaceState>();

        var page = await ShowAsync(context, "stock-on-hand", 3);
        page.Find(".report-lines tbody a").GetAttribute("href").Should().Be("items/1");
        await OnAsync(page, ".report-lines tbody tr", row => row.DoubleClickAsync(new()), 1);
        workspace.Tabs.Should().Contain(tab => tab.Address == "items/2");

        page = await ShowAsync(context, "purchase-order-status", 1);
        page.Find(".report-lines tbody a").GetAttribute("href").Should().Be("purchase-orders/7");
        await OnAsync(page, ".report-lines tbody tr", row => row.DoubleClickAsync(new()));
        workspace.Tabs.Should().Contain(tab => tab.Address == "purchase-orders/7");
    }

    [Test]
    public async Task Someone_who_may_not_see_the_items_opens_none()
    {
        await using var context = NewContext((object)OnHand).SignedInAs(new SignedInUser(2, "clerk", "Clerk", false, [new(AccessArea.Reports, true, false)]));
        var page = await ShowAsync(context, "stock-on-hand", 3);
        var tabs = context.Services.GetRequiredService<WorkspaceState>().Tabs.Count;

        page.FindAll(".report-lines tbody a").Should().BeEmpty();
        await OnAsync(page, ".report-lines tbody tr", row => row.DoubleClickAsync(new()), 1);

        context.Services.GetRequiredService<WorkspaceState>().Tabs.Should().HaveCount(tabs);
    }

    [Test]
    public async Task The_order_and_the_filters_are_as_they_were_left()
    {
        await using var context = NewContext((object)OnHand);
        var page = await ShowAsync(context, "stock-on-hand", 3);
        await OnAsync(page, ".report-lines .sort-heading", quantity => quantity.ClickAsync(new()), 3);
        await OnAsync(page, "button[aria-label='Filter Category']", funnel => funnel.ClickAsync(new()));
        await OnAsync(page, ".line-filter input[type=checkbox]", dairy => dairy.ChangeAsync(new() { Value = true }), 1);
        Items(page).Should().Equal(["Butter \"Gold\"", "Eggs"], "the dairy, the least first");

        var again = await ShowAsync(context, "stock-on-hand", 2);

        Items(again).Should().Equal("Butter \"Gold\"", "Eggs");
        Items(await ShowAsync(context, "stock-on-hand", 2)).Should().Equal(Items(again));
    }

    [Test]
    public async Task CSV_and_print_are_the_table_as_shown()
    {
        await using var context = NewContext((object)OnHand);
        var page = await ShowAsync(context, "stock-on-hand", 3);
        await OnAsync(page, ".report-lines .sort-heading", item => item.ClickAsync(new()));

        Encoding.UTF8.GetString(await FileOfAsync(context, page, "CSV")).Should().Be(
            "\uFEFFItem,Category,Place,Quantity,Unit,In Counting Unit\n"
            + "\"Butter \"\"Gold\"\"\",Dairy,\"Cold Room, Shelf 1\",4,kg,\n"
            + "Eggs,Dairy,\"Cold Room, Shelf 2\",30,pc,\n"
            + $"Flour,Dry Goods,Warehouse,\"{Shown(1250.5m)}\",kg,50 sk + 0.5 kg\n");

        await OnAsync(page, ".report-buttons button", print => print.ClickAsync(new()), 2);
        var printout = context.Services.GetRequiredService<PrintPreviews>().Choices.Single().Printout;
        printout.Title.Should().Be("Stock on Hand");
        printout.Lines.Should().HaveCount(2).And.HaveElementAt(1, "3 rows");
        printout.Tables.Single().Columns.Where(c => c.IsNumber).Select(c => c.Header).Should().Equal("Quantity");
        printout.Tables.Single().Rows[2].Should().Equal("Flour", "Dry Goods", "Warehouse", Shown(1250.5m), "kg", "50 sk + 0.5 kg");
    }

    [Test]
    public async Task A_long_report_draws_the_rows_in_view_and_saves_and_prints_every_one()
    {
        const int Orders = 300;
        await using var context = NewContext((object)Enumerable.Range(1, Orders).Select(Order).ToArray());
        var page = context.Render<ReportsPage>(parameters => parameters.Add(p => p.Name, "purchase-order-status"));
        await page.WaitForAssertionAsync(() => RowsOf(page).Should().NotBeEmpty());

        RowsOf(page).Count.Should().BeLessThan(Orders, "only the rows in view are drawn");
        Encoding.UTF8.GetString(await FileOfAsync(context, page, "CSV")).Split('\n').Count(line => line.StartsWith("PO-", StringComparison.Ordinal)).Should().Be(Orders);
        (await OrdersInAsync(await FileOfAsync(context, page, "Excel"))).Should().Be(Orders);
        page.FindComponent<ReportTable<OrderStatusRow>>().Instance.Printout("Purchase Order Status", [], Now)
            .Tables.Single().Rows.Select(row => row[0]).Should().Equal(Enumerable.Range(1, Orders).Select(i => $"PO-{i:000}"));
    }

    // What the button of that name saves, where the Save dialog says.
    private static async Task<byte[]> FileOfAsync(BunitContext context, IRenderedComponent<ReportsPage> page, string button)
    {
        var file = Path.Combine(Path.GetTempPath(), $"tinapayanmms-report-{Guid.NewGuid():N}");
        ((FakeFileDialogs)context.Services.GetRequiredService<IFileDialogs>()).SaveAnswer = file;
        try
        {
            await page.InvokeAsync(() => page.FindAll(".report-buttons button").Single(b => b.TextContent.Trim() == button).ClickAsync(new()));
            await page.WaitForAssertionAsync(() => context.Services.GetRequiredService<ReportsState>().SuccessMessage.Should().Contain(Path.GetFileName(file)));
            return await File.ReadAllBytesAsync(file);
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static async Task<int> OrdersInAsync(byte[] workbook)
    {
        await using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(workbook));
        using var strings = new StreamReader(await zip.GetEntry("xl/sharedStrings.xml")!.OpenAsync());
        return (await strings.ReadToEndAsync()).Split("PO-").Length - 1;
    }
}
