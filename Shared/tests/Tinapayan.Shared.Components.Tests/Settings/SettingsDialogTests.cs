using AwesomeAssertions;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Components.App;
using Tinapayan.Shared.Components.Controls;
using Tinapayan.Shared.Components.Settings;
using Tinapayan.Shared.Components.Tests.Fixtures;
using Tinapayan.Shared.Presentation.Screens;

namespace Tinapayan.Shared.Components.Tests.Settings;

/// <summary>
/// The Settings dialog (SettingsDialog over SettingsSections): an entry a subject down the left, its pages as tabs beside them; a
/// page with unsaved changes asks before it's left, however it's left; its ✕ or a move to another address closes it, unless a
/// page is at work; and the screens under it are told once its page has gone.
/// </summary>
public sealed class SettingsDialogTests : IAsyncDisposable
{
    private readonly BunitContext _context = AppServices.NewContext();
    private readonly Busy _busy = new();
    private readonly SignedIn _signedIn = new();
    private readonly RatesState _rates = new();
    private readonly SettingsSections _sections;
    private readonly Confirmations _questions;
    private readonly IRenderedComponent<SettingsDialog> _dialog;

    public SettingsDialogTests()
    {
        _context.Services.AddSingleton(_signedIn);
        _context.Services.AddSettingsDialog(TestPages.All);
        _context.Services.AddScoped(_ => _rates);
        _context.Services.AddScoped<IBusyWork>(_ => _busy);
        _context.RenderingAsTheWebView();
        _sections = _context.Services.GetRequiredService<SettingsSections>();
        _questions = _context.Services.GetRequiredService<Confirmations>();
        _dialog = _context.Render<SettingsDialog>();
    }

    public ValueTask DisposeAsync() => _context.DisposeAsync();

    [Test]
    public async Task It_lists_an_entry_a_subject_and_shows_the_one_picked_under_its_heading()
    {
        await _dialog.InvokeAsync(() => _sections.Open());

        await _dialog.WaitForAssertionAsync(() => _dialog.Find(".settings-tab.active").TextContent.Should().Be("Rates"));
        _dialog.FindAll(".settings-tab").Select(line => line.TextContent).Should().Equal("Rates", "Units", "Reset");
        _dialog.FindAll(".settings-tab .bi-calculator").Should().ContainSingle("an entry has its group's icon");
        _dialog.FindAll(".settings-page-tab").Should().BeEmpty("an entry of one page has no tabs");
        _dialog.Find(".settings-reach").TextContent.Should().Be("Only you, on this computer");
        _dialog.Find(".settings-tab.clears-data").TextContent.Should().Be("Reset");

        await PickAsync("Units");

        await _dialog.WaitForAssertionAsync(() => _dialog.FindAll(".settings-tab-page .plain").Should().ContainSingle());
        _dialog.Find(".settings-page-name").TextContent.Should().Be("Units");
        _dialog.Find(".settings-page-header").TextContent.Should().NotContain("What things are measured in.", "a page's sentence is only for the search");
        _dialog.FindAll(".settings-reach").Should().BeEmpty("a page for everyone needn't say so");
    }

    [Test]
    public async Task An_entry_of_more_than_one_page_has_them_as_tabs_and_opens_on_the_first()
    {
        _signedIn.IsAdministrator = true;
        await _dialog.InvokeAsync(() => _sections.Open());

        await PickAsync("Data");

        await _dialog.WaitForAssertionAsync(() => Tabs().Should().Equal("Users", "Wipe"));
        _sections.Showing.Should().Be(TestPages.Users);
        _dialog.Find(".settings-page-name").TextContent.Should().Be("Data");
        _dialog.Find(".settings-page-tab.clears-data").TextContent.Should().Be("Wipe");

        await _dialog.Find(".settings-page-tab.clears-data").ClickAsync(new MouseEventArgs());
        _sections.Showing.Should().Be(TestPages.Reset);
        await _dialog.WaitForAssertionAsync(() => _dialog.Find(".settings-page-tab.active").TextContent.Should().Be("Wipe"));
        _dialog.Find(".settings-tab.active").TextContent.Should().Be("Data");

        await PickAsync("Data");
        _sections.Showing.Should().Be(TestPages.Reset, "the entry showing stays on its tab");

        string[] Tabs() => [.. _dialog.FindAll(".settings-page-tab").Select(tab => tab.TextContent)];
    }

    [Test]
    public async Task Search_says_which_entry_a_tab_found_by_its_name_is_in()
    {
        _signedIn.IsAdministrator = true;
        await _dialog.InvokeAsync(() => _sections.Open());

        await (await _dialog.WaitForElementAsync(".settings-search input")).InputAsync("reset");

        _dialog.Find(".settings-tab").FirstElementChild!.FirstChild!.TextContent.Should().Be("Reset");
        _dialog.Find(".settings-found").TextContent.Should().Be("Data");
    }

    // The Vim keys' gt and gT click these: a page's tab isn't on the page while another entry shows.
    [Test]
    public async Task Its_hidden_buttons_step_to_the_next_page_and_back()
    {
        await _dialog.InvokeAsync(() => _sections.Open());
        await _dialog.WaitForElementAsync(".settings-step-on");

        await _dialog.Find(".settings-step-on").ClickAsync(new MouseEventArgs());
        _sections.Showing.Should().Be(TestPages.Units);

        await _dialog.Find(".settings-step-back").ClickAsync(new MouseEventArgs());
        _sections.Showing.Should().Be(TestPages.Rates);
    }

    [Test]
    public async Task Search_lists_whats_found_with_what_it_was_found_by_and_Enter_opens_the_first()
    {
        await _dialog.InvokeAsync(() => _sections.OpenAsync(TestPages.Units));
        var search = await _dialog.WaitForElementAsync(".settings-search input");

        await search.InputAsync("wastage");

        _dialog.FindAll(".settings-tab").Should().ContainSingle();
        _dialog.Find(".settings-found").TextContent.Should().Be("Wastage %");

        await search.KeyDownAsync(new KeyboardEventArgs { Key = "Enter" });
        _sections.Showing.Should().Be(TestPages.Rates);

        await _dialog.Find(".settings-search input").InputAsync("nothing like it");
        _dialog.FindAll(".settings-tab").Should().BeEmpty();
        _dialog.Find(".settings-none-found").TextContent.Should().Contain("No matches.");
    }

    [Test]
    public async Task Save_and_Discard_show_only_once_something_has_changed()
    {
        await OpenRatesAsync();
        Buttons().Should().Equal(("Discard", false), ("Save", false));
        OutOfSight().Should().BeTrue();

        await TypeAsync("15");

        Buttons().Should().Equal(("Discard", true), ("Save", true));
        OutOfSight().Should().BeFalse();
        await _dialog.FindAll(".settings-save-bar button")[1].ClickAsync(new MouseEventArgs());
        _rates.Saved.Should().Be("15");
        Buttons().Should().Equal(("Discard", false), ("Save", false));
        OutOfSight().Should().BeTrue();

        bool OutOfSight() => _dialog.FindAll(".settings-save-bar.nothing-to-save").Count > 0;
        (string, bool)[] Buttons() => [.. _dialog.FindAll(".settings-save-bar button").Select(b => (b.TextContent.Trim(), !b.HasAttribute("disabled")))];
    }

    [Test]
    [Arguments(UnsavedChangesAnswer.Save, "Units", "15", "15")]
    [Arguments(UnsavedChangesAnswer.DontSave, "Units", "12", "12")]
    [Arguments(UnsavedChangesAnswer.Cancel, "Rates", "12", "15")]
    public async Task Another_page_picked_with_changes_unsaved_asks_first(UnsavedChangesAnswer answer, string showing, string saved, string typed)
    {
        await OpenRatesAsync();
        await TypeAsync("15");

        var picking = PickAsync("Units");
        await _dialog.EventuallyAsync(() => _questions.Question.Should().StartWith("Save changes to Rates?"));
        _sections.Showing.Should().Be(TestPages.Rates);
        await _dialog.InvokeAsync(() => _questions.Answer(answer));
        await picking;

        (_sections.Showing!.Name, _rates.Saved, _rates.Rate).Should().Be((showing, saved, typed));
    }

    [Test]
    public async Task A_Save_thats_refused_keeps_the_page_and_whats_typed()
    {
        _rates.Refusal = "Not that rate.";
        await OpenRatesAsync();
        await TypeAsync("999");

        var picking = PickAsync("Units");
        await _dialog.EventuallyAsync(() => _questions.Question.Should().NotBeNull());
        await _dialog.InvokeAsync(() => _questions.Answer(UnsavedChangesAnswer.Save));
        await picking;

        (_sections.Showing, _rates.Rate, _rates.ErrorMessage).Should().Be((TestPages.Rates, "999", "Not that rate."));
    }

    [Test]
    public async Task Its_close_button_asks_about_changes_and_draws_no_page_once_closed()
    {
        await OpenRatesAsync();
        await TypeAsync("15");

        var closing = _dialog.Find(".e-dlg-closeicon-btn").ClickAsync(new MouseEventArgs());
        await _dialog.EventuallyAsync(() => _questions.Question.Should().NotBeNull());
        await _dialog.InvokeAsync(() => _questions.Answer(UnsavedChangesAnswer.Cancel));
        await closing;
        _sections.Showing.Should().Be(TestPages.Rates);

        closing = _dialog.Find(".e-dlg-closeicon-btn").ClickAsync(new MouseEventArgs());
        await _dialog.EventuallyAsync(() => _questions.Question.Should().NotBeNull());
        await _dialog.InvokeAsync(() => _questions.Answer(UnsavedChangesAnswer.DontSave));
        await closing;

        await _dialog.EventuallyAsync(() => _sections.Showing.Should().BeNull());
        await _dialog.WaitForAssertionAsync(() => _dialog.FindAll(".settings-tab-page").Should().BeEmpty());
        _sections.Form.Should().BeNull();
    }

    // The activity bar, Find, Back and Forward all go to another address.
    [Test]
    public async Task A_move_to_another_address_asks_about_changes_then_closes_it()
    {
        await OpenRatesAsync();
        await TypeAsync("15");
        var navigation = _context.Services.GetRequiredService<NavigationManager>();

        var moving = _dialog.InvokeAsync(() => navigation.NavigateTo("reports"));
        await _dialog.EventuallyAsync(() => _questions.Question.Should().NotBeNull());
        await _dialog.InvokeAsync(() => _questions.Answer(UnsavedChangesAnswer.Cancel));
        await moving;

        // NavigateTo is back before the answer is taken in: until then the question counts as open, and a move is refused unasked.
        var moves = ((BunitNavigationManager)navigation).History;
        await _dialog.EventuallyAsync(() => moves.Count.Should().Be(1, "bUnit adds it on another thread, so it is only counted until it is there"));
        moves.Single().State.Should().Be(NavigationState.Prevented);
        navigation.Uri.Should().NotEndWith("reports", "Cancel stays, on the page and at the address");
        _sections.Showing.Should().Be(TestPages.Rates);

        moving = _dialog.InvokeAsync(() => navigation.NavigateTo("reports"));
        await _dialog.EventuallyAsync(() => _questions.Question.Should().NotBeNull());
        await _dialog.InvokeAsync(() => _questions.Answer(UnsavedChangesAnswer.Save));
        await moving;

        await _dialog.EventuallyAsync(() => _sections.Showing.Should().BeNull());
        navigation.Uri.Should().EndWith("reports");
        _rates.Saved.Should().Be("15");
    }

    [Test]
    public async Task The_window_asks_about_its_changes_as_it_closes()
    {
        var guard = _context.Services.GetRequiredService<UnsavedChangesGuard>();
        await OpenRatesAsync();
        guard.HasUnsavedChanges.Should().BeFalse();
        await TypeAsync("15");
        guard.HasUnsavedChanges.Should().BeTrue();

        var closing = _dialog.InvokeAsync(guard.ResolveBeforeClosingAsync);
        await _dialog.EventuallyAsync(() => _questions.Question.Should().StartWith("Save changes to Rates?"));
        await _dialog.InvokeAsync(() => _questions.Answer(UnsavedChangesAnswer.Save));

        (await closing).Should().BeTrue();
        _rates.Saved.Should().Be("15");
    }

    [Test]
    public async Task The_screens_are_told_once_its_page_has_gone()
    {
        var vimKeys = _context.Services.GetRequiredService<TestVimKeys>();
        object? onShowWhenTold = new();
        using var follow = _sections.OnClosed(() =>
        {
            onShowWhenTold = vimKeys.Screen;
            return Task.CompletedTask;
        });
        await OpenRatesAsync();
        vimKeys.Screen.Should().NotBeNull("the page is a screen, shown as it is drawn");

        await _dialog.InvokeAsync(() => _context.Services.GetRequiredService<NavigationManager>().NavigateTo("reports"));

        await _dialog.EventuallyAsync(() => onShowWhenTold.Should().BeNull("the page had gone by then, so its reads cannot land in it"));
    }

    // What a page at work asks next (Open it now?) needs its page there to answer it.
    [Test]
    public async Task While_a_page_is_at_work_its_close_button_a_move_and_another_page_all_leave_it_there()
    {
        await OpenRatesAsync();
        _busy.KeepsWindowOpen = "Backing up.";

        await _dialog.Find(".e-dlg-closeicon-btn").ClickAsync(new MouseEventArgs());
        await _dialog.InvokeAsync(() => _context.Services.GetRequiredService<NavigationManager>().NavigateTo("reports"));

        await PickAsync("Units");
        _sections.Showing.Should().Be(TestPages.Rates);

        _busy.KeepsWindowOpen = null;
        await _dialog.Find(".e-dlg-closeicon-btn").ClickAsync(new MouseEventArgs());
        await _dialog.EventuallyAsync(() => _sections.Showing.Should().BeNull());
    }

    // Left on, the web view asks "Leave site?" of a reload nobody has anything to lose by (a restore's).
    [Test]
    public async Task The_web_views_leave_warning_is_off_once_a_page_with_changes_has_gone()
    {
        await OpenRatesAsync();
        await TypeAsync("15");
        await _dialog.EventuallyAsync(() => Warning().Should().Be(true));

        var closing = _dialog.Find(".e-dlg-closeicon-btn").ClickAsync(new MouseEventArgs());
        await _dialog.EventuallyAsync(() => _questions.Question.Should().NotBeNull());
        await _dialog.InvokeAsync(() => _questions.Answer(UnsavedChangesAnswer.DontSave));
        await closing;

        await _dialog.EventuallyAsync(() => _sections.Form.Should().BeNull());
        await _dialog.EventuallyAsync(() => Warning().Should().Be(false));

        object? Warning() => _context.JSInterop.Invocations["tinapayan.setLeaveWarning"] is { Count: > 0 } calls ? calls[^1].Arguments[0] : null;
    }

    private async Task OpenRatesAsync()
    {
        await _dialog.InvokeAsync(() => _sections.OpenAsync(TestPages.Rates));
        await _dialog.WaitForAssertionAsync(() => _dialog.FindAll(".settings-save-bar").Should().ContainSingle());
    }

    private async Task TypeAsync(string rate)
    {
        await _dialog.InvokeAsync(() => _rates.Rate = rate);
        await _dialog.WaitForAssertionAsync(() => _dialog.FindAll(".settings-save-bar.has-changes").Should().ContainSingle());
    }

    private Task PickAsync(string name) => _dialog.FindAll(".settings-tab").Single(tab => tab.TextContent == name).ClickAsync(new MouseEventArgs());

    private sealed class Busy : IBusyWork
    {
        public string? KeepsWindowOpen { get; set; }
    }
}
