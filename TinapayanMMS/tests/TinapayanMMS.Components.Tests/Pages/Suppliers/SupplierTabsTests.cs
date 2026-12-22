using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.Components.Pages.Suppliers;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Suppliers;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.Components.Tests.Pages.Suppliers;

/// <summary>A supplier's Supplier's Products and Order History tabs: tables to read, each row opening its item or its order.</summary>
public class SupplierTabsTests
{
    [Test]
    public async Task Products_link_each_item_and_leave_a_price_not_known_empty()
    {
        await using var context = AppServices.NewContext();
        var state = context.Services.GetRequiredService<SuppliersState>();
        state.Products.ReplaceWith([new SupplierCatalogLine(4, "Flour", "MC-1", 1250m, "sk", new DateOnly(2026, 12, 22), VatType.Inclusive), new SupplierCatalogLine(5, "Yeast", null, null, "kg")]);

        var tab = context.Render<SupplierProducts>(p => p.Add(t => t.State, state));

        tab.FindAll("tbody a").Select(a => (a.TextContent, a.GetAttribute("href"))).Should().Equal(("Flour", "items/4"), ("Yeast", "items/5"));
        tab.FindAll("tbody tr:not(.fill-row)")[0].Children[4].TextContent.Trim().Should().Be("VAT Inclusive");
        tab.FindAll("tbody tr:not(.fill-row)")[1].Children.Select(c => c.TextContent.Trim()).Should().Equal("Yeast", "", "", "kg", "", "");
    }

    [Test]
    public async Task Order_history_links_each_order_and_says_when_the_user_may_not_see_them()
    {
        await using var context = AppServices.NewContext();
        var state = context.Services.GetRequiredService<SuppliersState>();
        state.Orders.ReplaceWith([new SupplierOrder(7, "PO-2026-0001", new DateOnly(2026, 12, 10), null, "Completed", 100m, 5000m), new SupplierOrder(8, null, new DateOnly(2026, 12, 11), null, "Open", 0m, 10m)]);

        var tab = context.Render<SupplierOrderHistory>(p => p.Add(t => t.State, state).Add(t => t.CanViewOrders, true));
        tab.FindAll("tbody a").Select(a => (a.TextContent, a.GetAttribute("href"))).Should().Equal(("PO-2026-0001", "purchase-orders/7"), ("Draft", "purchase-orders/8"));

        state.Orders.ReplaceWith([]);
        tab.Render(p => p.Add(t => t.CanViewOrders, false));
        tab.Find(".caption").TextContent.Should().Contain("Purchase Orders right");
    }
}
