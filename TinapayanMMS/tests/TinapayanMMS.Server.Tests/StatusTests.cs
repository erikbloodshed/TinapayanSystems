using AwesomeAssertions;
using Microsoft.AspNetCore.TestHost;
using TinapayanMMS.UseCases.Status;

namespace TinapayanMMS.Server.Tests;

/// <summary><c>GET /status</c>: which app the server is, for anyone, with no session (docs/plan/server.md).</summary>
public class StatusTests
{
    [Test]
    public async Task Status_names_the_app_and_the_wires_version()
    {
        await using var app = ServerHost.Build([], builder =>
        {
            builder.WebHost.UseTestServer();
            builder.Configuration["ConnectionStrings:Default"] = "Host=localhost;Database=unused;Username=unused";
        });
        await app.StartAsync(TestContext.Current!.Execution.CancellationToken);
        using var client = app.GetTestClient();

        var status = await client.GetFromJsonAsync<ServerStatus>("/status", TestContext.Current!.Execution.CancellationToken);

        status.Should().NotBeNull();
        status!.App.Should().Be("TinapayanMMS");
        status.ApiVersion.Should().Be(ServerStatus.CurrentApiVersion);
        status.Version.Should().NotBeNullOrWhiteSpace();
    }
}
