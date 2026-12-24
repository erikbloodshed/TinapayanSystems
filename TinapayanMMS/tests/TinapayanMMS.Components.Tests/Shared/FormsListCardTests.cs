using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.Components.Shared;
using TinapayanMMS.Components.Tests.Fixtures;
using TinapayanMMS.Presentation.Forms;
using TinapayanMMS.Presentation.MaterialTransfers;

namespace TinapayanMMS.Components.Tests.Shared;

/// <summary>The forms' lists' table: its columns, the arrow on the one it's sorted by, and a row's cells under them.</summary>
public class FormsListCardTests
{
    [Test]
    public async Task The_forms_are_listed_by_number_status_and_date_and_a_header_sorts_them()
    {
        await using var context = AppServices.NewContext().RenderingAsTheWebView();
        var list = context.Services.GetRequiredService<MaterialTransfersState>().List;
        await list.NewFormCommand.ExecuteAsync();
        var card = context.Render<FormsListCard>(p => p.Add(c => c.List, list).Add(c => c.Title, "Material Transfers").Add(c => c.CanEdit, true));
        string[] Heads() => [.. card.FindAll(".sheet-head .col-head").Select(h => h.TextContent.Trim())];

        Heads().Should().Equal("Number", "Status", "Date▾");
        card.Find(".tree-row").Children.Skip(1).Select(c => c.TextContent.Trim()).Should().Equal("New transfer", "Not saved yet", "");

        await card.FindAll(".sheet-head .col-head")[0].ClickAsync(new());
        (list.SortedBy, list.IsReversed).Should().Be((FormsColumn.Number, false));
        Heads().Should().Equal("Number▴", "Status", "Date");
    }
}
