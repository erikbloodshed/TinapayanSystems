using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Npgsql;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Infrastructure.Services;

namespace TinapayanRMS.Infrastructure.Tests.Services;

/// <summary>
/// The app's account on the test server: ready with the runner's own password file, in need of setting up with no
/// password for it, a wrong one or no such role, not answering where no server is, and a wrong postgres password refused
/// with nothing changed. The role can't be made here (the tests' role may not make roles, and postgres's password isn't
/// theirs): what's checked of setting up is an account that's there already, as the test role is, signing in as it with
/// its own password where postgres would, and that account's password kept for a user who has none. Each test has a
/// password file of its own, in a folder of its own; none touches a database.
/// </summary>
public sealed class ServerAccountTests : IDisposable
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private static readonly NpgsqlConnectionStringBuilder App = new(
        new ConfigurationBuilder().SetBasePath(AppContext.BaseDirectory).AddJsonFile("appsettings.json", optional: false).Build()
            .GetConnectionString("Default"));

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tinapayanrms-server-account-tests", Guid.NewGuid().ToString("N"));

    private string PassFile => Path.Combine(_folder, "pgpass.conf");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>The app's connection string with this test's password file, and the role and port given.</summary>
    private string Connection(string? role = null, int? port = null) =>
        new NpgsqlConnectionStringBuilder(App.ConnectionString) { Passfile = PassFile, Username = role ?? App.Username, Port = port ?? App.Port }.ConnectionString;

    /// <summary>The test role's password, from the runner's own password file.</summary>
    private static string RolePassword() =>
        PasswordFile.Find(PasswordFile.DefaultPath(), App.Host!, App.Port, "postgres", App.Username!)
        ?? throw new InvalidOperationException("The runner's password file has no password for the test role.");

    [Test]
    public async Task The_apps_account_signs_in_with_the_runners_own_password_file()
    {
        (await new ServerAccount(App.ConnectionString).CheckAsync(Cancellation)).Should().Be(ServerAccess.Ready);
    }

    [Test]
    public async Task With_no_password_for_the_account_it_needs_setting_up()
    {
        // Empty: Npgsql reads a file the connection string names, and refuses one that isn't there. With none named, it
        // reads the user's own when there is one, as on a new PC, where there isn't.
        Directory.CreateDirectory(_folder);
        await File.WriteAllTextAsync(PassFile, "", Cancellation);

        (await new ServerAccount(Connection()).CheckAsync(Cancellation)).Should().Be(ServerAccess.NoAccount);
    }

    [Test]
    public async Task With_a_wrong_password_for_the_account_it_needs_setting_up()
    {
        PasswordFile.Keep(PassFile, App.Host!, App.Port, App.Username!, "not the password");

        (await new ServerAccount(Connection()).CheckAsync(Cancellation)).Should().Be(ServerAccess.NoAccount);
    }

    [Test]
    public async Task An_account_that_isnt_there_needs_setting_up()
    {
        PasswordFile.Keep(PassFile, App.Host!, App.Port, "tinapayanrms_no_such_role", "any");

        (await new ServerAccount(Connection("tinapayanrms_no_such_role")).CheckAsync(Cancellation)).Should().Be(ServerAccess.NoAccount);
    }

    [Test]
    public async Task Where_no_server_listens_nothing_answers()
    {
        (await new ServerAccount(Connection(port: 1)).CheckAsync(Cancellation)).Should().Be(ServerAccess.NotAnswering);
    }

    [Test]
    public async Task A_wrong_postgres_password_is_refused_and_changes_nothing()
    {
        var setUp = () => new ServerAccount(Connection()).SetUpAsync("not the password", Cancellation);

        await setUp.Should().ThrowAsync<BusinessRuleException>().WithMessage(ServerAccount.WrongSuperuserPasswordText);
        File.Exists(PassFile).Should().BeFalse();
    }

    [Test]
    public async Task An_account_there_already_is_left_as_it_was_and_its_own_password_is_kept_for_this_user()
    {
        // The test role standing in for postgres, as it may see pg_roles: it finds itself there.
        var account = new ServerAccount(Connection(), superuser: App.Username!);

        (await account.SetUpAsync(RolePassword(), Cancellation)).Should().Be(AccountSetUp.AlreadyThere);
        File.Exists(PassFile).Should().BeFalse("nothing changes for an account that's there already");

        var wrong = () => account.KeepPasswordAsync("not the password", Cancellation);
        await wrong.Should().ThrowAsync<BusinessRuleException>().WithMessage($"That isn't the password of TinapayanRMS's PostgreSQL account, {App.Username}.");
        File.Exists(PassFile).Should().BeFalse();

        await account.KeepPasswordAsync(RolePassword(), Cancellation);
        PasswordFile.Find(PassFile, App.Host!, App.Port, "tinapayanrms", App.Username!).Should().Be(RolePassword());
        (await account.CheckAsync(Cancellation)).Should().Be(ServerAccess.Ready);
    }
}