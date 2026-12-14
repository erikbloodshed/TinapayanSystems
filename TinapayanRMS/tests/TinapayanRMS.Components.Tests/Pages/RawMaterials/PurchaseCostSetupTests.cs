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
