using AwesomeAssertions;
using TinapayanRMS.PageScripts.Tests.Fixtures;

namespace TinapayanRMS.PageScripts.Tests;

/// <summary>
/// A MenuButton's list (app.js, Shared/MenuButton.razor): Syncfusion's dropdown moves through only the items it draws
/// itself, so the page's own keys move the cursor among the list's buttons, as the sign-in panel's databases need.
/// </summary>
[ClassDataSource<EdgeBrowser>(Shared = SharedType.PerTestSession)]
public sealed class MenuListKeysTests(EdgeBrowser edge)
{
    // As Syncfusion draws an open list from MenuButton's PopupContent: the list itself takes the cursor as Enter opens it.
    private const string Markup =
        """
        <div id="list" class="e-dropdown-popup e-popup-open" tabindex="0">
            <div class="drop-down-items">
                <button id="branch">branch_2</button>
                <button id="old" disabled>old</button>
                <button id="practice">practice</button>
                <button id="shop">shop</button>
            </div>
        </div>
        <button id="outside">outside</button>
        """;

    [Test]
    [Arguments(new[] { "ArrowDown" }, "branch")]
    [Arguments(new[] { "ArrowUp" }, "shop")]
    [Arguments(new[] { "ArrowDown", "ArrowDown" }, "practice")]
    [Arguments(new[] { "ArrowDown", "ArrowDown", "ArrowDown", "ArrowDown" }, "branch")]
    [Arguments(new[] { "ArrowDown", "ArrowUp" }, "shop")]
    [Arguments(new[] { "End" }, "shop")]
    [Arguments(new[] { "End", "Home" }, "branch")]
    public async Task The_arrows_Home_and_End_move_among_the_lists_buttons_going_round_past_a_disabled_one(string[] keys, string lands)
    {
        await using var page = await OpenAsync();
        await page.EvaluateAsync("document.getElementById('list').focus()");

        foreach (var key in keys)
        {
            await page.Keyboard.PressAsync(key);
        }

        (await page.EvaluateAsync<string>("document.activeElement.id")).Should().Be(lands);
        (await page.EvaluateAsync<string>("window.heard.join()")).Should().BeEmpty("a key that moved the cursor goes no further");
    }

    [Test]
    public async Task A_closed_list_and_a_button_outside_one_leave_the_keys_alone()
    {
        await using var page = await OpenAsync();
        await page.EvaluateAsync("document.getElementById('list').classList.remove('e-popup-open')");
        await page.EvaluateAsync("document.getElementById('branch').focus()");
        await page.Keyboard.PressAsync("ArrowDown");
        await page.EvaluateAsync("document.getElementById('outside').focus()");
        await page.Keyboard.PressAsync("End");

        (await page.EvaluateAsync<string>("document.activeElement.id")).Should().Be("outside");
        (await page.EvaluateAsync<string>("window.heard.join()")).Should().Be("ArrowDown,End");
    }

    private async Task<ScriptPage> OpenAsync()
    {
        var page = await ScriptPage.OpenAsync(edge, Markup);
        await page.EvaluateAsync("() => { window.heard = []; document.addEventListener('keydown', e => window.heard.push(e.key)); }");
        return page;
    }
}
