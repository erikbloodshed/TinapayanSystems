using System.Globalization;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.XlsIO;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Testing.Components;
using TinapayanMMS.Components.Pages.Items;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Presentation.Items;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Components.Tests.Pages.Items;

/// <summary>An item's Suppliers tab: typed into by someone who may change the item, and to anyone else a table to read; saved to Excel.</summary>
public class ItemSuppliersTests
{
    private static readonly UnitOfMeasureDetail Sack = new(2, "sack", "sk");

    private static ItemForm NewForm(BunitContext context)
    {
        var form = context.Services.GetRequiredService<ItemsState>().Form!;
        form.Name = "Flour";
        form.Suppliers.Add(new CatalogRow { Supplier = new Choice(1, "Mills Co", true), SupplierCode = "F-1", PackUnit = Sack, PackFactor = 25m, LastPrice = 1250.5m, LeadTimeDays = 10m });
        form.Suppliers.Add(new CatalogRow { Supplier = new Choice(2, "Bakers Depot", true), LastPrice = 990m, LeadTimeDays = 3m });
        return form;
    }

    private static IRenderedComponent<ItemSuppliers> Render(BunitContext context, ItemForm form, bool canEdit) =>
        context.Render<ItemSuppliers>(p => p.Add(t => t.State, form).Add(t => t.CanEdit, canEdit));

    private static string[][] Cells(IRenderedComponent<ItemSuppliers> tab) =>
        [.. tab.FindAll("tbody tr:not(.fill-row)").Select(r => r.Children.Skip(1).Select(c => c.TextContent.Trim()).ToArray())];

    [Test]
    public async Task It_is_typed_into_by_someone_who_may_change_the_item()
    {
        await using var context = AppServices.NewContext();
        var tab = Render(context, NewForm(context), canEdit: true);

        tab.FindAll("tr.add-row").Should().ContainSingle();
        tab.FindAll("tr.fill-row").Should().ContainSingle("empty rows go on to the card's foot");
        tab.FindAll(".sort-heading").Should().BeEmpty();
        tab.FindAll(".remove-line").Should().ContainSingle();
        tab.FindAll("tbody tr")[0].QuerySelectorAll("input").Length.Should().BeGreaterThanOrEqualTo(4);
    }

    [Test]
    public async Task It_is_text_sorted_by_a_heading_to_someone_who_may_not()
    {
        await using var context = AppServices.NewContext();
        var tab = Render(context, NewForm(context), canEdit: false);

        tab.FindAll("tbody input").Should().BeEmpty();
        tab.FindAll(".remove-line").Should().BeEmpty();
        string Price(decimal price) => price.ToString("#,0.00##", CultureInfo.CurrentCulture);
        Cells(tab)[0].Should().Equal("Mills Co", "F-1", "sk", "25", Price(1250.5m), "By supplier", "10 days");
        Cells(tab)[1].Should().Equal("Bakers Depot", "", "Purchasing unit", "", Price(990m), "By supplier", "3 days");

        await tab.FindAll(".sort-heading")[6].ClickAsync(new());
        Cells(tab).Select(c => c[0]).Should().Equal(["Bakers Depot", "Mills Co"], "3 days before 10");
    }

    [Test]
    public async Task The_heading_of_what_a_pack_holds_names_the_items_unit()
    {
        await using var context = AppServices.NewContext();
        var form = NewForm(context);
        var tab = Render(context, form, canEdit: true);
        tab.FindAll("th")[4].TextContent.Trim().Should().Be("Standard per Pack");

        form.StandardUnit = new UnitOfMeasureDetail(1, "kilogram", "kg");
        tab.Render();

        tab.FindAll("th")[4].TextContent.Trim().Should().Be("kg per Pack");
    }

    [Test]
    public async Task Excel_saves_the_suppliers_and_leaves_out_a_blank_row()
    {
        await using var context = AppServices.NewContext();
        var dialogs = (FakeFileDialogs)context.Services.GetRequiredService<IFileDialogs>();
        dialogs.SaveAnswer = Path.Combine(Path.GetTempPath(), $"mms-suppliers-{Guid.NewGuid():N}.xlsx");
        var form = NewForm(context);
        form.Suppliers.Insert(1, new CatalogRow());
        var tab = Render(context, form, canEdit: true);

        try
        {
            await tab.FindAll(".lines-footer button")[^1].ClickAsync(new());

            dialogs.SavesAsked.Select(s => s.FileName).Should().Equal($"Flour Suppliers {DateTime.Today:yyyy-MM-dd}.xlsx");
            using var engine = new ExcelEngine();
            using var file = File.OpenRead(dialogs.SaveAnswer);
            var sheet = engine.Excel.Workbooks.Open(file).Worksheets[0];
            (sheet.Range[2, 1].Text, sheet.Range[3, 1].Text).Should().Be(("Mills Co", "Bakers Depot"));
            (sheet.Range[2, 5].Number, sheet.Range[2, 7].Number, sheet.Range[2, 7].NumberFormat).Should().Be((1250.5d, 10d, "#,##0 \"days\""));
        }
        finally
        {
            File.Delete(dialogs.SaveAnswer);
        }
    }
}
