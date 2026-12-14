using AwesomeAssertions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Components.Web;
using TinapayanMMS.Components.Layout;
using Tinapayan.Shared.Components.Settings;
using TinapayanMMS.Components.Pages.Settings;
using TinapayanMMS.Components.Tests.Fixtures;

namespace TinapayanMMS.Components.Tests.Layout;

/// <summary>ActivityBar: the screens' icons down the window's left edge, the one showing marked, and Settings' gear at the foot.</summary>
public class ActivityBarTests
{
    private static string?[] Marked(IRenderedComponent<ActivityBar> bar) =>
        [.. bar.FindAll(".activity-item.active").Select(link => link.GetAttribute("aria-label"))];

    [Test]
    public async Task It_has_the_screens_then_Settings_at_the_foot()
    {
        await using var context = AppServices.NewContext();

        var bar = context.Render<ActivityBar>();

        bar.FindAll(".activity-item").Select(link => link.GetAttribute("aria-label")).Should().Equal(
            "Items", "Suppliers", "Purchase Orders", "Receiving", "Requisitions", "Returns", "Stock Control", "Reports", "Settings");
        bar.FindAll(".activity-item").Select(link => link.GetAttribute("data-title")).Should().Equal(
            ["Items", "Suppliers", "Purchase Orders", "Receiving", "Requisitions", "Returns", "Stock Control", "Reports", "Settings"],
            "the tooltip shows each icon's name from its data-title");
        bar.FindAll(".activity-item[title]").Should().BeEmpty("a title would bring up the browser's own tooltip as well");
        bar.Find(".activity-fill + .activity-item").TagName.Should().Be("BUTTON",
            "Settings is on its own at the foot, under the space that pushes it down, and is no screen but a dialog's button");
    }

    [Test]
    public async Task The_gear_opens_Settings_over_the_screen_showing_which_stays_marked()
    {
        await using var context = AppServices.NewContext();
        context.Services.GetRequiredService<NavigationManager>().NavigateTo("items/42");
        var bar = context.Render<ActivityBar>();

        await bar.Find("button.activity-item[aria-label='Settings']").ClickAsync(new MouseEventArgs());

        context.Services.GetRequiredService<SettingsSections>().Showing.Should().Be(SettingsPages.StockAndPurchasing);
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().EndWith("/items/42", "the screen under it stays as it was");
        Marked(bar).Should().Equal("Items");
    }

    [Test]
    public async Task The_screen_in_the_address_is_marked_a_records_included()
    {
        await using var context = AppServices.NewContext();
        var navigation = context.Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("items/42");

        var bar = context.Render<ActivityBar>();

        Marked(bar).Should().Equal("Items");

        await bar.InvokeAsync(() => navigation.NavigateTo("reports"));

        await bar.WaitForAssertionAsync(() => Marked(bar).Should().Equal("Reports"));
    }

    [Test]
    public async Task Locked_it_takes_no_click()
    {
        await using var context = AppServices.NewContext();

        var bar = context.Render<ActivityBar>(parameters => parameters.Add(b => b.Locked, true));

        bar.Find(".activity-bar-host").HasAttribute("inert").Should().BeTrue();
    }

    [Test]
    public async Task A_user_sees_only_the_screens_their_rights_let_them_see()
    {
        await using var context = AppServices.NewContext().SignedInAs(new TinapayanMMS.UseCases.Accounts.SignedInUser(
            2, "line", "Line Lead", false,
            [new(TinapayanMMS.Domain.Enums.AccessArea.Requisitions, true, true, false), new(TinapayanMMS.Domain.Enums.AccessArea.Items, true, false, false)]));

        var bar = context.Render<ActivityBar>();

        bar.FindAll(".activity-item").Select(link => link.GetAttribute("aria-label")).Should().Equal("Items", "Requisitions", "Settings");
    }
}
