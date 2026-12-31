using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.Components.Pages.RawMaterials;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Presentation.RawMaterials;

namespace TinapayanRMS.Components.Tests.Pages.RawMaterials;

/// <summary>Purchase Cost Setup's table of prices, as it's drawn.</summary>
public class PurchaseCostSetupTests
{
    [Test]
    public async Task Empty_rows_go_on_to_the_cards_foot_under_one_that_takes_typing()
    {
        await using var context = AppServices.NewContext();
        var form = context.Services.GetRequiredService<RawMaterialsState>().Form!;
        form.PurchaseCost.BrandPriceRows.Add(new BrandPriceRow(form.PurchaseCost) { Brand = "Family" });

        var setup = context.Render<PurchaseCostSetup>(parameters => parameters.Add(p => p.State, form));

        setup.FindAll(".brand-prices thead th").Select(heading => heading.TextContent.Trim())
            .Should().Equal("", "Brand", "Pack", "Contents", "UoM", "Purchase Price", "Unit Price", "Buffer %");
        setup.FindAll(".brand-prices tbody tr").Select(row => row.ClassList.Contains("fill-row") ? "fill" : row.ClassList.Contains("add-row") ? "add" : "line")
            .Should().Equal("line", "add", "fill");
        setup.Find(".brand-prices tr.add-row").HasAttribute("inert").Should().BeFalse("the first empty row takes typing");
    }

    [Test]
    public async Task A_pack_that_holds_one_of_itself_has_no_unit_to_pick()
    {
        await using var context = AppServices.NewContext();
        var form = context.Services.GetRequiredService<RawMaterialsState>().Form!;
        form.PurchaseCost.BrandPriceRows.Add(new BrandPriceRow(form.PurchaseCost) { PackKey = PurchaseUnitChoice.BaseUnitKey });
        form.PurchaseCost.BrandPriceRows.Add(new BrandPriceRow(form.PurchaseCost) { Brand = "Family" });

        var setup = context.Render<PurchaseCostSetup>(parameters => parameters.Add(p => p.State, form));

        // The row header, Brand, Pack and Contents come before it.
        setup.FindAll(".brand-prices tbody tr:not(.fill-row)").Select(row => row.Children[4].QuerySelector("input") is not null)
            .Should().Equal([false, true, true], "only the base unit's contents are fixed");
    }

    [Test]
    public async Task The_MMS_cell_says_Match_only_in_a_row_with_something_typed_in_it()
    {
        await using var context = AppServices.NewContext();
        var form = context.Services.GetRequiredService<RawMaterialsState>().Form!;
        var prices = form.PurchaseCost;
        // A matched price shows the MMS column on a PC that isn't connected.
        prices.BrandPriceRows.Add(new BrandPriceRow(prices) { Mms = new MmsMatch(5, 1, "Flour, Swan", "kg", 1000m, false) });
        prices.BrandPriceRows.Add(new BrandPriceRow(prices) { Brand = "Family" });
        prices.BrandPriceRows.Add(new BrandPriceRow(prices));

        var setup = context.Render<PurchaseCostSetup>(parameters => parameters.Add(p => p.State, form));

        setup.FindAll(".mms-cell").Select(cell => cell.TextContent.Trim())
            .Should().Equal(["Flour, Swan", "Match…", "", ""], "an inserted blank row and the add row have nothing in them to match");
    }
}
