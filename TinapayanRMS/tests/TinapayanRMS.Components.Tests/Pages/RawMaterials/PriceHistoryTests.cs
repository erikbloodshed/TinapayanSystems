using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.Components.Pages.RawMaterials;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.RawMaterials;

namespace TinapayanRMS.Components.Tests.Pages.RawMaterials;

/// <summary>Raw Materials' Price History tab: a table only to read, whose picked line is the one Delete Price takes.</summary>
public class PriceHistoryTests
{
    [Test]
    public async Task It_lists_the_prices_over_empty_rows_and_Delete_Price_takes_the_one_picked()
    {
        await using var context = AppServices.NewContext();
        var form = context.Services.GetRequiredService<RawMaterialsState>().Form!;
        var flour = new RawMaterial { Name = "Flour" };
        form.PriceLog.Show(flour,
        [
            new RawMaterialPriceHistory { Id = 2, Date = new DateOnly(2026, 12, 3), Brand = "Family", BaseUnitsPerPack = 1000m, Price = 1250.5m },
            new RawMaterialPriceHistory { Id = 1, Date = new DateOnly(2026, 11, 20), Price = 45m },
        ]);

        var tab = context.Render<PriceHistory>(parameters => parameters.Add(p => p.State, form));

        tab.FindAll("thead th").Select(heading => heading.TextContent.Trim()).Should().Equal("Date", "Brand", "Pack", "Price", "Cost / Base Unit");
        tab.FindAll("tbody tr").Select(row => row.ClassList.Contains("fill-row") ? "fill" : "line").Should().Equal("line", "line", "fill");
        var figures = tab.FindAll("tbody tr")[0].Children.Select(cell => cell.TextContent.Trim()).ToList();
        (figures[0], figures[1], figures[3], figures[4]).Should().Be(("Dec 3, 2026", "Family", "1,250.50", "1.2505"));
        form.PriceLog.DeleteCommand.CanExecute().Should().BeFalse("none is picked");

        await tab.FindAll("tbody tr")[1].Children[0].ClickAsync(new());

        form.PriceLog.SelectedEntry!.Entry.Id.Should().Be(1);
        form.PriceLog.DeleteCommand.CanExecute().Should().BeTrue();
    }
}
