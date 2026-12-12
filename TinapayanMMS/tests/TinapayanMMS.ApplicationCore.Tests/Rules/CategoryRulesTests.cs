using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>CategoryRules: a category's code format and the next code it gives.</summary>
public class CategoryRulesTests
{
    [Test]
    public void The_next_code_follows_the_highest_that_fits_the_format()
    {
        CategoryRules.NextCode("FLR-####", ["FLR-0001", "flr-0007", "SUG-0009", "FLR-12a", "Plain"]).Should().Be("FLR-0008");
    }

    [Test]
    public void A_format_with_nothing_yet_starts_at_one()
    {
        CategoryRules.NextCode("D###-X", []).Should().Be("D001-X");
    }

    [Test]
    public void No_format_gives_no_code()
    {
        CategoryRules.NextCode(null, ["FLR-0001"]).Should().BeNull();
        CategoryRules.NextCode("  ", ["FLR-0001"]).Should().BeNull();
    }

    [Test]
    public void A_format_is_kept_trimmed_and_an_empty_one_as_none()
    {
        CategoryRules.StoredFormat("  FLR-#### ").Should().Be("FLR-####");
        CategoryRules.StoredFormat("   ").Should().BeNull();
    }

    [Test]
    [Arguments("FLR")]
    [Arguments("F#R-##")]
    public void A_format_needs_one_run_of_marks(string format)
    {
        var storing = () => CategoryRules.StoredFormat(format);

        storing.Should().Throw<BusinessRuleException>().WithMessage("A code format has one run of #*");
    }

    [Test]
    public void A_format_has_at_most_nine_digits()
    {
        var storing = () => CategoryRules.StoredFormat("F##########");

        storing.Should().Throw<BusinessRuleException>().WithMessage("*at most 9 digits.");
    }

    [Test]
    public void A_format_is_suggested_from_the_name()
    {
        CategoryRules.SuggestFormat("Flour & meal").Should().Be("FLO-####");
        CategoryRules.SuggestFormat("--").Should().Be("####");
    }
}
