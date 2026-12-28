using System.Globalization;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.Blazor.Navigations;
using Syncfusion.XlsIO;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Testing.Components;
using TinapayanMMS.Components.Pages.Items;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Presentation.Items;

namespace TinapayanMMS.Components.Tests.Pages.Items;

/// <summary>An item's Suppliers tab: a table to read, whoever opens it (docs/adr/0053), saved to Excel.</summary>
public class ItemSuppliersTests
{
    private static ItemForm NewForm(BunitContext context)
    {
        var form = context.Services.GetRequiredService<ItemsState>().Form!;
        form.Name = "Flour";
        form.Suppliers.ReplaceWith([new CatalogRow("Mills Co", 1250.5m), new CatalogRow("Bakers Depot", 990m), new CatalogRow("Farm", null)]);
        return form;
    }

    private static IRenderedComponent<ItemSuppliers> Render(BunitContext context, ItemForm form) => context.Render<ItemSuppliers>(p => p.Add(t => t.State, form));

    private static string[][] Cells(IRenderedComponent<ItemSuppliers> tab) =>
        [.. tab.FindAll("tbody tr:not(.fill-row)").Select(r => r.Children.Select(c => c.TextContent.Trim()).ToArray())];

    [Test]
    public async Task It_is_text_sorted_by_a_heading_with_nothing_to_type_or_remove()
    {
        await using var context = AppServices.NewContext();
        var tab = Render(context, NewForm(context));

        tab.FindAll("tbody input").Should().BeEmpty();
        tab.FindAll("tr.add-row").Should().BeEmpty();
        tab.FindAll(".remove-line").Should().BeEmpty();
        tab.FindAll("th").Select(h => h.TextContent.Trim()).Should().Equal("Supplier", "Last Price");
        string Price(decimal price) => price.ToString("#,0.00##", CultureInfo.CurrentCulture);
        Cells(tab)[0].Should().Equal("Mills Co", Price(1250.5m));
        Cells(tab)[1].Should().Equal("Bakers Depot", Price(990m));
        Cells(tab)[2].Should().Equal("Farm", "");

        await tab.FindAll(".sort-heading")[0].ClickAsync(new());
        Cells(tab).Select(c => c[0]).Should().Equal("Bakers Depot", "Farm", "Mills Co");
    }

    [Test]
    public async Task Excel_saves_the_suppliers()
    {
        await using var context = AppServices.NewContext();
        var dialogs = (FakeFileDialogs)context.Services.GetRequiredService<IFileDialogs>();
        dialogs.SaveAnswer = Path.Combine(Path.GetTempPath(), $"mms-suppliers-{Guid.NewGuid():N}.xlsx");
        var form = NewForm(context);
        form.SelectedDetailsTab = 1;
        var view = context.RenderingAsTheWebView().Render<ItemFormView>(p => p.Add(v => v.Form, form));
        context.Render(view.FindComponents<TabItem>()[1].Instance.ContentTemplate);

        try
        {
            await view.Find(".header-card [data-title='Export to Excel']").ClickAsync(new());

            dialogs.SavesAsked.Select(s => s.FileName).Should().Equal($"Flour Suppliers {DateTime.Today:yyyy-MM-dd}.xlsx");
            using var engine = new ExcelEngine();
            using var file = File.OpenRead(dialogs.SaveAnswer);
            var sheet = engine.Excel.Workbooks.Open(file).Worksheets[0];
            (sheet.Range[2, 1].Text, sheet.Range[3, 1].Text).Should().Be(("Mills Co", "Bakers Depot"));
            sheet.Range[2, 2].Number.Should().Be(1250.5d);
        }
        finally
        {
            File.Delete(dialogs.SaveAnswer);
        }
    }
}
