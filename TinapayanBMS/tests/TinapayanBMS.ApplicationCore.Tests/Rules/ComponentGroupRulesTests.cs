using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Tests.Rules;

public class ComponentGroupRulesTests
{
    [Test]
    public void A_groups_name_is_trimmed()
    {
        var group = new ComponentGroup { Name = "  Dry  ", UseByHours = 48 };

        ComponentGroupRules.EnsureValid(group);

        group.Name.Should().Be("Dry");
    }

    [Test]
    [Arguments("", null, "Give the group a name.")]
    [Arguments("Wet", 0, "Use-by hours run from 1 to 8784, or leave it empty for packs that keep.")]
    [Arguments("Wet", 9000, "Use-by hours run from 1 to 8784, or leave it empty for packs that keep.")]
    public void What_isnt_allowed_is_refused(string name, int? useByHours, string message)
    {
        var refused = () => ComponentGroupRules.EnsureValid(new ComponentGroup { Name = name, UseByHours = useByHours });

        refused.Should().Throw<BusinessRuleException>().WithMessage(message);
    }

    [Test]
    public void A_name_longer_than_the_column_is_refused()
    {
        var refused = () => ComponentGroupRules.EnsureValid(new ComponentGroup { Name = new string('x', ComponentGroup.NameMaxLength + 1) });

        refused.Should().Throw<BusinessRuleException>().WithMessage("Keep the group's name to 50 characters.");
    }
}
