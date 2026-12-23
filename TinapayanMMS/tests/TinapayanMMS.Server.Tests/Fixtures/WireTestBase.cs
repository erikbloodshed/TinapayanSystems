using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.Client;
using TinapayanMMS.Client.Changes;
using TinapayanMMS.Client.Connection;
using TinapayanMMS.Tests.Common.Fixtures;

namespace TinapayanMMS.Server.Tests.Fixtures;

/// <summary>
/// MMS Server in memory on the project's database, and an app's side of the wire to it: each "PC" (<see cref="NewPc"/>) a
/// connection and a session of its own, its use cases TinapayanMMS.Client's, as the app's are (docs/adr/0014).
/// </summary>
public abstract class WireTestBase(DatabaseFixtureBase fixture) : PersistenceTestBase(fixture)
{
    private WebApplication? _server;

    /// <summary>The server's settings beside the database's: its folders, and what a test sets for itself.</summary>
    protected virtual IReadOnlyDictionary<string, string?> ServerSettings { get; } = new Dictionary<string, string?>
    {
        ["Server:DataFolder"] = Path.Combine(Path.GetTempPath(), "tinapayanmms-server-tests"),
        ["Backups:Folder"] = Path.Combine(Path.GetTempPath(), "tinapayanmms-server-tests", "Backups"),
    };

    [Before(Test)]
    public async Task StartServerAsync()
    {
        _server = ServerHost.Build([], builder =>
        {
            builder.WebHost.UseTestServer();
            builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(ServerSettings) { ["ConnectionStrings:Default"] = ConnectionString });
        });
        await _server.StartAsync(Cancellation);
    }

    [After(Test)]
    public async Task StopServerAsync()
    {
        if (_server is not null)
        {
            await _server.StopAsync(CancellationToken.None);
            await _server.DisposeAsync();
        }
    }

    /// <summary>An app on a PC of its own: its own connection and session to the in-memory server.</summary>
    protected ServiceProvider NewPc()
    {
        var services = new ServiceCollection();
        var session = new SessionToken();
        services.AddSingleton(session);
        services.AddSingleton(new ServerConnection(new ServerOptions(new Uri("http://localhost")), session, NewServerHandler()));
        services.AddUseCaseClients();
        services.AddSingleton(provider => new ChangeFeedClient(provider.GetRequiredService<ServerConnection>(), session, NewServerHandler));
        return services.BuildServiceProvider();
    }

    /// <summary>A way to the in-memory server, in place of the network's.</summary>
    protected HttpMessageHandler NewServerHandler() => _server!.GetTestServer().CreateHandler();

    /// <summary>Another of the shop's apps, calling with <paramref name="key"/> (docs/adr/0038); none for no key.</summary>
    protected HttpClient NewCaller(string? key)
    {
        var caller = _server!.GetTestServer().CreateClient();
        if (key is not null)
        {
            caller.DefaultRequestHeaders.Add("X-Api-Key", key);
        }

        return caller;
    }

    protected static T On<T>(ServiceProvider pc)
        where T : notnull => pc.GetRequiredService<T>();
}
