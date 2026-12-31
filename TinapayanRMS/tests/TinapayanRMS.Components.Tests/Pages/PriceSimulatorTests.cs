using AngleSharp.Dom;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.XlsIO;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Testing.Components;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Presentation.PriceSimulator;
using TinapayanRMS.UseCases.PriceSimulator;
using SimulatorPage = TinapayanRMS.Components.Pages.PriceSimulator;

namespace TinapayanRMS.Components.Tests.Pages;

/// <summary>
/// The Price Simulator's products (a LineGrid only to read): each now and with the changes, those picked, which Print Report
/// offers first and a change typed leaves picked, and what's printed and saved, as the table shows it.
/// </summary>
public class PriceSimulatorTests
{
    private static BunitContext NewContext()
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton<IPriceSimulatorQueries>(new SavedBakery());
        context.Services.AddSingleton<IFileDialogs>(new FakeFileDialogs());
        return context.RenderingAsTheWebView();
    }

    private static async Task<IRenderedComponent<SimulatorPage>> ShowAsync(BunitContext context)
    {
        var page = context.Render<SimulatorPage>();
        await page.WaitForAssertionAsync(() => RowsOf(page).Should().HaveCount(3));
        return page;
    }

    private static List<string[]> RowsOf(IRenderedComponent<SimulatorPage> page, string rows = "tr:not(.fill-row)") =>
        [.. page.FindAll($".simulator-lines tbody {rows}").Select(row => row.Children.Select(cell => cell.TextContent.Trim()).ToArray())];

    private static PriceSimulatorState State(BunitContext context) => context.Services.GetRequiredService<PriceSimulatorState>();

    // Finds an element and sends it an event in one turn of the page's dispatcher: a redraw the screen has queued, which makes
    // its handlers anew, then can't come between the two.
    private static Task OnAsync(IRenderedComponent<SimulatorPage> page, string selector, Func<IElement, Task> send, int index = 0) =>
        page.InvokeAsync(() => send(page.FindAll(selector)[index]));

    // A gift box at 42.00 with its buffer, twice what it is.
    private static async Task DoubleTheGiftBoxAsync(BunitContext context, IRenderedComponent<SimulatorPage> page)
    {
        await page.InvokeAsync(() =>
        {
            var change = State(context).NewChange();
            State(context).Changes.Add(change);
            change.MaterialId = SavedBakery.GiftBoxId;
            change.ChangePercent = 100m;
        });
        await page.WaitForAssertionAsync(() => RowsOf(page)[1][6].Should().Be("42.00"));
    }

    [Test]
    public async Task Each_product_is_shown_now_and_with_the_changes()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);

        page.FindAll(".simulator-lines .sort-heading").Select(heading => heading.TextContent).Should().Equal(
            "Product", "Category", "Raw Material Cost", "Simulated Raw Material Cost", "Change %", "Base Cost", "Simulated Base Cost", "Change %",
            "Suggested Price", "Simulated Suggested Price", "Current Price", "Markup %", "Simulated Markup %", "Price to Keep Markup");
        page.FindAll(".simulator-lines tr.fill-row").Should().ContainSingle("empty rows go on to the card's foot");

        await DoubleTheGiftBoxAsync(context, page);

        RowsOf(page)[1].Should().Equal("Ensaymada", "Breads", "21.00", "42.00", "100.00", "21.00", "42.00", "100.00", "21.00", "42.00", "28.00", "33.33", "-33.33", "56.00");
    }

    [Test]
    public async Task The_changes_and_the_scenarios_go_on_in_empty_rows()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);

        page.FindAll(".simulator-changes thead th").Select(heading => heading.TextContent.Trim())
            .Should().Equal("", "Raw Material", "Per", "Current Price", "New Price", "Change %");
        page.FindAll(".simulator-changes tbody tr").Select(row => row.ClassList.Contains("fill-row")).Should().Equal([false, true], "the add row, then empty rows");
        page.FindAll(".scenario-table tbody tr").Select(row => row.ClassList.Contains("fill-row")).Should().Equal([true], "no scenario is saved");
    }

    [Test]
    public async Task The_products_picked_stay_picked_through_a_change_and_print_first_in_the_tables_order()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);
        await OnAsync(page, ".simulator-lines tbody tr", row => row.ClickAsync(new() { Detail = 1 }));
        await OnAsync(page, ".simulator-lines tbody tr", row => row.ClickAsync(new() { Detail = 1, CtrlKey = true }), 1);
        await DoubleTheGiftBoxAsync(context, page);
        RowsOf(page, "tr.selected").Select(row => row[0]).Should().Equal("Cheese Roll", "Ensaymada");

        // By product, the last first.
        await OnAsync(page, ".simulator-lines .sort-heading", product => product.ClickAsync(new()));
        await OnAsync(page, ".simulator-lines .sort-heading", product => product.ClickAsync(new()));

        var choices = State(context).PrintChoices(new DateTime(2026, 12, 27));
        choices.Select(choice => choice.Label).Should().Equal("Selected products (2)", "All products shown (3)");
        choices.Select(choice => string.Join(", ", choice.Set.Products.Select(p => p.ProductName))).Should().Equal("Ensaymada, Cheese Roll", "Pandesal, Ensaymada, Cheese Roll");
    }

    [Test]
    public async Task Back_on_the_screen_the_products_picked_are_still()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);
        await OnAsync(page, ".simulator-lines tbody tr", row => row.ClickAsync(new() { Detail = 1 }), 2);
        await context.DisposeComponentsAsync();

        RowsOf(await ShowAsync(context), "tr.selected").Select(row => row[0]).Should().Equal(["Pandesal"], "Print Report offers them still");
    }

    [Test]
    public async Task A_double_click_opens_the_product()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);
        List<int> opened = [];
        using var asked = State(context).ProductOpenRequests.Subscribe(opened.Add);

        await OnAsync(page, ".simulator-lines tbody tr", row => row.DoubleClickAsync(new()), 2);

        opened.Should().Equal(SavedBakery.PandesalId);
    }

    [Test]
    public async Task The_workbook_has_the_products_as_shown_and_the_price_changes()
    {
        await using var context = NewContext();
        var page = await ShowAsync(context);
        await DoubleTheGiftBoxAsync(context, page);
        await OnAsync(page, "button[aria-label='Filter Category']", funnel => funnel.ClickAsync(new()));
        await OnAsync(page, ".line-filter input[type=checkbox]", breads => breads.ChangeAsync(new() { Value = true }), 1);
        await OnAsync(page, ".simulator-lines .sort-heading", baseCost => baseCost.ClickAsync(new()), 5);

        var file = Path.Combine(Path.GetTempPath(), $"tinapayanrms-simulator-{Guid.NewGuid():N}.xlsx");
        ((FakeFileDialogs)context.Services.GetRequiredService<IFileDialogs>()).SaveAnswer = file;
        try
        {
            await page.InvokeAsync(() => State(context).ExportCommand.ExecuteAsync());
            using var engine = new ExcelEngine();
            await using var saved = File.OpenRead(file);
            var workbook = engine.Excel.Workbooks.Open(saved);
            var (products, changes) = (workbook.Worksheets["Products"], workbook.Worksheets["Price Changes"]);

            // Without the licence key, which the tests don't have, XlsIO adds a row of its own under them, with no category.
            Enumerable.Range(2, products.UsedRange.LastRow - 1).Where(row => products.Range[row, 2].Text is { Length: > 0 })
                .Select(row => (products.Range[row, 1].Text, products.Range[row, 7].Number)).Should().Equal(("Pandesal", 2.2), ("Ensaymada", 42));
            (products.Range[1, 5].Text, products.Range[1, 8].Text).Should().Be(("Change %", "Change %"));
            changes.Range["A2"].Text.Should().Be("Gift Box");
        }
        finally
        {
            File.Delete(file);
        }
    }
}
