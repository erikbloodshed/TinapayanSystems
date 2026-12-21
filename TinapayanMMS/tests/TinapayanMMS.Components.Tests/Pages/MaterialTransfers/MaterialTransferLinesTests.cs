using System.Globalization;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Syncfusion.XlsIO;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Testing.Components;
using TinapayanMMS.Components.Pages.MaterialTransfers;
using TinapayanMMS.Components.Shared;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Presentation.MaterialTransfers;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Components.Tests.Pages.MaterialTransfers;

/// <summary>A material transfer's lines: boxes while it takes typing, and while it doesn't, text to read, sorted by a click on a heading; Excel under them.</summary>
public class MaterialTransferLinesTests
{
    private static readonly SignedInUser Viewer = new(2, "viewer", "Viewer (test)", false, []);
    private static readonly UnitOfMeasureDetail Bag = new(1, "bag", "bg");

    private static TransferLineRow Line(int id, string name, decimal quantity, int day) => new()
    {
        Item = new ReceivingItemChoice(id, name, true, null, "", 1, null, null, null, null, true), Unit = Bag, Quantity = quantity, IssuedOn = new DateOnly(2026, 12, day),
    };

    private static async Task<MaterialTransferForm> NewTransferAsync(BunitContext context, params TransferLineRow[] lines)
    {
        var transfers = context.Services.GetRequiredService<MaterialTransfersState>();
        await transfers.List.NewFormCommand.ExecuteAsync();
        var form = transfers.Form!;
        foreach (var line in lines)
        {
            form.Lines.Add(line);
        }

        return form;
    }

    private static string[] Column(IRenderedComponent<MaterialTransferFormView> view, int at) =>
        [.. view.FindAll(".material-lines tbody tr:not(.add-row, .fill-row)").Select(row => row.Children[at].TextContent.Trim())];

    [Test]
    public async Task Its_lines_are_typed_into_with_empty_rows_to_the_foot()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var form = await NewTransferAsync(context, Line(1, "Yeast", 12m, 3), Line(2, "Flour", 2m, 1));

        var view = context.Render<MaterialTransferFormView>(p => p.Add(v => v.Form, form));

        view.FindAll(".material-lines .sort-heading").Should().BeEmpty("its lines are saved in their order");
        view.FindAll(".material-lines tbody tr")[0].QuerySelectorAll("input").Should().NotBeEmpty();
        view.FindAll(".material-lines tr.add-row").Should().ContainSingle();
        view.FindAll(".material-lines tr.fill-row").Should().ContainSingle();
        view.FindAll(".remove-line").Should().ContainSingle();
    }

    [Test]
    public async Task They_are_text_sorted_by_a_heading_to_someone_who_may_not_type()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var form = await NewTransferAsync(context, Line(1, "Yeast", 12m, 3), Line(2, "Flour", 2m, 1), Line(3, "Salt", 100m, 2));
        context.SignedInAs(Viewer);

        var view = context.Render<MaterialTransferFormView>(p => p.Add(v => v.Form, form));

        view.FindAll(".material-lines input").Should().BeEmpty();
        view.FindAll(".remove-line").Should().BeEmpty();
        view.FindAll(".material-lines tr.add-row").Should().ContainSingle().Which.HasAttribute("inert").Should().BeTrue();
        Column(view, 5).Should().Equal(form.Lines.Select(l => l.IssuedOn!.Value.ToString(DateField.Format, CultureInfo.CurrentCulture)));
        await view.FindAll(".material-lines .sort-heading")[1].ClickAsync(new());
        Column(view, 1).Should().Equal(["Flour", "Yeast", "Salt"], "by the quantity: 2, 12, 100");
    }

    [Test]
    public async Task Excel_saves_its_lines_and_waits_for_one()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var dialogs = (FakeFileDialogs)context.Services.GetRequiredService<IFileDialogs>();
        dialogs.SaveAnswer = Path.Combine(Path.GetTempPath(), $"mms-transfer-{Guid.NewGuid():N}.xlsx");
        var form = await NewTransferAsync(context);
        var view = context.Render<MaterialTransferFormView>(p => p.Add(v => v.Form, form));
        AngleSharp.Dom.IElement Excel() => view.FindComponent<ExportTableButton>().Find("button");
        Excel().HasAttribute("disabled").Should().BeTrue();

        await view.InvokeAsync(() =>
        {
            form.Lines.Add(Line(1, "Yeast", 12.5m, 3));
            form.Lines.Add(new TransferLineRow());
            form.Lines.Add(Line(2, "Flour", 2m, 1));
        });
        view.Render();
        try
        {
            await Excel().ClickAsync(new());

            dialogs.SavesAsked.Select(s => s.FileName).Should().Equal($"New transfer Lines {DateTime.Today:yyyy-MM-dd}.xlsx");
            using var engine = new ExcelEngine();
            using var file = File.OpenRead(dialogs.SaveAnswer);
            var sheet = engine.Excel.Workbooks.Open(file).Worksheets[0];
            (sheet.Range[2, 1].Text, sheet.Range[3, 1].Text).Should().Be(("Yeast", "Flour"), "the blank line between them stays out");
            (sheet.Range[2, 2].Number, sheet.Range[2, 3].Text, sheet.Range[2, 5].DateTime).Should().Be((12.5d, "bg", new DateTime(2026, 12, 3)));
        }
        finally
        {
            File.Delete(dialogs.SaveAnswer);
        }
    }
}
