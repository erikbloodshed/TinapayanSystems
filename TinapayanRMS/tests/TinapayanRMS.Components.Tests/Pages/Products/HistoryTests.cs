using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Components.Pages.Products;
using TinapayanRMS.Components.Tests.Fixtures;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Products;

namespace TinapayanRMS.Components.Tests.Pages.Products;

/// <summary>A product's versions, as History's table draws them.</summary>
public class HistoryTests
{
    [Test]
    public async Task A_note_is_typed_into_its_version_and_kept_as_its_cell_is_left()
    {
        await using var context = AppServices.NewContext();
        var form = context.Services.GetRequiredService<ProductsState>().Form!;
        List<string?> kept = [];
        foreach (var number in new[] { 2, 1 })
        {
            form.VersionHistory.Rows.Add(new ProductVersionRow(
                new ProductVersion { Id = number, Number = number, SavedAt = new DateTime(2026, 12, number) }, new ProductVersionContent(), (row, _) => kept.Add(row.Note)));
        }

        var history = context.Render<History>(parameters => parameters.Add(p => p.State, form));

        history.FindAll(".history-table tbody tr").Select(row => row.ClassList.Contains("fill-row") ? "fill" : row.Children[0].TextContent.Trim())
            .Should().Equal(["2", "1", "fill"], "a version is made by Save, so there is no add row");
        history.FindAll(".history-table input").Should().HaveCount(2, "only the notes are typed");

        await history.FindAll(".history-table tbody tr")[1].ClickAsync(new());

        form.VersionHistory.SelectedRow!.Number.Should().Be(1);

        await history.FindAll(".history-table input")[1].InputAsync(new() { Value = " Less sugar " });
        kept.Should().BeEmpty("it is still being typed");
        await history.FindAll(".history-table input")[1].BlurAsync(new());

        kept.Should().Equal("Less sugar");
    }
}
