using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Components.Pages.Returns;
using TinapayanMMS.Components.Pages.StockControl;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.Presentation.StockControl;
using TinapayanMMS.Presentation.StockReturns;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.StockControl;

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
        Labels(view).Should().Equal("Insert Line", "Remove Line");
        view.FindAll(".header-card [data-title='Export to Excel']").Should().ContainSingle().Which.HasAttribute("disabled").Should().BeTrue("there is no line yet");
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
    public async Task A_transfers_header_has_its_day_and_where_its_lines_go_and_says_its_number_and_status()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var form = await NewFormAsync<StockTransfersState, StockTransferForm>(context, s => s.List.NewFormCommand);
        var view = Show<StockTransferFormView, StockTransferForm>(context, form);

        view.FindAll(".header-card label").Select(l => l.TextContent.Trim()).Should().Equal("Transferred", "From", "To");
        view.FindAll(".tabs-card label").Select(l => l.TextContent.Trim()).Should().Equal("Remarks");
        view.FindAll(".form-facts > span").Select(l => l.TextContent.Trim()).Should().Equal("Transfer #", "Given on posting", "Status", "Draft");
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
        Labels(view).Should().BeEmpty();
        view.FindAll(".header-card [data-title='Export to Excel']").Should().ContainSingle();
        await view.FindAll(".transfer-lines .sort-heading")[4].ClickAsync(new());
        view.FindAll(".transfer-lines tbody tr:not(.fill-row)").Select(r => (r.Children[1].TextContent.Trim(), r.Children[2].TextContent.Trim()))
            .Should().Equal(("Flour", "Warehouse/B2"), ("Yeast", "Warehouse/A1"));
    }

    [Test]
    public async Task A_count_sheet_is_typed_as_an_orders_lines_are_from_the_first_with_its_location_in_the_header()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var form = await NewFormAsync<CountSheetsState, CountSheetForm>(context, s => s.List.NewFormCommand);
        var view = Show<CountSheetFormView, CountSheetForm>(context, form);

        ShouldBeTypedAsAnOrders(view, ".count-lines");
        view.FindAll(".count-lines thead th").Select(h => h.TextContent.Trim()).Should().Equal("", "Item", "Place", "Expected", "Counted", "Difference", "Unit");
        view.FindAll(".header-card label").Select(l => l.TextContent.Trim()).Should().Equal("Counted", "Date Completed", "Location");
        view.FindAll(".tabs-card label").Select(l => l.TextContent.Trim()).Should().Equal("Remarks");
        view.FindAll(".header-card .command-label").Select(l => l.TextContent.Trim()).Should().Contain("Add by Location").And.NotContain("Start Count");
    }

    [Test]
    public async Task A_count_sheet_is_text_to_someone_who_may_not_type()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var form = await NewFormAsync<CountSheetsState, CountSheetForm>(context, s => s.List.NewFormCommand);
        form.Lines.Add(new CountSheetLineRow { Item = Yeast, Place = new StockAtPlace(1, 1, "Warehouse", "A1", 30m), Typed = 12m });
        context.SignedInAs(Viewer);

        var view = Show<CountSheetFormView, CountSheetForm>(context, form);

        view.FindAll(".count-lines input").Should().BeEmpty();
        view.FindAll("#cs-location").Should().BeEmpty();
        Labels(view).Should().BeEmpty();
        view.FindAll(".header-card [data-title='Export to Excel']").Should().ContainSingle();
        view.FindAll(".count-lines tbody tr:not(.fill-row) td").Select(c => c.TextContent.Trim()).Should().ContainInOrder("Yeast", "Warehouse/A1", "30", "12", "-18");
    }

    [Test]
    public async Task A_completed_sheet_is_text_with_Reopen_and_says_who_posted_it()
    {
        var day = new DateOnly(2026, 12, 28);
        IReadOnlyList<CountSheetSummary> sheets = [new(1, "CS-2026-0001", CountSheetStatus.Completed, day, null, null)];
        await using var context = AppServices.NewContext();
        context.Services.AddSingleton(StandInServer.Of<IStockControlQueries>(new StockControlChoices(
            [Yeast], [new(1, "kilogram", "kg")], [new(1, "Warehouse", true, ["A1"])], [new StockAtPlace(1, 1, "Warehouse", "A1", 4m)], AllowsNegativeStock: false)));
        context.Services.AddSingleton(StandInServer.Of<ICountSheetQueries>(sheets, new CountSheetDetail(
            1, "CS-2026-0001", CountSheetStatus.Completed, day, null, "Keeper", day.ToDateTime(new(9, 0)), "Ana Cruz", day.ToDateTime(new(17, 0)), null,
            [new(1, 1, "A1", 5m, 4m)], day, [new CountPosted(1, 1, "A1", -1m)])));
        context.RenderingAsTheWebView();
        context.SignedInAs(new(1, "keeper", "Keeper (test)", true, []));
        var state = context.Services.GetRequiredService<CountSheetsState>();
        await state.LoadCommand.ExecuteAsync();
        state.OpenRecord(1);
        for (var i = 0; i < 100 && !(state.Form!.AreDetailsReady && state.Form.EditingId == 1); i++)
        {
            await Task.Delay(20);
        }

        var view = Show<CountSheetFormView, CountSheetForm>(context, state.Form!);

        view.FindAll(".header-card .command-label").Select(l => l.TextContent.Trim()).Should().Contain("Reopen").And.NotContain("Complete");
        view.FindAll(".form-facts .form-label").Select(l => l.TextContent.Trim()).Should().Equal("Count #", "Status", "Started", "Posted", "Posted By");
        view.FindAll(".form-facts .fact-value").Select(l => l.TextContent.Trim()).Should().Equal(
            "CS-2026-0001", "Completed", "Dec 28, 2026 9:00 AM", "Dec 28, 2026 5:00 PM", "Ana Cruz");
        view.FindAll(".count-lines input").Should().BeEmpty();
    }

    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task A_sheet_counted_by_the_sack_has_a_loose_box_beside_its_sacks_and_a_total(bool bySack)
    {
        var day = new DateOnly(2026, 12, 28);
        IReadOnlyList<CountSheetSummary> sheets = [new(1, "CS-2026-0001", CountSheetStatus.InProgress, day, null, null)];
        await using var context = AppServices.NewContext();
        context.Services.AddSingleton(StandInServer.Of<IStockControlQueries>(new StockControlChoices(
            [Yeast, Flour], [new(1, "kilogram", "kg"), new(5, "sack", "sk")], [new(1, "Warehouse", true, ["A1"])],
            [new StockAtPlace(1, 1, "Warehouse", "A1", 4m), new StockAtPlace(2, 1, "Warehouse", "A1", 90m)], AllowsNegativeStock: false)));
        context.Services.AddSingleton(StandInServer.Of<ICountSheetQueries>(sheets, new CountSheetDetail(
            1, "CS-2026-0001", CountSheetStatus.InProgress, day, null, null, null, null, null, null,
            [
                new(1, 1, "A1", 4m, 4m),
                bySack ? new(2, 1, "A1", 90m, 82.5m, 5, 25m, 3m, 7.5m) : new(2, 1, "A1", 90m, 82.5m),
            ])));
        context.RenderingAsTheWebView();
        context.SignedInAs(new(1, "keeper", "Keeper (test)", true, []));
        var state = context.Services.GetRequiredService<CountSheetsState>();
        await state.LoadCommand.ExecuteAsync();
        state.OpenRecord(1);
        await Settled(state.Form!);

        var view = Show<CountSheetFormView, CountSheetForm>(context, state.Form!);

        view.FindAll(".count-lines thead th").Select(h => h.TextContent.Trim()).Should().Equal(bySack
            ? ["", "Item", "Place", "Expected", "Counted", "Loose", "Total", "Difference", "Unit"]
            : ["", "Item", "Place", "Expected", "Counted", "Difference", "Unit"]);
        var rows = view.FindAll(".count-lines tbody tr:not(.fill-row):not(.add-row)");
        rows.Select(r => r.QuerySelectorAll("input").Length).Should().Equal([3, bySack ? 4 : 3], "one counted in its standard unit has nothing loose");
        rows[1].Children[^2].TextContent.Trim().Should().Be("-7.5");

        static async Task Settled(CountSheetForm form)
        {
            for (var i = 0; i < 100 && !(form.AreDetailsReady && form.EditingId == 1); i++)
            {
                await Task.Delay(20);
            }

            form.Lines.Should().HaveCount(2);
        }
    }
}
