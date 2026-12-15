using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// A line just inserted takes the cursor in its first cell (app.js's focusLineCell), counted among the table's lines: a
/// row drawn above them (LineGrid's Leading) is a row of the table, not a line.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class LineFocusTests(EdgeBrowser edge)
{
    private const string Markup =
        """
        <table id="lines"><tbody>
            <tr class="line-fixed"><td class="row-header"></td><td><input id="received" type="text" value="Salt"></td></tr>
            <tr><td class="row-header"></td><td><input id="flour" type="text" value="Flour"></td></tr>
            <tr><td class="row-header"></td><td><input id="sugar" type="text" value="Sugar"></td></tr>
        </tbody></table>
        """;

    [Test]
    public async Task The_second_line_is_counted_after_the_rows_above_the_lines()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);

        await page.Page.EvaluateAsync("tinapayan.focusLineCell('lines', 1)");

        (await page.Page.EvaluateAsync<string>("document.activeElement.id")).Should().Be("sugar");
    }
}
