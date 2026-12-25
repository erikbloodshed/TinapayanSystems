using AwesomeAssertions;
using Tinapayan.Shared.PageScripts.Tests.Fixtures;

namespace Tinapayan.Shared.PageScripts.Tests;

/// <summary>
/// The Vim keys in a list (vim.js): a table typed straight into (LineGrid's <c>.line-grid</c>), where j, k, h and l move
/// between its cells, passing its closed rows by, o types in the row typing goes to next and dd removes a line; a grid of
/// rows to pick from (PickGrid, an <c>.e-grid</c>),
/// where j and k pick the next row; and the lists of records (FolderTree's <c>.folder-tree</c>), where each key presses
/// the arrow or the key it stands for, for the tree to answer.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class VimListKeysTests(EdgeBrowser edge)
{
    // The add row is the one typing goes to next (next-input); the empty rows under it are closed (inert) till it's a line.
    private const string LineGrid =
        """
        <span id="vim-mode" hidden></span>
        <div class="app-page">
            <input id="before" type="text">
            <table class="line-grid typed-into"><tbody>
                <tr><td><input id="r0c0" value="Flour"></td><td><input id="r0c1" value="500"></td></tr>
                <tr><td><input id="r1c0" value="Sugar"></td><td><input id="r1c1" value="100"></td></tr>
                <tr><td><input id="r2c0" value="Butter"></td><td><input id="r2c1" value="50"></td></tr>
                <tr class="add-row next-input"><td><input id="new0"></td><td><input id="new1"></td></tr>
                <tr class="add-row" inert><td><input id="closed0"></td><td><input id="closed1"></td></tr>
                <tr class="add-row" inert><td><input id="last0"></td><td><input id="last1"></td></tr>
            </tbody></table>
            <button class="remove-line" id="remove">Remove</button>
            <input id="after" type="text">
        </div>
        """;

    // A line given its quantity before its item: the add rows wait on it, closed, and typing goes to its first cell next.
    private const string Waiting =
        """
        <span id="vim-mode" hidden></span>
        <div class="app-page">
            <table class="line-grid typed-into"><tbody>
                <tr><td><input id="r0c0" value="Flour"></td><td><input id="r0c1" value="500"></td></tr>
                <tr class="next-input"><td><input id="r1c0"></td><td><input id="r1c1" value="100"></td></tr>
                <tr class="add-row" inert><td><input id="new0"></td><td><input id="new1"></td></tr>
                <tr class="add-row" inert><td><input id="last0"></td><td><input id="last1"></td></tr>
            </tbody></table>
        </div>
        """;

    // A grid of 500 rows that draws 40 of them at a time, a moment after it's scrolled, forgetting the row picked (Syncfusion's
    // EnableVirtualization, with no key column).
    private const string DrawnInView =
        """
        <span id="vim-mode" hidden></span>
        <div class="app-page"><div class="e-grid"><div class="e-gridcontent">
            <div class="e-content" style="height: 240px; overflow-y: auto">
                <div class="e-virtualtable" style="height: 12000px; position: relative">
                    <table style="position: absolute; border-spacing: 0"><tbody></tbody></table>
                </div>
            </div>
        </div></div></div>
        """;

    private const string DrawsItsBlocks =
        """
        () => {
            const content = document.querySelector(".e-content"), table = content.querySelector("table"), body = table.tBodies[0];
            body.innerHTML = '<tr class="e-row" style="height: 24px"><td class="e-rowcell" tabindex="-1" style="padding: 0"></td></tr>'.repeat(40);
            let first = -1;
            const draw = () => {
                const from = Math.min(Math.max(Math.floor(content.scrollTop / 24 / 20) * 20 - 10, 0), 460);
                if (from === first) { return; }
                first = from;
                table.style.top = `${from * 24}px`;
                [...body.rows].forEach((row, i) => {
                    row.setAttribute("aria-rowindex", from + i + 1);
                    row.removeAttribute("aria-selected");
                    row.cells[0].textContent = from + i + 1;
                });
            };
            draw();
            content.addEventListener("scroll", () => setTimeout(draw, 80));
            body.addEventListener("click", e => {
                body.querySelectorAll("[aria-selected]").forEach(row => row.removeAttribute("aria-selected"));
                e.target.closest("tr").setAttribute("aria-selected", "true");
            });
            body.querySelector("td").click();
            body.querySelector("td").focus();
        }
        """;

    [Test]
    [Arguments("G", 0, "500")]
    [Arguments("j", 120, "121")]
    [Arguments("Gk", 0, "499")]
    [Arguments("Ggg", 0, "1")]
    public async Task In_a_grid_that_draws_the_rows_in_view_the_keys_go_by_the_whole_list(string keys, int times, string picks)
    {
        await using var page = await OpenAsync(DrawnInView);
        await page.EvaluateAsync($"({DrawsItsBlocks})()");

        await page.Keyboard.TypeAsync(times == 0 ? keys : string.Concat(Enumerable.Repeat(keys, times)), new() { Delay = 15 });

        await page.Page.WaitForFunctionAsync("number => document.querySelector('tr[aria-selected]')?.getAttribute('aria-rowindex') === number", picks);
        await page.Page.WaitForTimeoutAsync(800);
        (await page.EvaluateAsync<string>("document.querySelector('tr[aria-selected]')?.getAttribute('aria-rowindex')")).Should().Be(picks, "no block drawn later forgets it");
        (await page.EvaluateAsync<bool>(
            "(() => { const r = document.querySelector('tr[aria-selected]').getBoundingClientRect(), v = document.querySelector('.e-content').getBoundingClientRect(); return r.top >= v.top - 1 && r.bottom <= v.bottom + 1; })()"))
            .Should().BeTrue("it's in view");
    }

    [Test]
    [Arguments("j", "r2c1")]
    [Arguments("k", "r0c1")]
    [Arguments("h", "r1c0")]
    [Arguments("gg", "r0c1")]
    [Arguments("G", "new1")]
    [Arguments("0", "r1c0")]
    [Arguments("J", "remove")]
    [Arguments("K", "before")]
    public async Task In_a_table_the_keys_move_between_its_cells_keeping_the_column(string keys, string landsOn)
    {
        await using var page = await OpenAsync(LineGrid);
        await StopTypingInAsync(page, "#r1c1");

        await page.Keyboard.TypeAsync(keys);

        (await page.FocusedIdAsync()).Should().Be(landsOn);
        (await ModeAsync(page)).Should().Be("NORMAL");
    }

    [Test]
    public async Task o_types_a_new_line_in_the_empty_row_at_the_bottom()
    {
        await using var page = await OpenAsync(LineGrid);
        await StopTypingInAsync(page, "#r0c1");

        await page.Keyboard.TypeAsync("o");
        await page.Keyboard.TypeAsync("Eggs");

        (await page.ValueOfAsync("#new0")).Should().Be("Eggs");
        (await ModeAsync(page)).Should().Be("INSERT");
    }

    /// <summary>
    /// While a line waits for what opens the add row under it (a purchase order's, its item), o types in that line's first
    /// cell, where a click on a closed row puts the cursor too: typing goes there next.
    /// </summary>
    [Test]
    public async Task o_types_in_the_first_cell_of_the_line_the_add_rows_wait_on()
    {
        await using var page = await OpenAsync(Waiting);
        await StopTypingInAsync(page, "#r0c1");

        await page.Keyboard.TypeAsync("o");
        await page.Keyboard.TypeAsync("Eggs");

        (await page.ValueOfAsync("#r1c0")).Should().Be("Eggs");
        (await ModeAsync(page)).Should().Be("INSERT");
    }

    /// <summary>
    /// The empty rows under the add row are closed (LineGrid's, inert), and the cursor can't go into one: G goes to the
    /// add row or the line it waits on, not the last empty row, and k from the button under the table comes back to the
    /// add row. Sent into a closed row, the cursor stayed where it was.
    /// </summary>
    [Test]
    [Arguments(false, "#r0c1", "G", "new1")]
    [Arguments(true, "#r0c0", "G", "r1c0")]
    [Arguments(false, "#remove", "k", "new1")]
    public async Task The_keys_pass_the_closed_rows_by(bool waiting, string from, string keys, string landsOn)
    {
        await using var page = await OpenAsync(waiting ? Waiting : LineGrid);
        await page.Page.ClickAsync(from);
        await page.Keyboard.PressAsync("Escape");

        await page.Keyboard.TypeAsync(keys);

        (await page.FocusedIdAsync()).Should().Be(landsOn);
        (await ModeAsync(page)).Should().Be("NORMAL");
    }

    [Test]
    public async Task dd_removes_the_line_with_the_cursor_by_the_tables_Remove()
    {
        await using var page = await OpenAsync(LineGrid);
        await page.EvaluateAsync("() => { window.removed = 0; document.getElementById('remove').addEventListener('click', () => window.removed++); }");
        await StopTypingInAsync(page, "#r1c0");

        await page.Keyboard.TypeAsync("dd");

        (await page.EvaluateAsync<int>("window.removed")).Should().Be(1);
    }

    [Test]
    public async Task dd_in_the_empty_row_removes_nothing()
    {
        await using var page = await OpenAsync(LineGrid);
        await page.EvaluateAsync("() => { window.removed = 0; document.getElementById('remove').addEventListener('click', () => window.removed++); }");
        await StopTypingInAsync(page, "#new0");

        await page.Keyboard.TypeAsync("dd");

        (await page.EvaluateAsync<int>("window.removed")).Should().Be(0);
    }

    [Test]
    [Arguments("j", 2)]
    [Arguments("k", 0)]
    [Arguments("G", 3)]
    [Arguments("gg", 0)]
    public async Task In_a_grid_to_pick_from_the_keys_pick_another_row(string keys, int picked)
    {
        await using var page = await OpenAsync(
            """
            <span id="vim-mode" hidden></span>
            <div class="e-grid"><div class="e-gridcontent"><table><tbody>
                <tr class="e-row"><td class="e-rowcell" tabindex="0">Pandesal</td></tr>
                <tr class="e-row" aria-selected="true"><td class="e-rowcell" tabindex="0" id="picked">Monay</td></tr>
                <tr class="e-row"><td class="e-rowcell" tabindex="0">Ensaymada</td></tr>
                <tr class="e-row"><td class="e-rowcell" tabindex="0">Ube Roll</td></tr>
            </tbody></table></div></div>
            """);
        // As the grid picks a row when a cell is clicked.
        await page.EvaluateAsync(
            """
            () => document.querySelectorAll(".e-rowcell").forEach(cell => cell.addEventListener("click", () => {
                document.querySelectorAll(".e-row").forEach(row => row.removeAttribute("aria-selected"));
                cell.parentElement.setAttribute("aria-selected", "true");
            }))
            """);
        await page.Page.FocusAsync("#picked");

        await page.Keyboard.TypeAsync(keys);

        (await page.EvaluateAsync<int>("[...document.querySelectorAll('.e-row')].findIndex(row => row.getAttribute('aria-selected') === 'true')")).Should().Be(picked);
    }

    [Test]
    public async Task In_a_list_of_records_each_key_presses_the_key_it_stands_for()
    {
        await using var page = await OpenAsync(
            """
            <span id="vim-mode" hidden></span>
            <div class="folder-tree" id="tree" tabindex="0"><div class="tree-row">Breads</div></div>
            """);
        await page.EvaluateAsync("() => { window.pressed = []; document.getElementById('tree').addEventListener('keydown', event => { if (!event.isTrusted) window.pressed.push(event.key); }); }");
        await page.Page.FocusAsync("#tree");

        await page.Keyboard.TypeAsync("jklggGodd");
        await page.Keyboard.PressAsync("r");

        (await page.EvaluateAsync<string[]>("window.pressed")).Should().Equal("ArrowDown", "ArrowUp", "ArrowRight", "Home", "End", "Enter", "Delete", "F2");
    }

    private async Task<ScriptPage> OpenAsync(string markup)
    {
        var page = await ScriptPage.OpenAsync(edge, markup);
        await page.EnableVimKeysAsync();
        return page;
    }

    private static async Task StopTypingInAsync(ScriptPage page, string selector)
    {
        await page.Page.ClickAsync(selector);
        await page.Keyboard.PressAsync("Escape");
        (await ModeAsync(page)).Should().Be("NORMAL");
    }

    private static Task<string> ModeAsync(ScriptPage page) => page.EvaluateAsync<string>("document.getElementById('vim-mode').textContent");
}
