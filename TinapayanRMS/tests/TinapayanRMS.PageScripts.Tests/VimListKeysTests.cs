using AwesomeAssertions;
using TinapayanRMS.PageScripts.Tests.Fixtures;

namespace TinapayanRMS.PageScripts.Tests;

/// <summary>
/// The Vim keys in a list (vim.js): a table typed straight into (LineGrid's <c>.line-grid</c>), where j, k, h and l move
/// between its cells, o types a new line and dd removes one; a grid of rows to pick from (PickGrid, an <c>.e-grid</c>),
/// where j and k pick the next row; and the lists of records (FolderTree's <c>.folder-tree</c>), where each key presses
/// the arrow or the key it stands for, for the tree to answer.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class VimListKeysTests(EdgeBrowser edge)
{
    private const string LineGrid =
        """
        <span id="vim-mode" hidden></span>
        <div class="app-page">
            <input id="before" type="text">
            <table class="line-grid"><tbody>
                <tr><td><input id="r0c0" value="Flour"></td><td><input id="r0c1" value="500"></td></tr>
                <tr><td><input id="r1c0" value="Sugar"></td><td><input id="r1c1" value="100"></td></tr>
                <tr><td><input id="r2c0" value="Butter"></td><td><input id="r2c1" value="50"></td></tr>
                <tr class="add-row"><td><input id="new0"></td><td><input id="new1"></td></tr>
            </tbody></table>
            <button class="remove-line" id="remove">Remove</button>
            <input id="after" type="text">
        </div>
        """;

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

    // Batches' kit tables, one line group: a tick box and the Kit picker's look-alike on each line, and another table after.
    private const string KitTables =
        """
        <span id="vim-mode" hidden></span>
        <div class="app-page">
            <table class="line-grid" data-line-group="kits"><tbody>
                <tr><td><input type="checkbox" id="d0t"></td><td><input id="d0k" value="Dry"></td></tr>
                <tr><td><input type="checkbox" id="d1t"></td><td><input id="d1k" value="Dry"></td></tr>
            </tbody></table>
            <table class="line-grid" data-line-group="kits"><tbody>
                <tr><td><input type="checkbox" id="w0t"></td><td><input id="w0k" value="Wet"></td></tr>
            </tbody></table>
            <table class="line-grid" data-line-group="kits"><tbody>
                <tr><td><input type="checkbox" id="o0t"></td><td><input id="o0k"></td></tr>
                <tr><td><input type="checkbox" id="o1t"></td><td><input id="o1k"></td></tr>
            </tbody></table>
            <table class="line-grid"><tbody><tr><td><input id="other"></td></tr></tbody></table>
        </div>
        """;

    [Test]
    [Arguments("#d1k", "j", "w0k")]
    [Arguments("#d1k", "jj", "o0k")]
    [Arguments("#w0k", "k", "d1k")]
    [Arguments("#o0k", "kk", "d1k")]
    [Arguments("#w0k", "G", "o1k")]
    [Arguments("#o1k", "gg", "d0k")]
    [Arguments("#o1k", "j", "o1k")]
    public async Task In_a_line_group_j_and_k_run_on_from_table_to_table_keeping_the_column(string from, string keys, string landsOn)
    {
        await using var page = await OpenAsync(KitTables);
        await StopTypingInAsync(page, from);

        await page.Keyboard.TypeAsync(keys);

        (await page.FocusedIdAsync()).Should().Be(landsOn, "the group's last line is as far as j goes: the table after isn't in it");
    }

    [Test]
    public async Task A_line_drawn_afresh_in_another_table_gets_back_a_cursor_the_page_was_left_with()
    {
        await using var page = await OpenAsync(KitTables);
        await StopTypingInAsync(page, "#d1k");
        // As a move takes the line's row away, the cursor in it with it.
        await page.EvaluateAsync("() => document.activeElement.blur()");

        await page.EvaluateAsync("() => tinapayan.regainLine('tr:has(#w0t)')");

        (await page.FocusedIdAsync()).Should().Be("w0t", "the line's first control");
        (await ModeAsync(page)).Should().Be("NORMAL");
        await page.Keyboard.TypeAsync("j");
        (await page.FocusedIdAsync()).Should().Be("o0t", "j goes on from there");
    }

    [Test]
    public async Task A_cursor_the_user_put_elsewhere_stays()
    {
        await using var page = await OpenAsync(KitTables);
        await StopTypingInAsync(page, "#d0k");

        await page.EvaluateAsync("() => tinapayan.regainLine('tr:has(#w0t)')");

        (await page.FocusedIdAsync()).Should().Be("d0k");
    }
    [Test]
    public async Task Space_ticks_a_lines_box()
    {
        await using var page = await OpenAsync(KitTables);
        await StopTypingInAsync(page, "#d0k");
        await page.Keyboard.TypeAsync("h");
        (await page.FocusedIdAsync()).Should().Be("d0t");

        await page.Keyboard.PressAsync(" ");

        (await page.EvaluateAsync<bool>("document.getElementById('d0t').checked")).Should().BeTrue();
        (await ModeAsync(page)).Should().Be("NORMAL");
    }

    [Test]
    public async Task In_a_list_of_rows_to_pick_j_goes_down_its_pick_buttons_and_Enter_picks()
    {
        await using var page = await OpenAsync(
            """
            <span id="vim-mode" hidden></span>
            <table class="line-grid"><tbody>
                <tr data-name="Sweet Dough"><td><button type="button" class="row-pick" id="b0">Sweet Dough</button></td><td>8</td></tr>
                <tr data-name="Ube Dough"><td><button type="button" class="row-pick" id="b1">Ube Dough</button></td><td>3</td></tr>
            </tbody></table>
            """);
        // As Batches' rows pick their batch when clicked, the button's click reaching them.
        await page.EvaluateAsync("() => document.querySelectorAll('tr').forEach(row => row.addEventListener('click', () => window.picked = row.dataset.name))");
        await page.Page.FocusAsync("#b0");

        await page.Keyboard.TypeAsync("j");
        await page.Keyboard.PressAsync("Enter");

        (await page.FocusedIdAsync()).Should().Be("b1");
        (await page.EvaluateAsync<string>("window.picked")).Should().Be("Ube Dough");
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
