using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Rules;

namespace TinapayanRMS.ApplicationCore.Tests.Rules;

public class DatabaseNameRulesTests
{
    [Test]
    [Arguments("practice", "practice")]
    [Arguments("  Branch_2 ", "branch_2")]
    [Arguments("_trial", "_trial")]
    public void A_name_of_letters_digits_and_underscores_is_taken_trimmed_and_lower_cased(string typed, string expected)
    {
        DatabaseNameRules.NewName(typed, ["tinapayanrms"]).Should().Be(expected);
    }

    [Test]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments(null)]
    public void A_blank_name_is_refused(string? typed)
    {
        var take = () => DatabaseNameRules.NewName(typed, []);

        take.Should().Throw<BusinessRuleException>().WithMessage("Type a name*");
    }

    [Test]
    [Arguments("2nd_branch")]
    [Arguments("my shop")]
    [Arguments("shop-2")]
    [Arguments("shop;drop")]
    [Arguments("tinapay\"an")]
    [Arguments("pañaderia")]
    public void A_name_the_scripts_cant_take_is_refused_as_the_msi_refuses_it(string typed)
    {
        var take = () => DatabaseNameRules.NewName(typed, []);

        take.Should().Throw<BusinessRuleException>().WithMessage(DatabaseNameRules.RuleText);
    }

    [Test]
    public void A_name_too_long_for_a_restores_scratch_copy_is_refused()
    {
        DatabaseNameRules.NewName(new string('a', DatabaseNameRules.MaxLength), []).Should().HaveLength(DatabaseNameRules.MaxLength);

        var take = () => DatabaseNameRules.NewName(new string('a', DatabaseNameRules.MaxLength + 1), []);

        take.Should().Throw<BusinessRuleException>().WithMessage("*at most 53*");
    }

    [Test]
    [Arguments("postgres")]
    [Arguments("template1")]
    [Arguments("practice_restoring")]
    [Arguments("practice_replaced")]
    [Arguments("practice_proving")]
    public void PostgreSQLs_own_names_and_the_backups_scratch_names_are_refused(string typed)
    {
        var take = () => DatabaseNameRules.NewName(typed, []);

        take.Should().Throw<BusinessRuleException>().WithMessage("*keep for themselves*");
    }

    [Test]
    public void A_name_a_database_has_already_in_any_case_is_refused()
    {
        var take = () => DatabaseNameRules.NewName("practice", ["tinapayanrms", "Practice"]);

        take.Should().Throw<BusinessRuleException>().WithMessage("There's a database named practice already*");
    }

    [Test]
    public void The_backups_scratch_databases_are_told_apart()
    {
        DatabaseNameRules.IsScratch("tinapayanrms_restoring").Should().BeTrue();
        DatabaseNameRules.IsScratch("tinapayanrms_proving").Should().BeTrue();
        DatabaseNameRules.IsScratch("tinapayanrms").Should().BeFalse();
    }
}
