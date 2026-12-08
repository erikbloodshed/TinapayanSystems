using AwesomeAssertions;
using Microsoft.Extensions.Configuration;

namespace TinapayanMMS.Server.Tests;

/// <summary>ServerHost's settings: what a run sets for itself wins over server.json, so a check can point at a scratch database.</summary>
public class ServerHostTests
{
    [Test]
    public async Task The_command_line_wins_over_server_json()
    {
        await using var app = ServerHost.Build(["--ConnectionStrings:Default=Host=localhost;Database=scratch;Username=tinapayanmms"]);

        app.Configuration.GetConnectionString("Default").Should().Contain("Database=scratch");
    }
}
