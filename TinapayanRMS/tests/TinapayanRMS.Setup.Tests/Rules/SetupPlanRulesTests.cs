using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Setup.Core;

namespace TinapayanRMS.Setup.Tests.Rules;

/// <summary>
/// SetupPlanRules: what a PC lacks for TinapayanRMS, with the Recipe API or without, what's set up in PostgreSQL, and when
/// the postgres password is asked, made or kept (docs/adr/0023).
/// </summary>
public class SetupPlanRulesTests
{
    private static readonly Machine Bare = new() { SetupVersion = "1.0.40" };

    private static readonly Machine WithPostgres = Bare with
    {
        DotNetRuntime = true,
        AspNetCoreRuntime = true,
        WebView2 = true,
        PostgresFolder = @"C:\Program Files\PostgreSQL\19",
        PostgresRegisteredPort = 5432,
    };

    [Test]
    public void A_bare_PC_needs_everything_but_ASPNET_Core_unless_it_runs_the_Recipe_API()
    {
        SetupPlanRules.Needs(Bare, SetupAction.Install, recipeApi: false).Prerequisites
            .Should().Equal(SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.PostgreSql);
        SetupPlanRules.Needs(Bare, SetupAction.Install, recipeApi: true).Prerequisites
            .Should().Equal(SetupPackages.WebView2, SetupPackages.DotNetRuntime, SetupPackages.AspNetCoreRuntime, SetupPackages.PostgreSql);
    }

    [Test]
    public void Setup_installing_PostgreSQL_makes_the_password_and_the_role()
    {
        var needs = SetupPlanRules.Needs(Bare, SetupAction.Install, recipeApi: false);

        needs.Password.Should().Be(PasswordSource.Generate);
        needs.AsksPassword.Should().BeFalse();
        SetupPlanRules.SetsUpDatabase(Bare, SetupAction.Install).Should().BeTrue();
    }

    [Test]
    public void Someone_elses_PostgreSQL_has_its_password_asked_where_a_role_is_to_be_made()
    {
        SetupPlanRules.Needs(WithPostgres, SetupAction.Install, recipeApi: false).Password.Should().Be(PasswordSource.Ask);
        SetupPlanRules.Needs(WithPostgres with { RolePasswordKnown = true }, SetupAction.Install, recipeApi: false).Password
            .Should().Be(PasswordSource.None, "this user is set up, and there's no Recipe API to set up");
        SetupPlanRules.Needs(WithPostgres with { RolePasswordKnown = true }, SetupAction.Install, recipeApi: true).Password
            .Should().Be(PasswordSource.Ask, "the Recipe API's role is made as postgres");
        SetupPlanRules.Needs(WithPostgres with { RolePasswordKnown = true, RecipeApiConfigured = true }, SetupAction.Install, recipeApi: true).Password
            .Should().Be(PasswordSource.None);
    }

    [Test]
    public void A_kept_password_is_used_rather_than_asked()
    {
        SetupPlanRules.Needs(WithPostgres with { PostgresPasswordKept = true }, SetupAction.Install, recipeApi: false).Password
            .Should().Be(PasswordSource.Kept);
        SetupPlanRules.Needs(Bare with { PostgresPasswordKept = true }, SetupAction.Install, recipeApi: false).Password
            .Should().Be(PasswordSource.Kept, "PostgreSQL installed again takes the one kept");
    }

    [Test]
    public void PostgreSQL_uninstalled_with_its_data_left_has_the_old_password_asked_unchecked()
    {
        SetupPlanRules.Needs(Bare with { PostgresDataLeft = true }, SetupAction.Install, recipeApi: false).Password
            .Should().Be(PasswordSource.AskUnchecked);
    }

    [Test]
    public void An_update_by_a_user_with_no_password_for_the_role_leaves_it_alone_and_asks_nothing()
    {
        var installed = WithPostgres with { InstalledVersion = "1.0.33" };

        SetupPlanRules.SetsUpDatabase(installed, SetupAction.Update).Should().BeFalse();
        SetupPlanRules.Needs(installed, SetupAction.Update, recipeApi: false).Password.Should().Be(PasswordSource.None);
        SetupPlanRules.SetsUpDatabase(Bare with { InstalledVersion = "1.0.33" }, SetupAction.Update)
            .Should().BeTrue("PostgreSQL is installed again, with no role in it");
    }

    [Test]
    public void A_repair_taking_the_Recipe_API_off_or_an_uninstall_never_needs_the_postgres_password()
    {
        foreach (var action in new[] { SetupAction.Repair, SetupAction.RemoveRecipeApi, SetupAction.Uninstall })
        {
            SetupPlanRules.Needs(WithPostgres, action, recipeApi: true).Password.Should().Be(PasswordSource.None, action.ToString());
        }
    }

    [Test]
    public void Prerequisites_are_installed_by_an_install_an_update_or_the_Recipe_API_added_never_by_a_repair_or_an_uninstall()
    {
        var needs = SetupPlanRules.Needs(Bare, SetupAction.Install, recipeApi: true);

        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.Install, SetupPackages.PostgreSql).Should().BeTrue();
        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.Update, SetupPackages.DotNetRuntime).Should().BeTrue();
        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.AddRecipeApi, SetupPackages.AspNetCoreRuntime).Should().BeTrue();
        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.Repair, SetupPackages.WebView2).Should().BeFalse();
        SetupPlanRules.InstallsPrerequisite(needs, SetupAction.Uninstall, SetupPackages.WebView2).Should().BeFalse();
        SetupPlanRules.InstallsPrerequisite(SetupPlanRules.Needs(WithPostgres, SetupAction.Install, true), SetupAction.Install, SetupPackages.PostgreSql)
            .Should().BeFalse("it's there");
    }

    [Test]
    public void The_Recipe_API_after_an_action_is_the_one_chosen_added_taken_off_or_kept()
    {
        var withApi = WithPostgres with { HasRecipeApi = true };

        SetupPlanRules.RecipeApiAfter(Bare, SetupAction.Install, chosen: true).Should().BeTrue();
        SetupPlanRules.RecipeApiAfter(withApi, SetupAction.RemoveRecipeApi, chosen: true).Should().BeFalse();
        SetupPlanRules.RecipeApiAfter(WithPostgres, SetupAction.AddRecipeApi, chosen: false).Should().BeTrue();
        SetupPlanRules.RecipeApiAfter(withApi, SetupAction.Update, chosen: false).Should().BeTrue();
        SetupPlanRules.RecipeApiAfter(withApi, SetupAction.Repair, chosen: false).Should().BeTrue();
    }

    [Test]
    [Arguments("tinapayanrms", null)]
    [Arguments("shop_2026", null)]
    [Arguments("", "Type the database's name.")]
    [Arguments("Shop", "lower-case letters")]
    [Arguments("2026_shop", "doesn't start with a digit")]
    [Arguments("shop-pc", "lower-case letters")]
    [Arguments("template1", "PostgreSQL's own")]
    [Arguments("shop_restoring", "backups keep")]
    [Arguments("shop_replaced", "backups keep")]
    [Arguments("shop_proving", "backups keep")]
    [Arguments("tinapayanrms_test_shop", "tests' databases")]
    [Arguments("tinapayanrms_bench_shop", "tests' databases")]
    public void A_database_name_is_taken_as_the_apps_own_rule_has_it(string name, string? problem)
    {
        if (problem is null)
        {
            SetupPlanRules.DatabaseNameProblem(name).Should().BeNull();
        }
        else
        {
            SetupPlanRules.DatabaseNameProblem(name).Should().Contain(problem);
        }
    }

    [Test]
    public void A_database_name_is_at_most_53_letters_as_the_app_leaves_room_for_a_restores_scratch_copy()
    {
        SetupPlanRules.DatabaseNameProblem(new string('a', 53)).Should().BeNull();
        SetupPlanRules.DatabaseNameProblem(new string('a', DatabaseNameRules.MaxLength + 1)).Should().Contain("at most 53");
    }

    // Setup's rules reference none of the app's projects (docs/adr/0023), so they hold a copy of the app's lists.
    [Test]
    public void The_names_setup_refuses_are_the_ones_the_apps_backups_and_tests_keep()
    {
        SetupPlanRules.ScratchSuffixes.Should().Equal(DatabaseNameRules.ScratchSuffixes);
        SetupPlanRules.TestPrefixes.Should().Equal(DatabaseNameRules.TestPrefixes);
    }

    [Test]
    [Arguments("tinapayanrms_setup_20261211_143005", true)]
    [Arguments("TINAPAYANRMS_SETUP_20261211_143005", true)]
    [Arguments("tinapayanrms", false)]
    [Arguments("tinapayanrms_setup", false)]
    [Arguments("tinapayanrms_setup_20261211x143005", false)]
    [Arguments("tinapayanrms_setup_2026121a_143005", false)]
    [Arguments("_setup_20261211_143005", true)]
    public void Setups_copy_is_told_apart_as_the_app_tells_it(string name, bool isCopy)
    {
        SetupPlanRules.IsSetupCopy(name).Should().Be(isCopy);
        DatabaseNameRules.IsSetupCopy(name).Should().Be(isCopy);
    }

    [Test]
    public void The_copy_setup_keeps_while_it_updates_is_one_the_apps_lists_leave_out_and_no_database_may_be_named_as()
    {
        var at = new DateTime(2026, 12, 11, 14, 30, 5);
        foreach (var database in new[] { "tinapayanrms", new string('a', DatabaseNameRules.MaxLength) })
        {
            var copy = Core.Windows.CopyDatabaseStep.CopyName(database, at);
            DatabaseNameRules.IsScratch(copy).Should().BeTrue(copy);
            SetupPlanRules.DatabaseNameProblem(copy).Should().NotBeNull(copy);
        }
    }
}
