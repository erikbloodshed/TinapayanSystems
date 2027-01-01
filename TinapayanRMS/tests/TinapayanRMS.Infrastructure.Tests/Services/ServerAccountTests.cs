using System.Net;
using System.Net.Sockets;
using AwesomeAssertions;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Postgres;

namespace TinapayanRMS.Infrastructure.Tests.Services;

/// <summary>
/// The app's account on the test server: ready with the runner's own password file, in need of setting up with no
/// password for it, a wrong one or no such role, not answering where no server is, and a wrong postgres password refused
/// with nothing changed. The role can't be made here (the tests' role may not make roles, and postgres's password isn't
/// theirs): what's checked of setting up is an account that's there already, as the test role is, signing in as it with
/// its own password where postgres would, and that account's password kept for a user who has none. A refusal that comes
/// as a reset connection, as PostgreSQL on Windows sent some under load, is tried again through a stand-in server
/// (ResettingServer). Each test has a password file of its own, in a folder of its own; none touches a database.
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
        (await new ServerAccount(App.ConnectionString, "TinapayanRMS").CheckAsync(Cancellation)).Should().Be(ServerAccess.Ready);
    }

    [Test]
    public async Task With_no_password_for_the_account_it_needs_setting_up()
    {
        // Empty: Npgsql reads a file the connection string names, and refuses one that isn't there. With none named, it
        // reads the user's own when there is one, as on a new PC, where there isn't.
        Directory.CreateDirectory(_folder);
        await File.WriteAllTextAsync(PassFile, "", Cancellation);

        (await new ServerAccount(Connection(), "TinapayanRMS").CheckAsync(Cancellation)).Should().Be(ServerAccess.NoAccount);
    }

    [Test]
    public async Task With_a_wrong_password_for_the_account_it_needs_setting_up()
    {
        PasswordFile.Keep(PassFile, App.Host!, App.Port, App.Username!, "not the password");

        (await new ServerAccount(Connection(), "TinapayanRMS").CheckAsync(Cancellation)).Should().Be(ServerAccess.NoAccount);
    }

    [Test]
    public async Task An_account_that_isnt_there_needs_setting_up()
    {
        PasswordFile.Keep(PassFile, App.Host!, App.Port, "tinapayanrms_no_such_role", "any");

        (await new ServerAccount(Connection("tinapayanrms_no_such_role"), "TinapayanRMS").CheckAsync(Cancellation)).Should().Be(ServerAccess.NoAccount);
    }

    [Test]
    public async Task Where_no_server_listens_nothing_answers()
    {
        (await new ServerAccount(Connection(port: 1), "TinapayanRMS").CheckAsync(Cancellation)).Should().Be(ServerAccess.NotAnswering);
    }

    [Test]
    public async Task A_refusal_that_comes_as_a_reset_connection_is_tried_again_and_reads_as_a_refusal()
    {
        await using var server = new ResettingServer(App.Host!, App.Port, resets: 1);
        PasswordFile.Keep(PassFile, App.Host!, server.Port, App.Username!, "not the password");

        (await new ServerAccount(OneTry(server.Port), "TinapayanRMS").CheckAsync(Cancellation)).Should().Be(ServerAccess.NoAccount);
        server.Accepted.Should().Be(2, "the reset one, then the one whose refusal was read");
    }

    [Test]
    public async Task A_wrong_postgres_password_that_comes_as_a_reset_connection_is_refused_as_wrong()
    {
        await using var server = new ResettingServer(App.Host!, App.Port, resets: 1);

        var setUp = () => new ServerAccount(OneTry(server.Port), "TinapayanRMS").SetUpAsync("not the password", Cancellation);

        await setUp.Should().ThrowAsync<BusinessRuleException>().WithMessage(ServerAccount.WrongSuperuserPasswordText);
        server.Accepted.Should().Be(2);
    }

    [Test]
    public async Task A_server_that_resets_every_try_isnt_answering()
    {
        await using var server = new ResettingServer(App.Host!, App.Port, resets: int.MaxValue);
        PasswordFile.Keep(PassFile, App.Host!, server.Port, App.Username!, "not the password");

        (await new ServerAccount(OneTry(server.Port), "TinapayanRMS").CheckAsync(Cancellation)).Should().Be(ServerAccess.NotAnswering);
        server.Accepted.Should().Be(ServerAccount.Tries);
    }

    /// <summary>
    /// <see cref="Connection"/> on <paramref name="port"/>, with Npgsql's own encryption requests off, so that each sign-in
    /// is one connection. With them on, Npgsql signs in up to three times itself before a refusal comes out (asking for
    /// encryption, then not), and the refusals that came as resets on the developer's PC came out of the last of those, a
    /// second or so into the test; one reset on an earlier one left Npgsql waiting for its timeout instead.
    /// </summary>
    private string OneTry(int port) =>
        new NpgsqlConnectionStringBuilder(Connection(port: port)) { SslMode = SslMode.Disable, GssEncryptionMode = GssEncryptionMode.Disable }.ConnectionString;

    [Test]
    public async Task A_wrong_postgres_password_is_refused_and_changes_nothing()
    {
        var setUp = () => new ServerAccount(Connection(), "TinapayanRMS").SetUpAsync("not the password", Cancellation);

        await setUp.Should().ThrowAsync<BusinessRuleException>().WithMessage(ServerAccount.WrongSuperuserPasswordText);
        File.Exists(PassFile).Should().BeFalse();
    }

    [Test]
    public async Task An_account_there_already_is_left_as_it_was_and_its_own_password_is_kept_for_this_user()
    {
        // The test role standing in for postgres, as it may see pg_roles: it finds itself there.
        var account = new ServerAccount(Connection(), "TinapayanRMS", superuser: App.Username!);

        (await account.SetUpAsync(RolePassword(), Cancellation)).Should().Be(AccountSetUp.AlreadyThere);
        File.Exists(PassFile).Should().BeFalse("nothing changes for an account that is there already");

        var wrong = () => account.KeepPasswordAsync("not the password", Cancellation);
        await wrong.Should().ThrowAsync<BusinessRuleException>().WithMessage($"That is not the password of TinapayanRMS's PostgreSQL account, {App.Username}.");
        File.Exists(PassFile).Should().BeFalse();

        await account.KeepPasswordAsync(RolePassword(), Cancellation);
        PasswordFile.Find(PassFile, App.Host!, App.Port, "tinapayanrms", App.Username!).Should().Be(RolePassword());
        (await account.CheckAsync(Cancellation)).Should().Be(ServerAccess.Ready);
    }

    /// <summary>
    /// A server on a port of its own, on this PC's every address (as localhost may be either), that passes each connection
    /// on to the test server, but resets the first <c>resets</c> as the server's refusal (an ErrorResponse, 'E') comes back,
    /// rather than passing it on: as PostgreSQL on Windows did, under load, to a wrong password.
    /// </summary>
    private sealed class ResettingServer : IAsyncDisposable
    {
        private readonly TcpListener _listener = TcpListener.Create(0);
        private readonly CancellationTokenSource _stop = new();
        private readonly List<Task> _connections = [];
        private readonly Task _accepting;
        private int _accepted;

        public ResettingServer(string host, int port, int resets)
        {
            _listener.Start();
            _accepting = AcceptAsync(host, port, resets);
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public int Accepted => Volatile.Read(ref _accepted);

        private async Task AcceptAsync(string host, int port, int resets)
        {
            try
            {
                while (true)
                {
                    var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    var accepted = Interlocked.Increment(ref _accepted);
                    lock (_connections)
                    {
                        _connections.Add(PassOnAsync(client, host, port, reset: accepted <= resets));
                    }
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        private async Task PassOnAsync(TcpClient client, string host, int port, bool reset)
        {
            using (client)
            using (var server = new TcpClient())
            {
                try
                {
                    await server.ConnectAsync(host, port, _stop.Token);
                    await Task.WhenAll(
                        CopyAsync(client.GetStream(), server.GetStream(), resetOnError: null),
                        CopyAsync(server.GetStream(), client.GetStream(), resetOnError: reset ? client : null));
                }
                catch (Exception e) when (e is OperationCanceledException or IOException or SocketException or ObjectDisposedException)
                {
                    // Either end gone, or the test over.
                }
            }
        }

        private async Task CopyAsync(NetworkStream from, NetworkStream to, TcpClient? resetOnError)
        {
            var buffer = new byte[8192];
            int read;
            while ((read = await from.ReadAsync(buffer, _stop.Token)) > 0)
            {
                if (resetOnError is not null && buffer[0] == (byte)'E')
                {
                    // The socket closed with no linger, not its stream, which would shut it down in order first: a reset.
                    resetOnError.Client.LingerState = new LingerOption(true, 0);
                    resetOnError.Client.Close();
                    return;
                }

                await to.WriteAsync(buffer.AsMemory(0, read), _stop.Token);
            }
        }

        public async ValueTask DisposeAsync()
        {
            await _stop.CancelAsync();
            _listener.Stop();
            await _accepting;
            Task[] connections;
            lock (_connections)
            {
                connections = [.. _connections];
            }

            await Task.WhenAll(connections);
            _stop.Dispose();
        }
    }
}