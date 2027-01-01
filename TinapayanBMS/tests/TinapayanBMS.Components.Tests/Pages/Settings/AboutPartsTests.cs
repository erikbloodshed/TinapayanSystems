using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Interfaces;
using TinapayanBMS.ApplicationCore.Mms;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Components.Tests.Fixtures;

namespace TinapayanBMS.Components.Tests.Pages.Settings;

/// <summary>Settings' About in this app: the app, the database it has open, and where it reaches the business's other apps, never with a key.</summary>
public class AboutPartsTests
{
    [Test]
    public async Task It_tells_of_the_app_its_database_and_the_other_apps_but_no_key()
    {
        await using var context = AppServices.NewContext();
        new MmsSettings("https://office-pc:5292", "the-key", "AA:BB").WriteTo(context.Services.GetRequiredService<IViewStateStore>());

        List<IAboutPart> parts = [.. context.Services.GetServices<IAboutPart>()];

        parts.Select(part => part.Title).Should().Equal("TinapayanBMS", "Database", "Connected To");
        var database = parts[1].Known.ToDictionary(fact => fact.Label, fact => fact.Value);
        database["Name"].Should().Be(new Npgsql.NpgsqlConnectionStringBuilder(AppServices.ConnectionString).Database);
        database["Section"].Should().Be("bms");
        database["Server"].Should().StartWith(Environment.MachineName);
        parts[2].Known.Should().Equal(
            new AboutFact("Recipe API", RmsSettings.DefaultAddress), new AboutFact("Sales Order API", "Not connected"), new AboutFact("MMS Server", "https://office-pc:5292"));
        parts.SelectMany(part => part.Known).Should().NotContain(fact => fact.Value.Contains("the-key"));
    }
}
