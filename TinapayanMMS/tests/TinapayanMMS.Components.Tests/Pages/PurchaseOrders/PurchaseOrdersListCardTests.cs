using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.Components.Pages.PurchaseOrders;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Presentation.Purchasing;

namespace TinapayanMMS.Components.Tests.Pages.PurchaseOrders;

/// <summary>The Purchase Orders list's table: its columns, the arrow on the one it's sorted by, and a row's cells under them.</summary>
public class PurchaseOrdersListCardTests
{
    [Test]
    public async Task The_orders_are_listed_by_number_status_and_date_created_and_a_header_sorts_them()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var list = context.Services.GetRequiredService<PurchaseOrdersState>().List;
        await list.NewFormCommand.ExecuteAsync();
        var card = context.Render<PurchaseOrdersListCard>(p => p.Add(c => c.List, list).Add(c => c.CanEdit, true));
        string[] Heads() => [.. card.FindAll(".sheet-head .col-head").Select(h => h.TextContent.Trim())];

        Heads().Should().Equal("PO Number", "Status", "Date Created▾");
        card.Find(".tree-row").Children.Skip(1).Select(c => c.TextContent.Trim()).Should().Equal("New order", "Not saved yet", "");

        await card.FindAll(".sheet-head .col-head")[0].ClickAsync(new());
        (list.SortedBy, list.IsReversed).Should().Be((PurchaseOrdersColumn.Number, false));
        Heads().Should().Equal("PO Number▴", "Status", "Date Created");
    }
}
