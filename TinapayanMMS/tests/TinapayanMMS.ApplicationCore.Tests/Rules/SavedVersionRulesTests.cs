using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>SavedVersionRules: a form's Save refused when another PC saved the record since it was opened (ADR 0012).</summary>
public class SavedVersionRulesTests
{
    private static readonly DateTime Opened = new(2026, 12, 8, 9, 30, 0);

    [Test]
    public void A_save_that_says_nothing_isnt_checked()
    {
        var saving = () => SavedVersionRules.EnsureNotSavedSince("Flour", Opened.AddMinutes(5), openedSavedAt: null);

        saving.Should().NotThrow();
    }

    [Test]
    public void A_save_of_the_record_as_it_was_opened_goes_through()
    {
        var saving = () => SavedVersionRules.EnsureNotSavedSince("Flour", Opened, Opened);

        saving.Should().NotThrow();
    }

    [Test]
    public void A_save_over_one_made_since_is_refused_naming_the_record()
    {
        var saving = () => SavedVersionRules.EnsureNotSavedSince("Flour", Opened.AddMinutes(5), Opened);

        saving.Should().Throw<SavedSinceException>().WithMessage("Someone else saved Flour after you opened it*");
    }

    [Test]
    public void A_record_opened_before_any_save_refuses_a_save_made_since()
    {
        var opened = SavedVersionRules.OpenedAs(null);

        var saving = () => SavedVersionRules.EnsureNotSavedSince("Flour", Opened, opened);

        opened.Should().Be(SavedVersionRules.NeverSaved);
        saving.Should().Throw<SavedSinceException>();
    }

    [Test]
    public void A_list_write_is_checked_only_for_the_records_a_form_holds_with_changes()
    {
        SavedVersionCheck[] checks = [new(7, Opened)];

        var other = () => SavedVersionRules.EnsureNotSavedSince(checks, 8, "Sugar", Opened.AddMinutes(1));
        var held = () => SavedVersionRules.EnsureNotSavedSince(checks, 7, "Flour", Opened.AddMinutes(1));

        other.Should().NotThrow();
        held.Should().Throw<SavedSinceException>();
    }
}
