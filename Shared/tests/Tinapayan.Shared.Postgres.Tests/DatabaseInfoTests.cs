using AwesomeAssertions;

namespace Tinapayan.Shared.Postgres.Tests;

/// <summary>Where About says an app's database is. PostgreSQL's version is read in TinapayanMMS's ServerAboutWireTests.</summary>
public class DatabaseInfoTests
{
    [Test]
    [Arguments("Host=localhost;Database=business;Username=cafe", null, 5432)]
    [Arguments("Host=office-pc;Port=5433;Database=business;Username=cafe", "office-pc", 5433)]
    public void The_server_is_named_by_its_PC_and_port_this_one_too(string connection, string? pc, int port)
    {
        var place = new DatabaseInfo(connection, "cafe").Place;

        place.Should().Be(new Core.Interfaces.DatabasePlace("business", "cafe", $"{pc ?? Environment.MachineName}, port {port}"));
    }
}
