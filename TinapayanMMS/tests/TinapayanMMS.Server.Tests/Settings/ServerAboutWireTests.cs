using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Server.Tests.Fixtures;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Status;

namespace TinapayanMMS.Server.Tests.Settings;

/// <summary>What Settings' About is told of MMS Server and its database: for anyone signed in, and nobody else.</summary>
[NotInParallel(DatabaseCollection.Name)]
[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]
public class ServerAboutWireTests(DatabaseFixture fixture) : WireTestBase(fixture)
{
    [Test]
    public async Task Anyone_signed_in_is_told_the_servers_PC_and_its_database()
    {
        await SeedUserAsync("clerk", rights: [Right(AccessArea.Items)]);
        using var pc = NewPc();
        await On<ISignIn>(pc).SignInAsync(new SignInRequest("clerk", TestPassword, "STORE"), Cancellation);

        var about = await On<IServerAbout>(pc).GetAsync(Cancellation);

        about.Computer.Should().Be(Environment.MachineName);
        about.DotNet.Should().Be(Environment.Version.ToString());
        about.Database.Should().Be(new Npgsql.NpgsqlConnectionStringBuilder(ConnectionString).Database);
        about.Section.Should().Be("mms");
        about.DatabaseServer.Should().StartWith(Environment.MachineName);
        about.PostgresVersion.Should().StartWith("19");
        about.Version.Should().NotBeNullOrWhiteSpace();
    }

    [Test]
    public async Task Nobody_signed_in_is_told_nothing()
    {
        using var pc = NewPc();

        var ask = () => On<IServerAbout>(pc).GetAsync(Cancellation);

        await ask.Should().ThrowAsync<NotSignedInException>();
    }
}
