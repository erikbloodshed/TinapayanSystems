using System.Globalization;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.Controls;
using TinapayanMMS.Components.Pages.PurchaseOrders;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Purchasing;

namespace TinapayanMMS.Components.Tests.Pages.PurchaseOrders;

/// <summary>Reorder Stock's table: a tick and a quantity to type on each item due, and text to read for someone who can't make orders.</summary>
public class ReorderStockTests
{
    private static readonly ReorderLine[] Due =
    [
        new(1, "Flour", 1250.5m, 0m, 2000m, "kg", 2, "sk", 25m, 40m, 1, "Mills Co", 1120.5m),
        new(2, "Yeast", 1m, 2m, 5m, "kg", 1, "kg", 1m, 6m, null, null, null),
    ];

    private static BunitContext NewContext(ReorderLine[]? due = null)
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton(StandInServer.Of<IPurchaseOrderQueries>((object)(due ?? Due)));
        return context.RenderingAsTheWebView();
    }

    private static async Task<(IRenderedComponent<ReorderStock> Page, List<AngleSharp.Dom.IElement> Rows)> ShowAsync(BunitContext context)
    {
        var page = context.Render<ReorderStock>();
        await page.WaitForAssertionAsync(() => page.FindAll(".reorder-lines tbody tr:not(.fill-row)").Should().HaveCount(2));
        return (page, [.. page.FindAll(".reorder-lines tbody tr:not(.fill-row)")]);
    }

    private static string Shown(decimal value, string format = "#,0.####") => value.ToString(format, CultureInfo.CurrentCulture);

    [Test]
    public async Task Each_item_due_has_its_figures_a_tick_and_a_quantity_to_type()
    {
        await using var context = NewContext();
        var (page, rows) = await ShowAsync(context);

        page.FindAll(".reorder-lines th").Select(th => th.TextContent).Should().Equal("", "Item", "On Hand", "On Order", "Reorder Point", "Order", "Unit", "Supplier", "Unit Price");
        page.FindAll(".reorder-lines .sort-heading").Should().BeEmpty("a row stays put while its quantity is typed");
        rows[0].Children.Select(cell => cell.TextContent.Trim()).Should().Equal(
            "", "Flour", $"{Shown(1250.5m)} kg", "0 kg", $"{Shown(2000m)} kg", "", "sk", "Mills Co", Shown(1120.5m, "#,0.00##"));
        rows[0].QuerySelector(".number-field input")!.GetAttribute("value").Should().Be("40");
        page.FindAll(".reorder-lines tr.fill-row").Should().ContainSingle("empty rows go on to the card's foot");
        page.FindAll(".reorder-lines tr.add-row").Should().BeEmpty();
    }

    [Test]
    public async Task What_is_unticked_or_typed_is_the_rows_and_an_item_with_no_supplier_cannot_be_ticked()
    {
        await using var context = NewContext();
        var (page, rows) = await ShowAsync(context);
        var state = context.Services.GetRequiredService<PurchaseOrdersState>().Reorder;
        AngleSharp.Dom.IElement Make() => page.Find(".lines-footer button");
        Make().HasAttribute("disabled").Should().BeFalse();

        rows[1].QuerySelector("input[type=checkbox]")!.HasAttribute("disabled").Should().BeTrue();
        rows[1].TextContent.Should().Contain("No supplier");
        await page.InvokeAsync(() => page.FindAll(".reorder-lines .number-field input")[0].InputAsync(new() { Value = "12" }));
        await page.InvokeAsync(() => page.FindAll(".reorder-lines tbody input[type=checkbox]")[0].ClickAsync(new()));

        state.Rows.Select(r => (r.IsPicked, r.Quantity)).Should().Equal((false, 12m), (false, 6m));
        Make().HasAttribute("disabled").Should().BeTrue("nothing is selected");
    }

    /// <summary>Another PC's receipt or transfer has the items read again, often while someone types a quantity.</summary>
    [Test]
    public async Task An_item_whose_figures_change_meanwhile_keeps_its_box_with_the_cursor_in_it()
    {
        ReorderLine[] due = [.. Due];
        await using var context = NewContext(due);
        var (page, _) = await ShowAsync(context);
        var box = page.FindComponents<NumberField<decimal?>>()[0].Instance;

        due[0] = due[0] with { OnHand = 1000m, Suggested = 50m };
        await page.InvokeAsync(() => context.Services.GetRequiredService<PurchaseOrdersState>().Reorder.LoadCommand.ExecuteAsync());

        await page.WaitForAssertionAsync(() => page.FindAll(".reorder-lines tbody tr")[0].Children[2].TextContent.Trim().Should().Be($"{Shown(1000m)} kg"));
        page.FindAll(".reorder-lines .number-field input")[0].GetAttribute("value").Should().Be("50", "nothing was typed over the suggestion");
        page.FindComponents<NumberField<decimal?>>()[0].Instance.Should().BeSameAs(box);
    }

    /// <summary>12 sacks aren't 12 kg: left in its box, what was typed would be taken for the new unit's as the cursor leaves it.</summary>
    [Test]
    public async Task An_item_purchased_in_another_unit_meanwhile_drops_the_quantity_typed_with_its_box()
    {
        ReorderLine[] due = [.. Due];
        await using var context = NewContext(due);
        var (page, _) = await ShowAsync(context);
        var state = context.Services.GetRequiredService<PurchaseOrdersState>().Reorder;
        var box = page.FindComponents<NumberField<decimal?>>()[0].Instance;
        await page.InvokeAsync(() => page.FindAll(".reorder-lines .number-field input")[0].FocusAsync(new()));
        await page.InvokeAsync(() => page.FindAll(".reorder-lines .number-field input")[0].InputAsync(new() { Value = "12" }));
        state.Rows[0].IsPicked = false;

        due[0] = due[0] with { UnitId = 1, Unit = "kg", UnitFactor = 1m, Suggested = 1000m };
        await page.InvokeAsync(() => state.LoadCommand.ExecuteAsync());

        await page.WaitForAssertionAsync(() => page.FindAll(".reorder-lines .number-field input")[0].GetAttribute("value").Should().Be(Shown(1000m)));
        page.FindComponents<NumberField<decimal?>>()[0].Instance.Should().NotBeSameAs(box);
        state.Rows[0].Should().Match<ReorderRow>(r => !r.IsPicked && r.Quantity == 1000m);
    }

    [Test]
    public async Task Someone_who_cannot_make_orders_reads_it()
    {
        await using var context = NewContext().SignedInAs(new SignedInUser(2, "viewer", "Viewer", false, [new(AccessArea.PurchaseOrders, true, false)]));
        var (page, rows) = await ShowAsync(context);

        page.FindAll(".reorder-lines input").Should().BeEmpty();
        page.FindAll(".lines-footer").Should().BeEmpty();
        rows[0].Children.Select(cell => cell.TextContent.Trim()).Should().Equal(
            "Flour", $"{Shown(1250.5m)} kg", "0 kg", $"{Shown(2000m)} kg", "40", "sk", "Mills Co", Shown(1120.5m, "#,0.00##"));
    }
}
