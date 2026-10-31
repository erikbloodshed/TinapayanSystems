using AwesomeAssertions;
using TinapayanPreweigh.ApplicationCore.Planning;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.ApplicationCore.Tests.Planning;

public class SavedPlanRulesTests
{
    private static readonly SavedPlanLine[] OneLine = [new() { ProductId = 1, ProductName = "Pandesal", Units = 300m }];

    [Fact]
    public void A_plan_with_a_name_and_units_to_make_can_be_saved()
    {
        var check = () => SavedPlanRules.EnsureValid("Saturday", OneLine);

        check.Should().NotThrow();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_plan_needs_a_name(string name)
    {
        var check = () => SavedPlanRules.EnsureValid(name, OneLine);

        check.Should().Throw<BusinessRuleException>().WithMessage(SavedPlanRules.NameRequiredText);
    }

    [Fact]
    public void A_name_too_long_is_refused()
    {
        var check = () => SavedPlanRules.EnsureValid(new string('x', SavedPlan.NameMaxLength + 1), OneLine);

        check.Should().Throw<BusinessRuleException>().WithMessage(SavedPlanRules.NameTooLongText);
    }

    [Fact]
    public void A_plan_of_nothing_or_of_no_units_is_refused()
    {
        var empty = () => SavedPlanRules.EnsureValid("Saturday", []);
        var none = () => SavedPlanRules.EnsureValid("Saturday", [new SavedPlanLine { ProductId = 1, Units = 0m }]);

        empty.Should().Throw<BusinessRuleException>().WithMessage(SavedPlanRules.NoLinesText);
        none.Should().Throw<BusinessRuleException>().WithMessage(SavedPlanRules.UnitsText);
    }

    [Fact]
    public void Results_that_cant_be_are_refused()
    {
        SavedPlanLine Line(decimal? made, decimal? left) => new() { ProductId = 1, Units = 300m, MadeUnits = made, LeftoverUnits = left };

        var belowZero = () => SavedPlanRules.EnsureValid("Saturday", [Line(-1m, null)]);
        var overMade = () => SavedPlanRules.EnsureValid("Saturday", [Line(10m, 11m)]);
        var withoutMade = () => SavedPlanRules.EnsureValid("Saturday", [Line(null, 2m)]);
        var fine = () => SavedPlanRules.EnsureValid("Saturday", [Line(290m, 12m)]);

        belowZero.Should().Throw<BusinessRuleException>().WithMessage(SavedPlanRules.MadeText);
        overMade.Should().Throw<BusinessRuleException>().WithMessage(SavedPlanRules.LeftoverText);
        withoutMade.Should().Throw<BusinessRuleException>().WithMessage(SavedPlanRules.LeftoverText);
        fine.Should().NotThrow();
    }
}
