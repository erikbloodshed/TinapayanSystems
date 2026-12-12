using AwesomeAssertions;

namespace Tinapayan.Shared.Setup.Tests.Flows;

/// <summary>
/// SetupFlow: what setup asks on a PC, from what's installed there, and what's chosen in the end (docs/adr/0003): a first
/// install is asked its database and whether it runs the Price API, the postgres password only where someone else
/// installed PostgreSQL and there's a role to make, an update asks nothing, a run for IT takes its answers from the
/// command line.
/// </summary>
public class SetupFlowTests
{
    private static SetupFlow Flow(Machine machine, bool uninstall = false) => new(machine, uninstall, InstallIdentity.Shop(TestApps.WithApi));

    [Test]
    public void A_first_install_asks_the_database_then_the_Price_API_then_to_go_ahead()
    {
        var flow = Flow(Machines.Bare);

        flow.Start.Should().Be(SetupStart.FirstInstall);
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Database);
        flow.DefaultDatabase.Should().Be("tinapayan");
        flow.Next(new SetupAnswers { Database = "tinapayan" }).Should().Be(SetupQuestion.Api);
        var answers = new SetupAnswers { Database = "bakeshop", Api = true };
        flow.Next(answers).Should().Be(SetupQuestion.Confirm, "setup installs PostgreSQL, so it makes the password");
        flow.Next(answers with { Confirmed = true }).Should().BeNull();

        var choices = flow.Choose(answers, new FakeHost());
        choices.Database.Should().Be("bakeshop");
        choices.Api.Should().BeTrue();
        choices.PasswordSource.Should().Be(PasswordSource.Generate);
        choices.PostgresPassword.Should().HaveLength(PasswordGenerator.Length);
        choices.PostgresPortTaken.Should().BeFalse();
    }

    [Test]
    public void A_first_install_offers_the_database_installed_here_before()
    {
        Flow(Machines.Bare with { DatabaseName = "tinapayancafe_shop" }).DefaultDatabase.Should().Be("tinapayancafe_shop");
    }

    [Test]
    public void Setup_installing_PostgreSQL_where_its_port_is_taken_says_so_in_its_choices()
    {
        Flow(Machines.Bare).Choose(new SetupAnswers { Database = "tinapayan", Api = false }, new FakeHost { Taken = [5432] })
            .PostgresPortTaken.Should().BeTrue();
        Flow(Machines.WithPostgres).Choose(new SetupAnswers { Database = "tinapayan", Api = false, PostgresPassword = "typed" }, new FakeHost { Taken = [5432] })
            .PostgresPortTaken.Should().BeFalse("PostgreSQL is what listens there");
    }

    [Test]
    public void Someone_elses_PostgreSQL_has_its_password_asked_and_checked_before_its_taken()
    {
        var flow = Flow(Machines.WithPostgres);
        var answers = new SetupAnswers { Database = "tinapayan", Api = false };

        flow.Next(answers).Should().Be(SetupQuestion.PostgresPassword);
        flow.Next(answers with { PostgresPassword = "typed" }).Should().Be(SetupQuestion.PostgresPassword, "it's checked before it's taken");
        flow.Next(answers with { PostgresPassword = "typed", PostgresPasswordChecked = true }).Should().Be(SetupQuestion.Confirm);
        var choices = flow.Choose(answers with { PostgresPassword = "typed", PostgresPasswordChecked = true }, new FakeHost());
        choices.PasswordSource.Should().Be(PasswordSource.Ask);
        choices.PostgresPassword.Should().Be("typed");
    }

    [Test]
    public void A_PostgreSQL_uninstalled_with_its_data_left_has_its_old_password_asked_unchecked()
    {
        var flow = Flow(Machines.Bare with { PostgresDataLeft = true });
        var answers = new SetupAnswers { Database = "tinapayan", Api = false };

        flow.Next(answers).Should().Be(SetupQuestion.PostgresPassword);
        flow.Next(answers with { PostgresPassword = "old" }).Should().Be(SetupQuestion.Confirm, "there's no PostgreSQL to check it against until it's installed again");
    }

    [Test]
    public void A_user_set_up_already_is_asked_the_password_on_a_first_install_as_the_apps_section_is_made_with_it()
    {
        var flow = Flow(Machines.WithPostgres with { RolePasswordKnown = true });

        flow.Next(new SetupAnswers { Database = "tinapayan", Api = false }).Should().Be(SetupQuestion.PostgresPassword);
    }

    [Test]
    public void An_update_of_an_app_with_a_database_of_its_own_moves_it_into_the_one_the_apps_share_and_says_so()
    {
        var machine = Machines.InstalledWithApi with { DatabaseName = "tinapayancafe" };
        var flow = Flow(machine);

        flow.UpdateText.Should().Contain("The data moves into tinapayan, the one database the shop's apps share")
            .And.Contain("tinapayancafe is kept as it is, read-only");
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.PostgresPassword, "the section is made as postgres");
        Flow(machine with { PostgresPasswordKept = true }).Next(new SetupAnswers()).Should().Be(SetupQuestion.Confirm);
        var choices = flow.Choose(new SetupAnswers(), new FakeHost());
        choices.Should().Match<InstallChoices>(chosen => chosen.Database == "tinapayan" && chosen.MoveFrom == "tinapayancafe" && chosen.MakesSection);
        Flow(machine with { DatabaseName = null }).Choose(new SetupAnswers(), new FakeHost()).MoveFrom
            .Should().Be("tinapayancafe", "an install nothing recorded the database of had the app's own");

        flow.Unattended(new UnattendedRequest(false, false, null, null, null), out _).Should().Contain("--postgres-password");
        foreach (var named in new[] { "tinapayancafe", "tinapayan" })
        {
            flow.Unattended(new UnattendedRequest(false, false, named, null, "secret"), out var answers).Should().BeNull(named);
            flow.DatabaseAfter(answers).Should().Be("tinapayan", named);
        }
    }

    [Test]
    public void An_update_of_an_app_already_in_the_shared_database_moves_nothing_and_says_nothing_of_it()
    {
        var flow = Flow(Machines.InstalledWithApi with { DatabaseName = "tinapayan" });

        flow.UpdateText.Should().Contain("its database (tinapayan)").And.NotContain("moves");
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Confirm);
        flow.Choose(new SetupAnswers(), new FakeHost()).Should().Match<InstallChoices>(chosen => !chosen.MakesSection && chosen.MoveFrom == "tinapayancafe",
            "the app moves the data itself where another Windows user's update left it to it");
    }

    [Test]
    public void A_first_install_where_the_app_was_before_offers_the_shared_database_and_refuses_the_one_it_had()
    {
        var flow = Flow(Machines.Bare with { DatabaseName = "tinapayancafe" });

        flow.DefaultDatabase.Should().Be("tinapayan");
        flow.DatabaseProblem(new SetupAnswers { Database = " TinapayanCafe " }).Should().Contain("setup moves what's in it into tinapayan");
        flow.Unattended(new UnattendedRequest(false, false, "tinapayancafe", null, null), out _).Should().Contain("setup moves what's in it into tinapayan");
        flow.Choose(new SetupAnswers { Database = "bakeshop", Api = false }, new FakeHost()).MoveFrom
            .Should().BeNull("only the shared database takes the app's data in");
    }

    [Test]
    public void An_update_asks_nothing_and_keeps_the_database_and_the_Price_API()
    {
        var flow = Flow(Machines.InstalledWithApi);

        flow.Start.Should().Be(SetupStart.Update);
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Confirm);
        flow.UpdateText.Should().Contain("updates it to 1.0.40").And.Contain("its database (tinapayancafe_shop) and the Price API");
        var choices = flow.Choose(new SetupAnswers(), new FakeHost());
        choices.Database.Should().Be("tinapayancafe_shop");
        choices.Api.Should().BeTrue();
        choices.PasswordSource.Should().Be(PasswordSource.None);
    }

    [Test]
    public void An_update_by_a_user_with_no_password_for_the_role_asks_no_postgres_password()
    {
        Flow(Machines.InstalledWithApi with { RolePasswordKnown = false }).Next(new SetupAnswers())
            .Should().Be(SetupQuestion.Confirm, "the role is there, its password another user's: the app updates the database as it opens");
    }

    [Test]
    public void A_newer_TinapayanCafe_installed_is_left_alone()
    {
        var flow = Flow(Machines.InstalledWithApi with { InstalledVersion = "1.0.52" });

        flow.Start.Should().Be(SetupStart.Newer);
        flow.Next(new SetupAnswers()).Should().BeNull();
        flow.NewerText.Should().Contain("1.0.52 is installed on this PC, newer than this setup's 1.0.40");
    }

    [Test]
    public void Setup_run_again_offers_the_Price_API_added_or_taken_off_a_repair_and_an_uninstall()
    {
        Flow(Machines.SetUp).ChangeOptions
            .Should().Equal(SetupAction.AddApi, SetupAction.Repair, SetupAction.Uninstall);
        Flow(Machines.SetUpWithApi).ChangeOptions
            .Should().Equal(SetupAction.RemoveApi, SetupAction.Repair, SetupAction.Uninstall);
        Flow(Machines.SetUpWithApi).Describe(SetupAction.RemoveApi).Title.Should().Be("Remove the Price API");
        Flow(Machines.SetUpWithApi).NowText.Should().Contain("and the Price API");
    }

    [Test]
    public void The_Price_API_added_asks_the_postgres_password_where_its_role_is_to_be_made_on_someone_elses_PostgreSQL()
    {
        var flow = Flow(Machines.SetUp);
        var answers = new SetupAnswers { Change = SetupAction.AddApi };

        flow.ApiAfter(answers).Should().BeTrue();
        flow.Needs(answers).AspNetCoreRuntime.Should().BeTrue();
        flow.Next(answers).Should().Be(SetupQuestion.PostgresPassword);
        Flow(Machines.SetUp with { PostgresPasswordKept = true }).Next(answers).Should().Be(SetupQuestion.Confirm);
    }

    [Test]
    public void A_newer_setup_where_an_older_one_is_installed_updates_it_rather_than_offering_a_repair()
    {
        var flow = Flow(Machines.SetUpWithApi with { InstalledVersion = "1.0.33" });

        flow.Start.Should().Be(SetupStart.Update);
        flow.Action(new SetupAnswers { Change = SetupAction.Repair }).Should().Be(SetupAction.Update, "an update brings the database up to this version too");
        flow.Next(new SetupAnswers()).Should().Be(SetupQuestion.Confirm);
    }

    [Test]
    public void A_typed_database_name_is_taken_trimmed_and_lower_cased_and_one_that_cant_be_one_is_asked_again()
    {
        var flow = Flow(Machines.Bare);

        foreach (var typed in new[] { "", " Shop-PC ", "2026", "postgres", "shop_restoring" })
        {
            flow.Next(new SetupAnswers { Database = typed }).Should().Be(SetupQuestion.Database, typed);
            Flow(Machines.Bare).DatabaseProblem(new SetupAnswers { Database = typed }).Should().NotBeNull(typed);
        }

        var answers = new SetupAnswers { Database = " Bakeshop ", Api = false };
        flow.Next(answers).Should().Be(SetupQuestion.Confirm);
        flow.DatabaseAfter(answers).Should().Be("bakeshop");
        flow.Choose(answers, new FakeHost()).Database.Should().Be("bakeshop");
    }

    [Test]
    public void A_typed_postgres_password_with_a_double_quote_is_asked_again_as_it_couldnt_reach_PostgreSQLs_installer_whole()
    {
        var flow = Flow(Machines.Bare with { PostgresDataLeft = true });
        var answers = new SetupAnswers { Database = "tinapayan", Api = false };

        flow.Next(answers with { PostgresPassword = "pa\"ss" }).Should().Be(SetupQuestion.PostgresPassword);
        SetupFlow.PostgresPasswordProblem(answers with { PostgresPassword = "pa\"ss" }).Should().Contain("double quote");
        flow.Next(answers with { PostgresPassword = "pass" }).Should().Be(SetupQuestion.Confirm);
    }

    [Test]
    public void A_repair_and_taking_the_Price_API_off_ask_nothing_more()
    {
        var flow = Flow(Machines.SetUpWithApi with { ApiConfigured = false });

        flow.Next(new SetupAnswers { Change = SetupAction.Repair }).Should().Be(SetupQuestion.Confirm);
        flow.Next(new SetupAnswers { Change = SetupAction.RemoveApi }).Should().Be(SetupQuestion.Confirm);
        flow.ApiAfter(new SetupAnswers { Change = SetupAction.RemoveApi }).Should().BeFalse();
    }

    [Test]
    public void A_run_for_IT_installs_with_nothing_given_where_setup_installs_PostgreSQL()
    {
        var flow = Flow(Machines.Bare);

        flow.Unattended(new UnattendedRequest(false, false, null, null, null), out var answers).Should().BeNull();
        answers.Database.Should().Be("tinapayan");
        answers.Api.Should().BeFalse();
        flow.Next(answers).Should().BeNull();
    }

    [Test]
    public void A_run_for_IT_takes_the_database_and_the_Price_API_and_refuses_a_name_that_cant_be_one()
    {
        var flow = Flow(Machines.Bare);

        flow.Unattended(new UnattendedRequest(false, false, " Bakeshop ", true, null), out var answers).Should().BeNull();
        answers.Should().Match<SetupAnswers>(given => given.Database == "bakeshop" && given.Api == true);
        flow.Unattended(new UnattendedRequest(false, false, "1st", null, null), out _).Should().Contain("doesn't start with a digit");
        flow.Unattended(new UnattendedRequest(false, false, "postgres", null, null), out _).Should().Contain("PostgreSQL's own");
    }

    [Test]
    public void A_run_for_IT_on_someone_elses_PostgreSQL_needs_its_password_given()
    {
        var flow = Flow(Machines.WithPostgres);

        flow.Unattended(new UnattendedRequest(false, false, null, null, null), out _).Should().Contain("--postgres-password");
        flow.Unattended(new UnattendedRequest(false, false, null, null, "se\"cret"), out _).Should().Contain("double quote");
        flow.Unattended(new UnattendedRequest(false, false, null, null, "secret"), out var answers).Should().BeNull();
        answers.PostgresPassword.Should().Be("secret");
    }

    [Test]
    public void A_run_for_IT_updates_asking_nothing_keeps_the_database_installed_and_changes_the_Price_API_on_an_installed_setup()
    {
        var update = Flow(Machines.InstalledWithApi);
        update.Unattended(new UnattendedRequest(false, false, null, null, null), out var answers).Should().BeNull();
        update.Action(answers).Should().Be(SetupAction.Update);
        update.Unattended(new UnattendedRequest(false, false, "tinapayancafe_shop", null, null), out _).Should().BeNull();
        update.Unattended(new UnattendedRequest(false, false, "other", null, null), out _).Should().Contain("which setup keeps");

        var installed = Flow(Machines.SetUpWithApi);
        installed.Unattended(new UnattendedRequest(false, false, null, false, null), out var remove).Should().BeNull();
        installed.Action(remove).Should().Be(SetupAction.RemoveApi);
        installed.Unattended(new UnattendedRequest(false, true, null, true, null), out var repair).Should().BeNull();
        installed.Action(repair).Should().Be(SetupAction.Repair, "it has the Price API already");
    }

    [Test]
    public void A_run_for_IT_refuses_a_switch_this_PCs_setup_cant_do_rather_than_doing_something_else()
    {
        static UnattendedRequest Given(bool repair = false, bool? api = null, bool uninstall = false) => new(uninstall, repair, null, api, null);

        Flow(Machines.InstalledWithApi).Unattended(Given(repair: true), out _).Should().Contain("setup updates it. Leave out --repair");
        Flow(Machines.Bare).Unattended(Given(repair: true), out _).Should().Contain("nothing to repair");
        Flow(Machines.SetUpWithApi, uninstall: true).Unattended(Given(repair: true, uninstall: true), out _).Should().Contain("give one of them");
        Flow(Machines.SetUpWithApi).Unattended(Given(repair: true, api: false), out _).Should().Contain("give --repair or --no-price-api, not both");
        Flow(Machines.Installed).Unattended(Given(api: true), out _).Should().Contain("An update keeps the Price API as it is on this PC (not there)");
        Flow(Machines.InstalledWithApi).Unattended(Given(api: false), out _).Should().Contain("leave out --no-price-api");

        Flow(Machines.InstalledWithApi).Unattended(Given(api: true), out _).Should().BeNull("an update keeps the Price API, as asked");
        Flow(Machines.SetUpWithApi).Unattended(Given(repair: true), out var repair).Should().BeNull();
        Flow(Machines.SetUpWithApi).Action(repair).Should().Be(SetupAction.Repair);
    }

    [Test]
    public void A_run_for_IT_uninstalls_needing_nothing()
    {
        var flow = Flow(Machines.SetUpWithApi, uninstall: true);

        flow.Unattended(new UnattendedRequest(true, false, null, null, null), out var answers).Should().BeNull();
        flow.Action(answers).Should().Be(SetupAction.Uninstall);
    }
}

/// <summary>The PCs setup's tests start from.</summary>
internal static class Machines
{
    public static Machine Bare { get; } = new() { SetupVersion = "1.0.40" };

    public static Machine WithPostgres { get; } = Bare with
    {
        DotNetRuntime = true,
        AspNetCoreRuntime = true,
        WebView2 = true,
        PostgresFolder = @"C:\Program Files\PostgreSQL\19",
        PostgresPort = 5432,
    };

    /// <summary>The app installed by the MSI, its user set up by Setup-Database.ps1, without the Price API.</summary>
    public static Machine Installed { get; } = WithPostgres with
    {
        AspNetCoreRuntime = false,
        InstalledVersion = "1.0.33",
        DatabaseName = "tinapayancafe_shop",
        RolePasswordKnown = true,
    };

    /// <summary>The same with the Price API, set up by Setup-PriceApi.ps1.</summary>
    public static Machine InstalledWithApi { get; } = Installed with
    {
        AspNetCoreRuntime = true,
        HasApi = true,
        ApiConfigured = true,
    };

    /// <summary>This setup's own version installed by it, without the Price API: setup run again.</summary>
    public static Machine SetUp { get; } = Installed with { SetupInstalled = true, InstalledVersion = "1.0.40" };

    /// <summary>The same with the Price API.</summary>
    public static Machine SetUpWithApi { get; } = InstalledWithApi with { SetupInstalled = true, InstalledVersion = "1.0.40" };
}

/// <summary>This PC as setup asks it: the ports something listens on.</summary>
internal sealed class FakeHost : ISetupHost
{
    public IReadOnlyCollection<int> Taken { get; init; } = [];

    public bool IsPortFree(int port) => !Taken.Contains(port);
}
