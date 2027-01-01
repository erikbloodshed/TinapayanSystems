using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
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
    [Arguments("my business")]
    [Arguments("business-2")]
    [Arguments("business;drop")]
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

        take.Should().Throw<BusinessRuleException>().WithMessage("*at most 49*");
    }

    [Test]
    [Arguments("postgres")]
    [Arguments("template1")]
    [Arguments("practice_restoring")]
    [Arguments("practice_replaced")]
    [Arguments("practice_proving")]
    [Arguments("practice_setup_20261211_143005")]
    public void PostgreSQLs_own_names_and_the_backups_scratch_names_are_refused(string typed)
    {
        var take = () => DatabaseNameRules.NewName(typed, []);

        take.Should().Throw<BusinessRuleException>().WithMessage("*keep for themselves*");
    }

    [Test]
    public void A_name_a_database_has_already_in_any_case_is_refused()
    {
        var take = () => DatabaseNameRules.NewName("practice", ["tinapayanrms", "Practice"]);

        take.Should().Throw<BusinessRuleException>().WithMessage("There is a database named practice already*");
    }

    [Test]
    [Arguments("tinapayanrms_test_practice")]
    [Arguments("TinapayanRMS_Bench_Read")]
    public void A_name_starting_as_the_tests_databases_do_is_refused(string typed)
    {
        var take = () => DatabaseNameRules.NewName(typed, []);

        take.Should().Throw<BusinessRuleException>().WithMessage("*tests' databases*");
    }

    [Test]
    [Arguments("tinapayanrms_test_infrastructure_2", true)]
    [Arguments("tinapayanrms_bench_read_36517042", true)]
    [Arguments("TINAPAYANRMS_TEST_MCP", true)]
    [Arguments("tinapayanrms", false)]
    [Arguments("practice_test_copy", false)]
    [Arguments("tinapayanrms_testing", false)]
    public void The_tests_databases_are_told_apart_by_how_their_names_start(string name, bool isTests)
    {
        DatabaseNameRules.IsTests(name).Should().Be(isTests);
    }

    [Test]
    public void The_backups_scratch_databases_are_told_apart()
    {
        DatabaseNameRules.IsScratch("tinapayanrms_restoring").Should().BeTrue();
        DatabaseNameRules.IsScratch("tinapayanrms_proving").Should().BeTrue();
        DatabaseNameRules.IsScratch("tinapayanrms_setup_20261211_143005").Should().BeTrue("setup's copy while it updates");
        DatabaseNameRules.IsScratch("tinapayanrms").Should().BeFalse();
        DatabaseNameRules.IsScratch("tinapayanrms_setup").Should().BeFalse();
        DatabaseNameRules.IsScratch("tinapayanrms_setup_2026121_1430055").Should().BeFalse();
    }
}
