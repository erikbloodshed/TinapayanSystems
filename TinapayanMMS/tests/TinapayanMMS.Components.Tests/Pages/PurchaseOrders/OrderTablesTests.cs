using System.Globalization;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.Blazor.Navigations;
using Syncfusion.XlsIO;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Testing.Components;
using TinapayanMMS.Components.Pages.PurchaseOrders;
using TinapayanMMS.Components.Pages.Returns;
using TinapayanMMS.Components.Shared;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.StockReturns;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Components.Tests.Pages.PurchaseOrders;

/// <summary>
/// A purchase order's Purchase and Receive tables and a return's lines, each from its list of columns: boxes while it takes
/// typing, and while it doesn't, text to read, sorted by a click on a heading; Excel, among the form's buttons, for the one showing.
/// </summary>
public class OrderTablesTests
{
    private static readonly SignedInUser Viewer = new(2, "viewer", "Viewer (test)", false, []);
    private static readonly UnitOfMeasureDetail Sack = new(1, "sack", "sk");
    private static readonly LocationDetail Warehouse = new(1, "Warehouse", true, []);

    private static ReceivingItemChoice Item(int id, string name, bool isStocked = true) => new(id, name, true, null, "", 1, null, null, null, null, isStocked);

    private static PurchaseOrderLineRow Line(int id, string name, decimal quantity, decimal price, decimal? discount = null, bool percent = false) =>
        new() { LineId = id, Item = Item(id, name), Unit = Sack, Quantity = quantity, UnitPrice = price, Discount = discount, IsDiscountPercent = percent };

    private static async Task<PurchaseOrderForm> NewOrderAsync(BunitContext context, params PurchaseOrderLineRow[] lines)
    {
        var orders = context.Services.GetRequiredService<PurchaseOrdersState>();
        await orders.List.NewFormCommand.ExecuteAsync();
        var form = orders.Form!;
        foreach (var line in lines)
        {
            form.Lines.Add(line);
        }

        return form;
    }

    /// <summary>The Purchase tab's content, drawn by itself: Syncfusion's tabs draw theirs only once their script has run in a page.</summary>
    private static IRenderedComponent<Microsoft.AspNetCore.Components.IComponent> PurchaseTabOf(BunitContext context, PurchaseOrderForm form) =>
        context.Render(context.Render<PurchaseOrderFormView>(p => p.Add(v => v.Form, form)).FindComponents<TabItem>()[0].Instance.ContentTemplate);

    private static string[] Column(IRenderedComponent<Microsoft.AspNetCore.Components.IComponent> view, string table, int at) =>
        [.. view.FindAll($"{table} tbody tr:not(.add-row, .fill-row)").Select(row => row.Children[at].TextContent.Trim())];

    private static string Shown(decimal value, string format) => value.ToString(format, CultureInfo.CurrentCulture);

    [Test]
    public async Task An_orders_lines_are_boxes_to_someone_who_may_edit_it_and_sorted_text_to_someone_who_may_not()
    {
        PurchaseOrderLineRow[] Lines() => [Line(1, "Yeast", 12m, 9m, 3m, percent: true), Line(2, "Flour", 2m, 1250.5m, 3m), Line(3, "Salt", 100m, 0.0528m)];

        await using (var context = AppServices.NewContext().RenderingAsTheWebView())
        {
            var form = await NewOrderAsync(context, Lines());
            var typed = PurchaseTabOf(context, form);
            typed.FindAll(".order-lines .sort-heading").Should().BeEmpty("its lines are saved in their order");
            typed.FindAll(".order-lines tbody tr")[0].QuerySelectorAll("input").Length.Should().BeGreaterThanOrEqualTo(3);
            typed.FindAll(".order-lines tr.add-row").Should().ContainSingle();
            typed.FindAll(".order-lines tr.fill-row").Should().ContainSingle("empty rows go on to the tab's foot");
            typed.FindAll(".remove-line").Should().NotBeEmpty();
        }

        await using (var context = AppServices.NewContext().RenderingAsTheWebView())
        {
            var form = await NewOrderAsync(context, Lines());
            context.SignedInAs(Viewer);
            var read = PurchaseTabOf(context, form);
            read.FindAll(".order-lines input").Should().BeEmpty();
            read.FindAll(".remove-line").Should().BeEmpty();
            Column(read, ".order-lines", 5).Should().Equal($"{3} %", Shown(3m, "0.00"), "");
            Column(read, ".order-lines", 4).Should().Equal(Shown(9m, "0.00"), Shown(1250.5m, "#,0.00"), Shown(0.0528m, "0.0000"));

            await read.Find(".order-lines th:nth-child(3) .sort-heading").ClickAsync(new());
            Column(read, ".order-lines", 1).Should().Equal(["Flour", "Yeast", "Salt"], "by the quantity: 2, 12, 100");
            await read.Find(".order-lines th:nth-child(6) .sort-heading").ClickAsync(new());
            Column(read, ".order-lines", 1).Should().Equal(["Yeast", "Flour", "Salt"], "3 % off a price of 9 is less than 3.00 off");
        }
    }

    [Test]
    public async Task An_order_has_one_VAT_box_and_no_tax_among_its_totals_with_none()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var tab = PurchaseTabOf(context, await NewOrderAsync(context, Line(1, "Flour", 2m, 1250m)));

        tab.FindAll(".order-remarks input").Should().ContainSingle().Which.Id.Should().Be("po-vat");
        tab.FindAll(".order-totals span:not(.total-value)").Select(s => s.TextContent).Should().Equal("Subtotal", "Total");
    }

    [Test]
    public async Task What_came_is_read_by_its_items_name_and_sorted_while_nothing_can_be_received()
    {
        await using var context = AppServices.NewContext();
        var form = await NewOrderAsync(context, [.. Enumerable.Range(1, 10).Select(i => Line(i, $"Item {i}", 1m, 1m))]);
        foreach (var (line, day) in new[] { (10, 1), (2, 3), (1, 2) })
        {
            form.ReceiveLines.Add(new ReceivedLineRow
            {
                OrderLineId = line, Item = Item(line, $"Item {line}"), Unit = Sack, Quantity = line, Location = Warehouse, ReceivedOn = new DateOnly(2026, 12, day), Reference = $"DR-{line}",
            });
        }

        form.CanReceive.Should().BeFalse("it is not saved yet");
        var tab = context.Render<PurchaseOrderReceiveTab>(p => p.Add(t => t.State, form));

        tab.FindAll(".receipt-lines input").Should().BeEmpty();
        tab.FindAll(".receipt-lines th")[^1].TextContent.Trim().Should().Be("Supplier's SI/DR");
        tab.FindAll(".receipt-lines tr.add-row").Should().ContainSingle().Which.HasAttribute("inert").Should().BeTrue();
        tab.FindAll(".receipt-lines tr.fill-row").Should().ContainSingle("empty rows go on to the tab's foot");
        await tab.FindAll(".receipt-lines .sort-heading")[0].ClickAsync(new());
        Column(tab, ".receipt-lines", 1).Should().Equal(["Item 1", "Item 10", "Item 2"], "by its name, with no number of its line on the order");
        await tab.FindAll(".receipt-lines .sort-heading")[4].ClickAsync(new());
        Column(tab, ".receipt-lines", 6).Should().Equal(["DR-10", "DR-1", "DR-2"], "by the day it came");
    }

    [Test]
    public async Task A_returns_first_column_is_headed_by_the_way_it_goes()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var returns = context.Services.GetRequiredService<StockReturnsState>();
        await returns.List.NewFormCommand.ExecuteAsync();
        var form = returns.Form!;
        var view = context.Render<StockReturnFormView>(p => p.Add(v => v.Form, form));
        string[] Headings() => [.. view.FindAll(".return-lines th:not(.row-header)").Select(th => th.TextContent.Trim())];
        Headings().Should().Equal("Received", "Quantity", "Unit", "Location", "Date", "Reason");

        await view.InvokeAsync(() => form.Direction = TinapayanMMS.Domain.Enums.ReturnDirection.ToStorage);
        await view.WaitForAssertionAsync(() => Headings()[0].Should().Be("Transferred"));
    }

    [Test]
    public async Task Excel_saves_an_orders_lines_and_waits_for_one()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var dialogs = (FakeFileDialogs)context.Services.GetRequiredService<IFileDialogs>();
        var form = await NewOrderAsync(context);
        var view = context.Render<PurchaseOrderFormView>(p => p.Add(v => v.Form, form));
        var tabs = view.FindComponents<TabItem>().Select(tab => context.Render(tab.Instance.ContentTemplate)).ToList();
        AngleSharp.Dom.IElement Excel() => view.FindComponent<ExportTableButton>().Find("button");
        Excel().HasAttribute("disabled").Should().BeTrue();

        dialogs.SaveAnswer = Path.Combine(Path.GetTempPath(), $"mms-order-{Guid.NewGuid():N}.xlsx");
        await view.InvokeAsync(() =>
        {
            form.Lines.Add(Line(1, "Flour", 2m, 1250m, 3m, percent: true));
            form.Lines.Add(new PurchaseOrderLineRow());
            form.Lines.Add(Line(2, "Salt", 1m, 20m));
        });
        view.Render();
        tabs[0].Render();
        try
        {
            await view.WaitForAssertionAsync(() => Excel().HasAttribute("disabled").Should().BeFalse());
            await Excel().ClickAsync(new());

            dialogs.SavesAsked.Select(s => s.FileName).Should().Equal($"New order Lines {DateTime.Today:yyyy-MM-dd}.xlsx");
            using var engine = new ExcelEngine();
            using var file = File.OpenRead(dialogs.SaveAnswer);
            var sheet = engine.Excel.Workbooks.Open(file).Worksheets[0];
            (sheet.Range[2, 1].Text, sheet.Range[3, 1].Text).Should().Be(("Flour", "Salt"), "the blank line between them stays out, as it does of Save");
            (sheet.Range[2, 5].Number, sheet.Range[2, 5].NumberFormat, sheet.Range[2, 6].Number).Should().Be((3d, "#,##0 \"%\"", 2425d));

            await view.InvokeAsync(() => form.SelectedTab = 1);
            await view.WaitForAssertionAsync(() => Excel().HasAttribute("disabled").Should().BeTrue("nothing came yet, on the Receive tab showing"));
            form.ReceiveLines.Add(new ReceivedLineRow { OrderLineId = 1, Item = Item(1, "Flour"), Unit = Sack, Quantity = 1m, Location = Warehouse });
            view.Render();
            await view.WaitForAssertionAsync(() => Excel().HasAttribute("disabled").Should().BeFalse());
            await Excel().ClickAsync(new());
            dialogs.SavesAsked[^1].FileName.Should().Be($"New order Received {DateTime.Today:yyyy-MM-dd}.xlsx");
        }
        finally
        {
            File.Delete(dialogs.SaveAnswer);
        }
    }
}
