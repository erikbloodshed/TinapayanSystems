using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Components.Pages.Returns;
using TinapayanMMS.Components.Pages.StockControl;
using TinapayanMMS.Components.Shared;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.Presentation.StockControl;
using TinapayanMMS.Presentation.StockReturns;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.Components.Tests.Pages.StockControl;

/// <summary>Stock Control's and Returns' lines tables, as a purchase order's: empty rows to the foot of the card, Insert Line and Remove Line, Excel, and text to read for one who may not type.</summary>
public class StockLinesTests
{
    private static readonly SignedInUser Viewer = new(2, "viewer", "Viewer (test)", false, []);
    private static readonly ReceivingItemChoice Yeast = new(1, "Yeast", true, null, "", 1, null, null, null, null, true);
    private static readonly ReceivingItemChoice Flour = new(2, "Flour", true, null, "", 1, null, null, null, null, true);

    private static async Task<TForm> NewFormAsync<TState, TForm>(BunitContext context, Func<TState, ScreenCommand> newForm)
        where TState : RecordViewState<TForm>
        where TForm : ScreenState, ITabForm, IDisposable
    {
        var state = context.Services.GetRequiredService<TState>();
        await newForm(state).ExecuteAsync();
        return state.Form!;
    }

    private static IRenderedComponent<TView> Show<TView, TForm>(BunitContext context, TForm form)
        where TView : IComponent =>
        context.Render<TView>(p => p.TryAdd("Form", form));

    private static string[] Labels<TView>(IRenderedComponent<TView> view)
        where TView : IComponent => [.. view.FindAll(".lines-footer button").Select(b => b.TextContent.Trim())];

    private static void ShouldBeTypedAsAnOrders<TView>(IRenderedComponent<TView> view, string lines)
        where TView : IComponent
    {
        view.FindAll($".tab-card-fill > {lines} tr.fill-row").Should().ContainSingle("empty rows go to the foot of the card");
        view.FindAll($"{lines} tr.add-row").Should().ContainSingle().Which.HasAttribute("inert").Should().BeFalse();
        Labels(view).Should().Equal("Insert Line", "Remove Line", "Excel");
    }

    [Test]
    public async Task Wastage_is_typed_as_an_orders_lines_are()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var form = await NewFormAsync<WastageState, StockAdjustmentForm>(context, s => s.List.NewFormCommand);
        ShouldBeTypedAsAnOrders(Show<StockAdjustmentFormView, StockAdjustmentForm>(context, form), ".wastage-lines");
    }

    [Test]
    public async Task An_adjustment_is_typed_as_an_orders_lines_are()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var form = await NewFormAsync<AdjustmentsState, StockAdjustmentForm>(context, s => s.List.NewFormCommand);
        ShouldBeTypedAsAnOrders(Show<StockAdjustmentFormView, StockAdjustmentForm>(context, form), ".adjustment-lines");
    }

    [Test]
    public async Task A_return_is_typed_as_an_orders_lines_are()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var form = await NewFormAsync<StockReturnsState, StockReturnForm>(context, s => s.List.NewFormCommand);
        ShouldBeTypedAsAnOrders(Show<StockReturnFormView, StockReturnForm>(context, form), ".return-lines");
    }

    [Test]
    public async Task A_transfers_next_row_waits_for_the_item_above_it_and_Insert_Line_puts_one_in_above_the_line_picked()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var form = await NewFormAsync<StockTransfersState, StockTransferForm>(context, s => s.List.NewFormCommand);
        var view = Show<StockTransferFormView, StockTransferForm>(context, form);
        ShouldBeTypedAsAnOrders(view, ".transfer-lines");

        await view.InvokeAsync(() =>
        {
            form.Lines.Add(new StockTransferLineRow { Item = Yeast, Quantity = 2m });
            form.Lines.Add(new StockTransferLineRow { Quantity = 1m });
            form.SelectedLine = form.Lines[1];
        });
        view.Render();
        view.Find(".transfer-lines tr.add-row").HasAttribute("inert").Should().BeTrue("the line above it has no item yet");

        await view.FindAll(".lines-footer button")[0].ClickAsync(new());
        form.Lines.Select(l => l.Quantity).Should().Equal(2m, null, 1m);
        form.SelectedLine.Should().BeSameAs(form.Lines[1]);
    }

    [Test]
    public async Task A_transfer_is_text_sorted_by_a_heading_to_someone_who_may_not_type()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var form = await NewFormAsync<StockTransfersState, StockTransferForm>(context, s => s.List.NewFormCommand);
        form.Lines.Add(new StockTransferLineRow { Item = Yeast, Place = new StockAtPlace(1, 1, "Warehouse", "A1", 30m), Quantity = 12m });
        form.Lines.Add(new StockTransferLineRow { Item = Flour, Place = new StockAtPlace(2, 1, "Warehouse", "B2", 5m), Quantity = 2m });
        context.SignedInAs(Viewer);

        var view = Show<StockTransferFormView, StockTransferForm>(context, form);

        view.FindAll(".transfer-lines input").Should().BeEmpty();
        view.FindAll(".transfer-lines tr.add-row").Should().BeEmpty();
        view.FindAll(".transfer-lines tr.fill-row").Should().ContainSingle();
        Labels(view).Should().Equal("Excel");
        await view.FindAll(".transfer-lines .sort-heading")[4].ClickAsync(new());
        view.FindAll(".transfer-lines tbody tr:not(.fill-row)").Select(r => (r.Children[1].TextContent.Trim(), r.Children[2].TextContent.Trim()))
            .Should().Equal(("Flour", "Warehouse/B2"), ("Yeast", "Warehouse/A1"));
    }

    [Test]
    public async Task A_count_sheet_has_empty_rows_but_none_to_type_in()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var form = await NewFormAsync<CountSheetsState, CountSheetForm>(context, s => s.List.NewFormCommand);
        var view = Show<CountSheetFormView, CountSheetForm>(context, form);

        view.FindAll(".tab-card-fill > .count-lines tr.fill-row").Should().ContainSingle();
        view.FindAll(".count-lines tr.add-row").Should().BeEmpty("its lines come from Add by Item and Add by Location");
        Labels(view).Should().Equal("Remove Line", "Excel");
        view.FindComponent<ExportTableButton>().Find("button").HasAttribute("disabled").Should().BeTrue();
    }
}
