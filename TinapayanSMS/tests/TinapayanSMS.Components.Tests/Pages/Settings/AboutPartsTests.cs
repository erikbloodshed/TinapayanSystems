using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Interfaces;
using TinapayanSMS.Components.Tests.Fixtures;

namespace TinapayanSMS.Components.Tests.Pages.Settings;

/// <summary>Settings' About in this app: the app, then the database it has open.</summary>
public class AboutPartsTests
{
    [Test]
    public async Task It_tells_of_the_app_and_its_database()
    {
        await using var context = AppServices.NewContext();

        List<IAboutPart> parts = [.. context.Services.GetServices<IAboutPart>()];

        parts.Select(part => part.Title).Should().Equal("TinapayanSMS", "Database");
        var database = parts[1].Known.ToDictionary(fact => fact.Label, fact => fact.Value);
        database["Name"].Should().Be(new Npgsql.NpgsqlConnectionStringBuilder(AppServices.ConnectionString).Database);
        database["Section"].Should().Be("sms");
        database["Server"].Should().StartWith(Environment.MachineName);
    }
}
