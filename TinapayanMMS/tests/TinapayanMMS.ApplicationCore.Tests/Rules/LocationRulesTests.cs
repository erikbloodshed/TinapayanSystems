using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>LocationRules: a location's sublocations, as they're kept.</summary>
public class LocationRulesTests
{
    [Test]
    public void Sublocations_are_trimmed_and_each_kept_once_in_the_order_typed()
    {
        LocationRules.NormalizeSublocations([" A1 ", "", "B2", "a1", "  "]).Should().Equal("A1", "B2");
    }

    [Test]
    public void A_sublocation_longer_than_its_column_is_refused()
    {
        var normalizing = () => LocationRules.NormalizeSublocations([new string('x', 51)]);

        normalizing.Should().Throw<BusinessRuleException>().WithMessage("A sublocation can have at most 50 characters.");
    }
}
