using AwesomeAssertions;
using Microsoft.Playwright;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// Where the cursor goes in a table typed into (app.js). A line just inserted takes it in its first cell (focusLineCell),
/// counted among the table's lines: a row drawn above them (LineGrid's Leading) is a row of the table, not a line. A click
/// on a closed row (LineGrid's empty rows under the one typing goes to, inert) puts it in the first cell of that row,
/// marked next-input: no row is passed by, as in inFlow. In a table whose rows are picked, a click puts it on the row, with
/// Shift too.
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

    // As LineGrid draws a purchase order's lines: the add row takes typing (next-input), the empty rows under it are closed.
    private const string Adding =
        """
        <table class="line-grid typed-into"><tbody>
            <tr><td class="row-header"></td><td><input id="flour" value="Flour"></td><td><input id="flour-qty" value="2"></td></tr>
            <tr class="add-row next-input"><td class="row-header"></td><td><input id="add-item"></td><td><input id="add-qty"></td></tr>
            <tr class="add-row" inert><td class="row-header"></td><td><input id="closed-item"></td><td><input id="closed-qty"></td></tr>
            <tr class="add-row" inert><td class="row-header"></td><td><input id="last-item"></td><td><input id="last-qty"></td></tr>
        </tbody></table>
        """;

    // A line given its quantity before its item: the add rows wait on it, closed, and typing goes to its first cell next.
    private const string Waiting =
        """
        <table class="line-grid typed-into"><tbody>
            <tr><td class="row-header"></td><td><input id="flour" value="Flour"></td><td><input id="flour-qty" value="2"></td></tr>
            <tr class="next-input"><td class="row-header"></td><td><input id="sugar"></td><td><input id="sugar-qty" value="5"></td></tr>
            <tr class="add-row" inert><td class="row-header"></td><td><input id="closed-item"></td><td><input id="closed-qty"></td></tr>
            <tr class="add-row" inert><td class="row-header"></td><td><input id="last-item"></td><td><input id="last-qty"></td></tr>
        </tbody></table>
        """;

    // A table only to read where several rows can be picked (LineGrid's SelectedItems).
    private const string Picking =
        """
        <table class="line-grid picks-several"><tbody>
            <tr id="butter" tabindex="-1"><td>Butter</td><td>120.00</td></tr>
            <tr id="eggs" tabindex="-1"><td>Eggs</td><td>8.50</td></tr>
            <tr id="flour" tabindex="-1"><td>Flour</td><td>45.00</td></tr>
        </tbody></table>
        """;

    [Test]
    public async Task The_second_line_is_counted_after_the_rows_above_the_lines()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Markup);

        await page.Page.EvaluateAsync("tinapayan.focusLineCell('lines', 1)");

        (await page.Page.EvaluateAsync<string>("document.activeElement.id")).Should().Be("sugar");
    }

    // By the mouse at the cell's middle: a click on an inert row goes to what's under it, the table, which Playwright's own
    // click would refuse as covered.
    [Test]
    [Arguments("#closed-qty")]
    [Arguments("#last-item")]
    public async Task A_click_on_a_closed_row_puts_the_cursor_in_the_add_row(string clicked)
    {
        await using var page = await ScriptPage.OpenAsync(edge, Adding);
        var (x, y) = await page.MiddleOfAsync(clicked);

        await page.Page.Mouse.ClickAsync(x, y);

        (await page.FocusedIdAsync()).Should().Be("add-item");
    }

    [Test]
    public async Task A_click_on_a_closed_row_while_a_line_waits_for_its_item_puts_the_cursor_in_that_lines_first_cell()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Waiting);
        var (x, y) = await page.MiddleOfAsync("#closed-qty");

        await page.Page.Mouse.ClickAsync(x, y);

        (await page.FocusedIdAsync()).Should().Be("sugar");
    }

    /// <summary>The rows from the last one clicked are picked by it, and the text there would be selected as well.</summary>
    [Test]
    public async Task A_click_with_Shift_where_several_rows_are_picked_selects_no_text()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Picking);
        await page.EvaluateAsync("() => { window.shifted = 0; document.addEventListener('click', event => window.shifted += event.shiftKey ? 1 : 0); }");

        await page.Page.ClickAsync("#butter td");
        await page.Page.ClickAsync("#flour td", new() { Modifiers = [KeyboardModifier.Shift] });

        (await page.EvaluateAsync<string>("getSelection().toString()")).Should().BeEmpty();
        (await page.FocusedIdAsync()).Should().Be("flour");
        (await page.EvaluateAsync<int>("window.shifted")).Should().Be(1, "the table hears the click as any other");
    }

    // A list to pick one record from (LineGrid's picks-one), in a box that shows two of its rows under the headings.
    private const string PickingOne =
        """
        <div id="box" style="height: 72px; overflow: auto; scroll-padding-top: 24px">
            <table class="line-grid picks-one"><thead style="position: sticky; top: 0"><tr style="height: 24px"><th>Taken</th></tr></thead><tbody>
                <tr id="first" tabindex="0" style="height: 24px"><td>Jan 3</td></tr>
                <tr id="second" tabindex="-1" style="height: 24px"><td>Jan 2</td></tr>
                <tr id="third" tabindex="-1" style="height: 24px"><td>Jan 1</td></tr>
                <tr class="fill-row" inert aria-hidden="true"><td></td></tr>
            </tbody></table>
        </div>
        """;

    [Test]
    [Arguments("ArrowDown", "second")]
    [Arguments("ArrowDown ArrowDown ArrowDown", "third")]
    [Arguments("ArrowDown ArrowUp ArrowUp", "first")]
    [Arguments("End", "third")]
    [Arguments("End Home", "first")]
    public async Task The_arrow_keys_go_from_row_to_row_of_a_list_to_pick_from(string keys, string landsOn)
    {
        await using var page = await ScriptPage.OpenAsync(edge, PickingOne);
        await page.Page.Keyboard.PressAsync("Tab");
        (await page.FocusedIdAsync()).Should().Be("first", "Tab comes to the list");

        foreach (var key in keys.Split(' '))
        {
            await page.Page.Keyboard.PressAsync(key);
        }

        (await page.FocusedIdAsync()).Should().Be(landsOn);
        (await page.EvaluateAsync<bool>(
            """
            () => {
                const row = document.activeElement.getBoundingClientRect(), box = document.getElementById("box").getBoundingClientRect();
                return row.top >= box.top + 23 && row.bottom <= box.bottom + 1;
            }
            """)).Should().BeTrue("the row is in view, clear of the headings");
    }

    [Test]
    public async Task The_arrow_keys_are_left_alone_in_a_table_that_isnt_a_list_to_pick_from()
    {
        await using var page = await ScriptPage.OpenAsync(edge, Picking);
        await page.Page.ClickAsync("#butter td");

        await page.Page.Keyboard.PressAsync("ArrowDown");

        (await page.FocusedIdAsync()).Should().Be("butter");
    }

    [Test]
    [Arguments("#flour-qty")]
    [Arguments("#add-qty")]
    public async Task A_click_on_a_row_that_takes_typing_stays_where_it_lands(string clicked)
    {
        await using var page = await ScriptPage.OpenAsync(edge, Adding);
        var (x, y) = await page.MiddleOfAsync(clicked);

        await page.Page.Mouse.ClickAsync(x, y);

        (await page.FocusedIdAsync()).Should().Be(clicked.TrimStart('#'));
    }
}
