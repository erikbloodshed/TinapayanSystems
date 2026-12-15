using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// A line just inserted takes the cursor in its first cell (app.js's focusLineCell), counted among the table's lines: a
/// line's box under it (LineGrid's Detail) is a row of the table, not a line.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class LineFocusTests(EdgeBrowser edge)
{
    private const string Markup =
        """
        <table id="lines"><tbody>
            <tr><td class="row-header"></td><td><input id="flour" type="text" value="Flour"></td></tr>
            <tr class="line-detail"><td class="row-header"></td><td colspan="999"><input id="lot" type="text" value="L1"></td></tr>
            <tr><td class="row-header"></td><td><input id="sugar" type="text" value="Sugar"></td></tr>
        </tbody></table>
        """;

    [Test]
    public async Task The_second_line_is_the_one_after_the_first_lines_box()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);

        await page.Page.EvaluateAsync("tinapayan.focusLineCell('lines', 1)");

        (await page.Page.EvaluateAsync<string>("document.activeElement.id")).Should().Be("sugar");
    }
}
