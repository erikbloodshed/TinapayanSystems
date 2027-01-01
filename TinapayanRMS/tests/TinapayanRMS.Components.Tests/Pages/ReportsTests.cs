using AngleSharp.Dom;
using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.XlsIO;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Testing.Components;
using TinapayanRMS.Components.Pages;
using TinapayanRMS.Components.Printing;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Reports;
using TinapayanRMS.UseCases.Reports;

namespace TinapayanRMS.Components.Tests.Pages;

/// <summary>
/// The five reports' tables (ReportTable, a LineGrid only to read): what each shows, with empty rows under it; what opens from a
/// row; and what's saved and printed, the columns showing and the rows its filters leave. The table itself, and what's kept of
/// it between visits, are the shared components' tests'.
/// </summary>
public class ReportsTests
{
    private static BunitContext NewContext()
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton<IReportQueries>(new SavedBakery());
        context.Services.AddSingleton<IFileDialogs>(new FakeFileDialogs());
        return context.RenderingAsTheWebView();
    }

    private static async Task<IRenderedComponent<Reports>> ShowAsync(BunitContext context)
    {
        var page = context.Render<Reports>(parameters => parameters.Add(p => p.Name, "product-costs"));
        await page.WaitForAssertionAsync(() => RowsOf(page, "product-costs").Should().HaveCount(3));
        return page;
    }

    /// <summary>The page at another of the reports' addresses, as the app's router gives it.</summary>
    private static async Task ShowReportAsync(IRenderedComponent<Reports> page, string report)
    {
        page.Render(parameters => parameters.Add(p => p.Name, report));
        await page.WaitForAssertionAsync(() => RowsOf(page, report).Should().NotBeEmpty());
        page.FindAll(".report-lines").Should().ContainSingle("only the report showing is drawn");
        page.FindAll($".report-{report} tr.fill-row").Should().ContainSingle("empty rows go on to the card's foot");
    }

    private static string[] Headings(IRenderedComponent<Reports> page, string report) => [.. page.FindAll($".report-{report} .sort-heading").Select(heading => heading.TextContent)];

    private static List<string[]> RowsOf(IRenderedComponent<Reports> page, string report) =>
        [.. page.FindAll($".report-{report} tbody tr:not(.fill-row)").Select(row => row.Children.Select(cell => cell.TextContent.Trim()).ToArray())];

    private static ReportsState State(BunitContext context) => context.Services.GetRequiredService<ReportsState>();

    // Finds an element and sends it an event in one turn of the page's dispatcher: a redraw the screen has queued, which makes
    // its handlers anew, then can't come between the two.
    private static Task OnAsync(IRenderedComponent<Reports> page, string selector, Func<IElement, Task> send, int index = 0) =>
        page.InvokeAsync(() => send(page.FindAll(selector)[index]));

    private static Task PressAsync(IRenderedComponent<Reports> page, string button) =>
        page.InvokeAsync(() => page.FindAll(".report-heading button").Single(b => b.TextContent.Trim() == button).ClickAsync(new()));

    [Test]
    public async Task Product_Cost_Summary_is_every_product_with_what_it_costs_and_earns()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);

        Headings(page, "product-costs").Should().Equal(
            "Product", "Folder", "Category", "Pieces", "Ingredients Cost", "Wastage Cost", "Packaging Cost", "Labor Cost", "Overhead Cost", "Admin Cost", "Base Cost",
            "Suggested Price", "Rounded Price", "Current Price", "Markup %", "Target Markup %", "Shortfall", "No Piece Size");
        RowsOf(page, "product-costs")[1].Should().Equal(
            "Ensaymada", "Breads", "Breads", "1", "0.00", "0.00", "21.00", "0.00", "0.00", "0.00", "21.00", "21.00", "21.00", "28.00", "33.33", "0.00", "", "");
    }

    [Test]
    public async Task The_other_reports_each_have_a_table_of_their_own()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);

        await ShowReportAsync(page, "raw-material-prices");
        Headings(page, "raw-material-prices").Should().Equal("Raw Material", "Type", "Category", "Unit", "Price", "Change %", "Since");
        RowsOf(page, "raw-material-prices")[0].Should().Equal("Gift Box", "Packaging", "Boxes", "piece", "20.00", "25.00", "Dec 1, 2026");

        await ShowReportAsync(page, "cost-buffers");
        Headings(page, "cost-buffers").Should().Equal("Raw Material", "Type", "Category", "Per", "Brand Cost", "Buffered Cost", "Buffer %", "Target %", "Shortfall");
        RowsOf(page, "cost-buffers").Select(row => row[0]).Should().Equal(["Gift Box", "Glassine"], "only those below target, to start with");
        RowsOf(page, "cost-buffers")[0].Should().Equal("Gift Box", "Packaging", "Boxes", "pc", "20.0000", "21.0000", "5.00", "10.00", "5.00");

        await ShowReportAsync(page, "cost-drivers");
        Headings(page, "cost-drivers").Should().Equal("Raw Material", "Category", "Products", "Cost in Products", "Share %", "Cumulative %", "Largest Share %", "Largest In");
        RowsOf(page, "cost-drivers")[0].Should().Equal("Gift Box", "Boxes", "1", "21.00", "86.71", "86.71", "100.00", "Ensaymada");

        await ShowReportAsync(page, "margin-erosion");
        Headings(page, "margin-erosion").Should().Equal(
            "Product", "Folder", "Category", "Version", "Saved", "Previous Base Cost", "Current Base Cost", "Previous Price", "Current Price", "Previous Markup %", "Current Markup %", "Change");
        RowsOf(page, "margin-erosion").Should().ContainSingle().Which.Should().Equal(
            "Ensaymada", "Breads", "Breads", "2", "Nov 20, 2026", "16.00", "21.00", "28.00", "28.00", "75.00", "33.33", "-41.67");
    }

    [Test]
    [Arguments(null)]
    [Arguments("no-such-report")]
    public async Task Reports_alone_or_a_name_there_is_none_of_goes_to_the_first(string? name)
    {
        await using var context = NewContext();

        context.Render<Reports>(parameters => parameters.Add(p => p.Name, name));

        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/reports/product-costs");
    }

    [Test]
    public async Task Reports_alone_while_one_shows_goes_back_to_it_with_its_picks()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);
        await ShowReportAsync(page, "cost-buffers");
        await page.InvokeAsync(() => State(context).SelectedCostBuffers = [State(context).CostBuffers[0]]);

        page.Render(parameters => parameters.Add(p => p.Name, null));

        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/reports/cost-buffers");
        State(context).SelectedCostBuffers.Should().ContainSingle();

        page.Render(parameters => parameters.Add(p => p.Name, "cost-drivers"));
        State(context).SelectedCostBuffers.Should().BeEmpty("they are for the visit they are made on");
    }

    [Test]
    public async Task A_page_given_its_address_again_leaves_the_picks_alone()
    {
        await using var context = NewContext();
        var left = await ShowAsync(context);
        await left.InvokeAsync(() => State(context).SelectedCostBuffers = [State(context).CostBuffers[0]]);

        // As one left while it loaded is, once its load ends.
        left.Render(parameters => parameters.Add(p => p.Name, "product-costs"));

        State(context).SelectedCostBuffers.Should().ContainSingle("they are another page's");
    }

    [Test]
    public async Task A_double_click_opens_the_rows_product_or_raw_material()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);
        List<int> products = [], materials = [];
        using var productsAsked = State(context).ProductOpenRequests.Subscribe(products.Add);
        using var materialsAsked = State(context).RawMaterialOpenRequests.Subscribe(materials.Add);

        await OnAsync(page, ".report-product-costs tbody tr", row => row.DoubleClickAsync(new()), 2);
        foreach (var report in new[] { "raw-material-prices", "cost-buffers", "cost-drivers", "margin-erosion" })
        {
            await ShowReportAsync(page, report);
            await OnAsync(page, $".report-{report} tbody tr", row => row.DoubleClickAsync(new()));
        }

        products.Should().Equal(SavedBakery.PandesalId, SavedBakery.EnsaymadaId);
        materials.Should().Equal(SavedBakery.GiftBoxId, SavedBakery.GiftBoxId, SavedBakery.GiftBoxId);
    }

    [Test]
    public async Task Columns_lists_all_but_Product_and_the_workbook_and_the_printout_have_those_showing()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);
        var button = page.FindAll(".report-heading button").Single(b => b.TextContent.Trim() == "Columns");
        var list = page.Find("#" + button.GetAttribute("popovertarget"));
        list.QuerySelectorAll(".e-label").Select(label => label.TextContent).Should().Equal(["All", .. Headings(page, "product-costs")[1..]]);

        // All of them hidden, then Base Cost shown; and by product, the last first.
        await OnAsync(page, $"#{list.Id} input", all => all.ChangeAsync(new() { Value = false }));
        await OnAsync(page, $"#{list.Id} input", baseCost => baseCost.ChangeAsync(new() { Value = true }), 10);
        await OnAsync(page, ".report-product-costs .sort-heading", product => product.ClickAsync(new()));
        await OnAsync(page, ".report-product-costs .sort-heading", product => product.ClickAsync(new()));
        RowsOf(page, "product-costs").Select(row => string.Join(" ", row)).Should().Equal("Pandesal 2.20", "Ensaymada 21.00", "Cheese Roll 1.02");

        await PressAsync(page, "Print");
        var printout = context.Services.GetRequiredService<PrintPreviews>().Tables!;
        printout.Title.Should().Be(ReportsState.ProductCostSummaryTitle);
        printout.Lines.Should().HaveCount(2).And.HaveElementAt(1, "3 rows");
        printout.Tables.Single().Columns.Should().Equal(new PrintedColumn("Product"), new PrintedColumn("Base Cost", true));
        printout.Tables.Single().Rows.Select(row => string.Join(" ", row)).Should().Equal("Pandesal 2.20", "Ensaymada 21.00", "Cheese Roll 1.02");

        var file = Path.Combine(Path.GetTempPath(), $"tinapayanrms-report-{Guid.NewGuid():N}.xlsx");
        var dialogs = (FakeFileDialogs)context.Services.GetRequiredService<IFileDialogs>();
        dialogs.SaveAnswer = file;
        try
        {
            await page.InvokeAsync(() => State(context).ExportProductCostsCommand.ExecuteAsync());
            dialogs.SavesAsked.Should().ContainSingle().Which.FileName.Should().StartWith("Product Cost Summary ").And.EndWith(".xlsx");
            using var engine = new ExcelEngine();
            await using var saved = File.OpenRead(file);
            var sheet = engine.Excel.Workbooks.Open(saved).Worksheets[0];
            sheet.Name.Should().Be(ReportsState.ProductCostSummaryTitle);
            (sheet.Range["A1"].Text, sheet.Range["B1"].Text, sheet.UsedRange.LastColumn).Should().Be(("Product", "Base Cost", 2));
            (sheet.Range["A3"].Text, sheet.Range["B3"].Number, sheet.Range["B3"].NumberFormat).Should().Be(("Ensaymada", 21d, ExcelWorkbook.Money));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Test]
    public async Task The_materials_picked_in_Cost_Buffers_are_the_states_and_go_with_the_visit()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);
        await ShowReportAsync(page, "cost-buffers");

        await OnAsync(page, ".report-cost-buffers tbody tr", row => row.ClickAsync(new() { Detail = 1 }), 1);
        State(context).SelectedCostBuffers.Select(row => row.RawMaterialId).Should().Equal(SavedBakery.GlassineId);
        await OnAsync(page, ".report-cost-buffers tbody tr", row => row.ClickAsync(new() { Detail = 1, CtrlKey = true }));
        State(context).SelectedCostBuffers.Should().HaveCount(2);
        await page.WaitForAssertionAsync(() => page.FindAll(".report-cost-buffers tr.selected").Should().HaveCount(2));

        await ShowReportAsync(page, "cost-drivers");
        State(context).SelectedCostBuffers.Should().BeEmpty("they are for the visit they are made on");

        await ShowReportAsync(page, "cost-buffers");
        page.FindAll(".report-cost-buffers tr.selected").Should().BeEmpty();
        await OnAsync(page, ".report-cost-buffers tbody tr", row => row.ClickAsync(new() { Detail = 1 }), 1);
        context.Render<Reports>(parameters => parameters.Add(p => p.Name, "cost-buffers"));
        State(context).SelectedCostBuffers.Should().BeEmpty();
    }

    [Test]
    public async Task Reapply_Target_Buffer_is_for_the_materials_picked_or_with_none_for_those_the_table_shows()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);
        await ShowReportAsync(page, "cost-buffers");
        List<string> asked = [];
        using var no = State(context).ConfirmDelete.RegisterHandler(question =>
        {
            asked.Add(question.Input.Split('?')[0]);
            question.SetOutput(false);
        });

        await PressAsync(page, "Re-apply Target Buffer");
        await OnAsync(page, ".report-cost-buffers tbody tr", giftBox => giftBox.ClickAsync(new() { Detail = 1 }));
        await PressAsync(page, "Re-apply Target Buffer");

        // A filter that leaves out the one picked: it's picked no more, and what the filter hides is let be.
        await OnAsync(page, ".report-cost-buffers button[aria-label='Filter Category']", funnel => funnel.ClickAsync(new()));
        await OnAsync(page, ".report-cost-buffers .line-filter input[type=checkbox]", liners => liners.ChangeAsync(new() { Value = true }), 2);
        RowsOf(page, "cost-buffers").Select(row => row[0]).Should().Equal("Glassine");
        await PressAsync(page, "Re-apply Target Buffer");

        asked.Should().Equal("Re-apply the target buffer to 2 materials", "Re-apply the target buffer to Gift Box", "Re-apply the target buffer to Glassine");
    }

    /// <summary>What Syncfusion's grid kept of itself, before these tables were ours, is still in the Windows user's view state.</summary>
    [Test]
    public async Task What_the_old_grid_kept_is_passed_over()
    {
        await using var context = NewContext();
        context.Services.GetRequiredService<IViewStateStore>().WriteList(
            "reports-product-costs-grid",
            ["""{"pageSettings":{"pageSize":12},"sortSettings":{"columns":[{"field":"ProductName","direction":1}]},"filterSettings":{"columns":[]},"columns":[{"field":"Stage","visible":false}]}"""]);

        var page = await ShowAsync(context);

        Headings(page, "product-costs").Should().HaveCount(18);
        RowsOf(page, "product-costs").Select(row => row[0]).Should().Equal("Cheese Roll", "Ensaymada", "Pandesal");
    }

    /// <summary>A layout is kept by its columns' keys, which a renamed column keeps.</summary>
    [Test]
    public async Task A_renamed_column_hidden_under_its_earlier_title_stays_hidden()
    {
        await using var context = NewContext();
        context.Services.GetRequiredService<IViewStateStore>().WriteList("reports-product-costs-grid", ["hide\tShort By"]);

        var page = await ShowAsync(context);

        Headings(page, "product-costs").Should().HaveCount(17).And.NotContain("Shortfall");
    }
}
