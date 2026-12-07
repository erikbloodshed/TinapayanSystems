using AwesomeAssertions;
using TinapayanSMS.Components.Pages.Settings;

namespace TinapayanSMS.Components.Tests.Pages.Settings;

/// <summary>
/// SettingsSections: whether the Settings dialog is open and on which tab, and the screens told once it has closed, so they
/// read again what Settings changed. As TinapayanRMS's.
/// </summary>
public class SettingsSectionsTests
{
    [Test]
    public void Opened_with_no_tab_named_it_shows_the_first_and_open_it_stays_where_it_is()
    {
        var sections = new SettingsSections();
        var changes = 0;
        sections.Changed += () => changes++;

        sections.Open();
        sections.Showing.Should().Be(SettingsSection.Sales);

        sections.Open(SettingsSection.Keyboard);
        sections.Open();

        sections.Showing.Should().Be(SettingsSection.Keyboard, "the gear or :settings again doesn't take it back to the first tab");
        changes.Should().Be(2);
    }

    [Test]
    public async Task Each_screen_following_it_is_told_once_it_has_closed_until_it_lets_go()
    {
        var sections = new SettingsSections();
        var (reports, products) = (0, 0);
        using var reportsFollow = sections.OnClosed(() => { reports++; return Task.CompletedTask; });
        var productsFollow = sections.OnClosed(() => { products++; return Task.CompletedTask; });

        sections.Open();
        sections.Close();
        await sections.TellClosedAsync();
        productsFollow.Dispose();
        sections.Open();
        sections.Close();
        await sections.TellClosedAsync();

        (reports, products).Should().Be((2, 1));
    }

    // A move to another screen closes it, and the screen it moved to has just loaded: no second load for the same closing.
    [Test]
    public async Task The_screen_a_move_opened_isnt_told_of_the_closing_the_move_made()
    {
        var sections = new SettingsSections();
        var (left, arrived) = (0, 0);
        using var leftFollow = sections.OnClosed(() => { left++; return Task.CompletedTask; });
        sections.Open();
        using var arrivedFollow = sections.OnClosed(() => { arrived++; return Task.CompletedTask; });

        sections.Close(movedOn: true);
        await sections.TellClosedAsync();

        (left, arrived).Should().Be((1, 0));

        sections.Open();
        sections.Close();
        await sections.TellClosedAsync();

        arrived.Should().Be(1, "the next closing is one it hasn't loaded since");
    }

    [Test]
    public async Task A_screen_shown_while_it_was_open_is_told_when_its_closed_where_it_stands()
    {
        var sections = new SettingsSections();
        var told = 0;
        sections.Open();
        using var follow = sections.OnClosed(() => { told++; return Task.CompletedTask; });

        sections.Close();
        await sections.TellClosedAsync();

        told.Should().Be(1, "closed by its ✕, Settings may have changed what the screen showed as it loaded");
    }
}
