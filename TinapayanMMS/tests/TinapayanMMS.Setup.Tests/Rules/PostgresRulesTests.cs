using AwesomeAssertions;
using TinapayanMMS.Setup.Core;

namespace TinapayanMMS.Setup.Tests.Rules;

/// <summary>pgpass.conf's lines, the password setup makes, PostgreSQL's port and its installer's command line.</summary>
public class PostgresRulesTests
{
    [Test]
    public void A_lines_fields_are_read_with_their_escapes()
    {
        PgPassRules.Fields(@"localhost:5432:*:tinapayanmms:pa\:ss\\word").Should().Equal("localhost", "5432", "*", "tinapayanmms", @"pa:ss\word");
    }

    [Test]
    [Arguments("")]
    [Arguments("# localhost:5432:*:postgres:secret")]
    [Arguments("localhost:5432:postgres:secret")]
    public void A_comment_a_blank_or_a_short_line_isnt_an_entry(string line)
    {
        PgPassRules.Fields(line).Should().BeNull();
    }

    [Test]
    public void The_first_line_that_matches_gives_the_password()
    {
        string[] lines =
        [
            "otherhost:5432:*:tinapayanmms:wrong",
            "localhost:5433:*:tinapayanmms:other-port",
            "*:*:*:tinapayanmms:first",
            "localhost:5432:*:tinapayanmms:second",
        ];

        PgPassRules.PasswordOf(lines, "localhost", 5432, "postgres", "tinapayanmms").Should().Be("first");
        PgPassRules.PasswordOf(lines, "localhost", 5432, "postgres", "postgres").Should().BeNull();
    }

    [Test]
    public void A_written_line_reads_back_the_same()
    {
        var line = PgPassRules.Line("localhost", "*", "*", "postgres", @"a:b\c");

        line.Should().Be(@"localhost:*:*:postgres:a\:b\\c");
        PgPassRules.PasswordOf([line], "localhost", 5433, "postgres", "postgres").Should().Be(@"a:b\c");
    }

    [Test]
    public void A_made_password_is_32_characters_of_its_alphabet_each_time_another()
    {
        var made = Enumerable.Range(0, 50).Select(_ => PasswordGenerator.New()).ToList();

        made.Should().OnlyContain(password => password.Length == 32 && password.All(c => PasswordGenerator.Alphabet.Contains(c)));
        made.Distinct().Should().HaveCount(50);
    }

    [Test]
    public void PostgreSQL_gets_5432_or_the_first_free_port_after_it()
    {
        PostgresPortRules.Choose(_ => true).Should().Be(5432);
        PostgresPortRules.Choose(port => port > 5433).Should().Be(5434);
        PostgresPortRules.Choose(_ => false).Should().BeNull();
    }

    [Test]
    public void An_installed_PostgreSQL_is_tried_on_its_registered_port_then_5432()
    {
        PostgresPortRules.ToTry(5433).Should().Equal(5433, 5432);
        PostgresPortRules.ToTry(5432).Should().Equal(5432);
        PostgresPortRules.ToTry(null).Should().Equal(5432);
    }

    [Test]
    public void The_installer_runs_unattended_on_the_chosen_port_without_Stack_Builder()
    {
        var arguments = PostgresInstallRules.InstallerArguments(5433, "Secret23");

        arguments.Should().Contain("--mode unattended").And.Contain("--unattendedmodeui none")
            .And.Contain("--serverport 5433").And.Contain("--superpassword \"Secret23\"")
            .And.Contain("--disable-components stackbuilder");
        PostgresInstallRules.KeptLine("Secret23").Should().Be("localhost:*:*:postgres:Secret23");
    }

    [Test]
    public void A_password_ending_in_a_backslash_keeps_its_closing_quote()
    {
        PostgresInstallRules.InstallerArguments(5432, @"pa\ss\").Should().EndWith(@"--superpassword ""pa\ss\\""");
        PostgresInstallRules.Unwrapped(PostgresInstallRules.Wrapped(@"-x\")).Should().Be(@"-x\");
        PostgresInstallRules.Unwrapped("plain").Should().Be("plain");
    }

    [Test]
    public void A_password_with_a_double_quote_is_refused()
    {
        PostgresInstallRules.PasswordProblem("se\"cret").Should().Contain("double quote");
        PostgresInstallRules.PasswordProblem("secret").Should().BeNull();
    }
}
