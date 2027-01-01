using System.Globalization;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.Blazor.Navigations;
using Syncfusion.XlsIO;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Testing.Components;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Components.Pages.Items;
using TinapayanMMS.Components.Shared;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Items;
using TinapayanMMS.UseCases.Stock;

namespace TinapayanMMS.Components.Tests.Pages.Items;

/// <summary>An item's Movement History and Order History tabs: tables to read, each figure in its column, saved to Excel as shown.</summary>
public class ItemHistoryTests
{
    private static readonly StockCardLine Received = new(
        1, new DateTime(2026, 12, 20, 19, 41, 0), StockMovementType.Receipt, FormNumbers.PurchaseOrders, 7, "PO-2026-0001", 100m, 0m, 100m, null, "Warehouse", null, "Kim Keeper", 7);

    private static readonly StockCardLine Transferred = new(
        2, new DateTime(2026, 12, 21, 8, 5, 0), StockMovementType.Release, FormNumbers.MaterialTransfers, 3, "MT-2026-0001", 0m, 30.5m, 69.5m, "Warehouse", null, "Bakery", "Kim Keeper");

    private static ItemForm NewForm(BunitContext context)
    {
        var form = context.Services.GetRequiredService<ItemsState>().Form!;
        form.Name = "Flour 1/2";
        return form;
    }

    /// <summary>The item's form with its Movement History showing, drawn by itself as Syncfusion's tabs draw theirs only once their script has run in a page.</summary>
    private static IRenderedComponent<ItemFormView> MovementHistoryOf(BunitContext context, ItemForm form)
    {
        form.SelectedDetailsTab = 2;
        var view = context.Render<ItemFormView>(p => p.Add(v => v.Form, form));
        context.Render(view.FindComponents<TabItem>()[2].Instance.ContentTemplate);
        return view;
    }

    private static AngleSharp.Dom.IElement Excel(IRenderedComponent<ItemFormView> view) => view.Find(".header-card [data-title='Export to Excel']");

    [Test]
    public async Task Movement_history_links_each_form_leaves_out_what_did_not_move_and_sorts()
    {
        await using var context = AppServices.NewContext();
        var form = NewForm(context);
        form.Movements.ReplaceWith([Received, Transferred]);

        var tab = context.Render<ItemMovementHistory>(p => p.Add(t => t.State, form));

        string[][] Cells() => [.. tab.FindAll("tbody tr:not(.fill-row)").Select(r => r.Children.Select(c => c.TextContent.Trim()).ToArray())];
        Cells().Select(c => (c[2], c[6], c[7], c[8])).Should().Equal(
            ("PO-2026-0001", "100", "", "100"), ("MT-2026-0001", "", 30.5m.ToString(CultureInfo.CurrentCulture), 69.5m.ToString(CultureInfo.CurrentCulture)));
        tab.FindAll("tbody a").Select(a => a.GetAttribute("href")).Should().Equal("purchase-orders/7", "material-transfers/3");
        tab.FindAll("tr.fill-row").Should().ContainSingle("empty rows go on to the card's foot");

        await tab.FindAll("button.sort-heading")[8].ClickAsync(new());
        Cells().Select(c => c[2]).Should().Equal("MT-2026-0001", "PO-2026-0001");
    }

    [Test]
    public async Task Order_history_links_each_order_and_a_draft_has_no_number()
    {
        await using var context = AppServices.NewContext();
        var form = NewForm(context);
        form.Orders.ReplaceWith(
        [
            new ItemOrderLine(FormNumbers.PurchaseOrders, 7, 1, "PO-2026-0001", new DateOnly(2026, 12, 10), "Mills Co", "Completed", 100m, "bag", 970m),
            new ItemOrderLine(FormNumbers.MaterialTransfers, 3, 2, null, new DateOnly(2026, 12, 21), "Bakery", "Draft", 30m, "bag", null),
        ]);

        var tab = context.Render<ItemOrderHistory>(p => p.Add(t => t.State, form));

        tab.FindAll("tbody a").Select(a => (a.TextContent, a.GetAttribute("href"))).Should().Equal(("PO-2026-0001", "purchase-orders/7"), ("Draft", "material-transfers/3"));
    }

    [Test]
    public async Task Excel_saves_the_table_where_the_dialog_says_its_balance_a_number_with_its_unit()
    {
        await using var context = AppServices.NewContext();
        var dialogs = new FakeFileDialogs { SaveAnswer = Path.Combine(Path.GetTempPath(), $"mms-history-{Guid.NewGuid():N}.xlsx") };
        context.Services.AddSingleton<IFileDialogs>(dialogs);
        var form = NewForm(context);
        form.Movements.ReplaceWith([Received, Transferred]);
        List<(NoticeKind, string?)> notices = [];
        context.Services.GetRequiredService<Notices>().Changed += (kind, message) => notices.Add((kind, message));
        var view = MovementHistoryOf(context.RenderingAsTheWebView(), form);

        try
        {
            await Excel(view).ClickAsync(new());

            dialogs.SavesAsked.Should().Equal(($"Flour 1-2 Movement History {DateTime.Today:yyyy-MM-dd}.xlsx", ExcelWorkbook.Kind));
            notices.Should().ContainSingle().Which.Item1.Should().Be(NoticeKind.Success);
            using var engine = new ExcelEngine();
            using var file = File.OpenRead(dialogs.SaveAnswer);
            var sheet = engine.Excel.Workbooks.Open(file).Worksheets[0];
            (sheet.Name, sheet.Range[2, 1].DateTime, sheet.Range[2, 8].IsBlank, sheet.Range[3, 8].Number).Should().Be(("Movement History", Received.OccurredAt, true, 30.5d));
        }
        finally
        {
            File.Delete(dialogs.SaveAnswer);
        }
    }

    [Test]
    public async Task Excel_waits_for_a_line_and_says_why_a_file_could_not_be_saved()
    {
        await using var context = AppServices.NewContext();
        context.Services.AddSingleton<IFileDialogs>(new FakeFileDialogs { SaveAnswer = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "no-such-folder.xlsx") });
        var form = NewForm(context);
        List<(NoticeKind Kind, string? Message)> notices = [];
        context.Services.GetRequiredService<Notices>().Changed += (kind, message) => notices.Add((kind, message));

        var view = MovementHistoryOf(context.RenderingAsTheWebView(), form);
        Excel(view).HasAttribute("disabled").Should().BeTrue();

        form.Movements.ReplaceWith([Received]);
        view.Render();
        await view.WaitForAssertionAsync(() => Excel(view).HasAttribute("disabled").Should().BeFalse());
        await view.InvokeAsync(() => form.SelectedDetailsTab = 0);
        await view.WaitForAssertionAsync(() => Excel(view).HasAttribute("disabled").Should().BeTrue("Details has no table to save"));
        await view.InvokeAsync(() => form.SelectedDetailsTab = 2);
        await view.WaitForAssertionAsync(() => Excel(view).HasAttribute("disabled").Should().BeFalse());
        await Excel(view).ClickAsync(new());
        notices.Should().ContainSingle().Which.Should().Match<(NoticeKind Kind, string? Message)>(n => n.Kind == NoticeKind.Error && n.Message!.StartsWith("Movement History could not be saved"));
    }

    /// <summary>A Save dialog left open until the test answers it.</summary>
    private sealed class OpenDialog : IFileDialogs
    {
        public TaskCompletionSource<string?> Answer { get; } = new();

        public int Asked { get; private set; }

        public Task<string?> ChooseSaveFileAsync(string fileName, string kind)
        {
            Asked++;
            return Answer.Task;
        }

        public Task<string?> ChooseFileToOpenAsync(IReadOnlyList<string> extensions, string kind) => throw new NotSupportedException();

        public Task<string?> ChooseFolderAsync() => throw new NotSupportedException();

        public void ShowFolder(string path) => throw new NotSupportedException();
    }

    [Test]
    public async Task A_double_click_on_Excel_asks_where_to_save_once()
    {
        await using var context = AppServices.NewContext();
        var dialog = new OpenDialog();
        context.Services.AddSingleton<IFileDialogs>(dialog);
        var form = NewForm(context);
        form.Movements.ReplaceWith([Received]);
        var tab = MovementHistoryOf(context.RenderingAsTheWebView(), form);
        var click = tab.FindComponent<ExportTableButton>().FindComponent<ActionButton>().Instance.OnClick;

        // Both clicks are the button's own as it was drawn, as a double-click's second is, sent before it's drawn disabled.
        var first = tab.InvokeAsync(() => click.InvokeAsync());
        var second = tab.InvokeAsync(() => click.InvokeAsync());

        // The second has nothing to wait for; one that asked too would wait for the answer.
        await second.WaitAsync(TimeSpan.FromSeconds(30));
        dialog.Asked.Should().Be(1);
        await tab.WaitForAssertionAsync(() => Excel(tab).HasAttribute("disabled").Should().BeTrue());

        dialog.Answer.SetResult(null);
        await Task.WhenAll(first, second);
        await tab.WaitForAssertionAsync(() => Excel(tab).HasAttribute("disabled").Should().BeFalse("cancelled, it can be asked for again"));
    }

    [Test]
    public void A_quantity_in_a_workbook_is_a_number_shown_with_as_many_decimals_as_it_has_and_its_unit()
    {
        ExportTableButton.QuantityCell(100m).Format.Should().Be("#,##0");
        ExportTableButton.QuantityCell(1.25m, "kg").Format.Should().Be("#,##0.#### \"kg\"");
        ExportTableButton.QuantityCell(3m, "6\" tin").Format.Should().Be("#,##0 \"6 tin\"");
    }
}
