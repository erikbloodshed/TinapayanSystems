using AwesomeAssertions;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.ApplicationCore.Tests.Rules;

public class ComponentGroupRulesTests
{
    [Fact]
    public void A_groups_name_is_trimmed()
    {
        var group = new ComponentGroup { Name = "  Dry  ", UseByHours = 48 };

        ComponentGroupRules.EnsureValid(group);

        group.Name.Should().Be("Dry");
    }

    [Theory]
    [InlineData("", null, "Give the group a name.")]
    [InlineData("Wet", 0, "Use-by hours run from 1 to 8784, or leave it empty for packs that keep.")]
    [InlineData("Wet", 9000, "Use-by hours run from 1 to 8784, or leave it empty for packs that keep.")]
    public void What_isnt_allowed_is_refused(string name, int? useByHours, string message)
    {
        var refused = () => ComponentGroupRules.EnsureValid(new ComponentGroup { Name = name, UseByHours = useByHours });

        refused.Should().Throw<BusinessRuleException>().WithMessage(message);
    }

    [Fact]
    public void A_name_longer_than_the_column_is_refused()
    {
        var refused = () => ComponentGroupRules.EnsureValid(new ComponentGroup { Name = new string('x', ComponentGroup.NameMaxLength + 1) });

        refused.Should().Throw<BusinessRuleException>().WithMessage("Keep the group's name to 50 characters.");
    }
}
