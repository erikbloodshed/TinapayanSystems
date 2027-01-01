using System.Net;
using System.Net.Sockets;
using AwesomeAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TinapayanMMS.Server.Certificates;
using TinapayanMMS.Server.Discovery;
using TinapayanMMS.Server.Endpoints;
using TinapayanMMS.Setup.Servers;

namespace TinapayanMMS.Server.Tests.Discovery;

/// <summary>
/// Setup finding MMS Server on the business's network and checking it (docs/adr/0030), against the server itself on real
/// sockets: its HTTPS on 127.0.0.1 and its answer to setup's question on a UDP port of the system's choosing, on
/// 127.0.0.1 alone, so no test listens on the PC's network. Setup's question, answer and fingerprint must be the
/// server's own.
/// </summary>
public class SetupFindsTheServerTests
{
    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    private static async Task<RunningServer> StartAsync()
    {
        var dataFolder = Path.Combine(Path.GetTempPath(), "tinapayanmms-discovery-tests", Guid.NewGuid().ToString("N"));
        var app = ServerHost.Build([], builder => builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=localhost;Database=unused;Username=unused",
            ["Server:DataFolder"] = dataFolder,
            ["Kestrel:Endpoints:Https:Url"] = "https://127.0.0.1:0",
            ["Server:Discovery:Enabled"] = "true",
            ["Server:Discovery:Address"] = "127.0.0.1",
            ["Server:Discovery:Port"] = "0",
        }));
        await app.StartAsync(Cancellation);
        var https = new Uri(app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single());
        var discoveryPort = await app.Services.GetRequiredService<DiscoveryResponder>().Listening.WaitAsync(TimeSpan.FromSeconds(10), Cancellation);
        var fingerprint = ServerCertificate.FingerprintOf(ServerCertificate.LoadOrCreate(dataFolder));
        return new RunningServer(app, https.Port, discoveryPort, fingerprint);
    }

    private sealed record RunningServer(WebApplication App, int HttpsPort, int DiscoveryPort, string Fingerprint) : IAsyncDisposable
    {
        public ValueTask DisposeAsync() => App.DisposeAsync();
    }

    [Test]
    public async Task Setup_finds_the_server_with_its_version_and_the_fingerprint_it_shows_itself()
    {
        await using var server = await StartAsync();

        var found = await ServerFinder.FindAsync(Cancellation, server.DiscoveryPort, IPAddress.Loopback);

        found.Should().ContainSingle();
        found[0].Answered.Should().BeTrue(found[0].Problem);
        found[0].Name.Should().Be(Environment.MachineName);
        found[0].Address.Should().EndWith($":{server.HttpsPort}");
        found[0].Version.Should().Be(StatusEndpoints.Version);
        found[0].Fingerprint.Should().Be(server.Fingerprint, "setup's fingerprint is the one Settings → Server Certificate and Setup-Server.ps1 show");
    }

    [Test]
    public async Task A_server_checked_by_address_shows_its_version_and_fingerprint()
    {
        await using var server = await StartAsync();

        var check = await ServerProbe.CheckAsync($"https://127.0.0.1:{server.HttpsPort}", null, Cancellation);

        check.Answered.Should().BeTrue(check.Problem);
        check.Version.Should().Be(StatusEndpoints.Version);
        check.Fingerprint.Should().Be(server.Fingerprint);
    }

    [Test]
    public async Task A_server_with_another_certificate_than_the_one_trusted_isnt_taken()
    {
        await using var server = await StartAsync();

        var check = await ServerProbe.CheckAsync($"https://127.0.0.1:{server.HttpsPort}", string.Join(':', Enumerable.Repeat("AB", 32)), Cancellation);

        check.Answered.Should().BeFalse();
        check.Problem.Should().Contain("another certificate");
    }

    [Test]
    public async Task An_address_where_nothing_answers_says_so()
    {
        using var unused = new TcpListener(IPAddress.Loopback, 0);
        unused.Start();
        var port = ((IPEndPoint)unused.LocalEndpoint).Port;
        unused.Stop();

        var check = await ServerProbe.CheckAsync($"https://127.0.0.1:{port}", null, Cancellation);

        check.Answered.Should().BeFalse();
        check.Problem.Should().StartWith($"No MMS Server answered at https://127.0.0.1:{port}");
    }

    [Test]
    public async Task Anything_but_setups_question_goes_unanswered()
    {
        await using var server = await StartAsync();
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));

        await udp.SendAsync("TinapayanMMS?1\n"u8.ToArray(), new IPEndPoint(IPAddress.Loopback, server.DiscoveryPort), Cancellation);
        var receiving = udp.ReceiveAsync(Cancellation).AsTask();
        var answered = await Task.WhenAny(receiving, Task.Delay(500, Cancellation)) == receiving;

        answered.Should().BeFalse("only the 256 bytes of setup's question are answered, so an answer is never the larger");
    }
}
