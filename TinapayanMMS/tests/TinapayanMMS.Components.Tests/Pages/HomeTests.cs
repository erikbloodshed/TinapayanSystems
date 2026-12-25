using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.Components.Layout;
using TinapayanMMS.Components.Pages;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Reports;

namespace TinapayanMMS.Components.Tests.Pages;

/// <summary>Home: its shortcuts, and what's waiting, each for whoever may see it.</summary>
public class HomeTests
{
    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.Now);

    [Test]
    public async Task It_lists_the_items_low_on_stock_and_the_orders_to_receive_the_soonest_first_a_late_one_marked()
    {
        await using var context = NewContext();

        var home = context.Render<Home>();

        await home.WaitForAssertionAsync(() => home.FindAll(".home-low-stock tbody a").Select(a => (a.TextContent, a.GetAttribute("href"))).Should().Equal(("Flour", "items/4")));
        home.FindAll(".home-to-receive tbody a").Select(a => (a.TextContent, a.GetAttribute("href"))).Should().Equal(
            [("PO-3", "purchase-orders/3"), ("PO-2", "purchase-orders/2"), ("PO-1", "purchase-orders/1")], "one with no expected day comes last, and one all in isn't there");
        home.FindAll(".home-late").Should().ContainSingle();
    }

    [Test]
    public async Task A_shortcut_does_what_its_Menu_entry_does()
    {
        await using var context = NewContext();
        var home = context.Render<Home>();
        await home.WaitForAssertionAsync(() => home.FindAll(".home-low-stock tbody a").Should().HaveCount(1));

        await home.FindAll(".home-shortcut").Single(s => s.TextContent.Trim() == "Reorder Stock").ClickAsync(new());

        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/reorder-stock");
    }

    [Test]
    public async Task An_order_clicked_takes_the_tab_of_the_Home_its_on()
    {
        await using var context = NewContext();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("home");
        var workspace = context.Services.GetRequiredService<WorkspaceState>();
        var home = context.Render<Home>();
        await home.WaitForAssertionAsync(() => home.FindAll(".home-to-receive tbody a").Should().HaveCount(3));

        // The page's link does the move, which here is only told of.
        await home.Find(".home-to-receive tbody a").ClickAsync(new());
        await home.InvokeAsync(() => navigation.NavigateTo("purchase-orders/3"));

        workspace.Tabs.Should().ContainSingle().Which.Screen.Address.Should().Be("purchase-orders");
    }

    [Test]
    public async Task A_user_sees_only_what_their_rights_let_them()
    {
        await using var context = NewContext().SignedInAs(new SignedInUser(2, "line", "Line Lead", false, [new(AccessArea.MaterialTransfers, true, true)]));

        var home = context.Render<Home>();

        home.FindAll(".home-shortcut").Select(s => s.TextContent.Trim()).Should().Equal("Material Transfers");
        home.FindAll(".home-tables > section").Should().BeEmpty();
    }

    [Test]
    public async Task It_follows_the_users_rights_as_they_change()
    {
        await using var context = NewContext();
        var home = context.Render<Home>();
        await home.WaitForAssertionAsync(() => home.FindAll(".home-to-receive tbody a").Should().HaveCount(3));

        context.SignedInAs(new SignedInUser(1, "admin", "Admin (test)", false, [new(AccessArea.Reports, true, false)]));

        await home.WaitForAssertionAsync(() => home.FindAll(".home-shortcut").Select(s => s.TextContent.Trim()).Should().Equal("Stock on Hand"));
        home.FindAll(".home-to-receive").Should().BeEmpty();
        home.FindAll(".home-low-stock").Should().HaveCount(1);
        await home.WaitForAssertionAsync(() => home.Find(".home-low-stock tbody").TextContent.Should().Contain("Flour"));
        home.FindAll(".home-low-stock tbody a").Should().BeEmpty("its item is a screen they may not see");
    }

    private static BunitContext NewContext()
    {
        var context = AppServices.NewContext();
        context.Services.AddSingleton(StandInServer.Of<IReportQueries>(
            (object)new LowStockRow[] { new(4, "Flour", "Dry", 5m, 0m, 80m, 100m, "kg", "Mills Co") }));
        context.Services.AddSingleton(StandInServer.Of<IPurchaseOrderQueries>((object)new PurchaseOrderSummary[]
        {
            Order(1, PurchaseOrderStatus.Placed, null), Order(2, PurchaseOrderStatus.Placed, Today), Order(3, PurchaseOrderStatus.PartlyReceived, Today.AddDays(-1)),
            Order(4, PurchaseOrderStatus.PartlyReceived, Today) with { AllIn = true }, Order(5, PurchaseOrderStatus.Cancelled, Today),
        }));
        return context.RenderingAsTheWebView();
    }

    private static PurchaseOrderSummary Order(int id, PurchaseOrderStatus status, DateOnly? expected) =>
        new(id, $"PO-{id}", status, Today.AddDays(-3), 1, "Mills Co", expected, 1, null);
}
