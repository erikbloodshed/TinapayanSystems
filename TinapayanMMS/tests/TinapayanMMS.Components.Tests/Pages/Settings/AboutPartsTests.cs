using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Tinapayan.Shared.Core.Interfaces;
using TinapayanMMS.Components.Tests.Fixtures;

namespace TinapayanMMS.Components.Tests.Pages.Settings;

/// <summary>Settings' About in this app: the app, then MMS Server, whose own words come over the wire (ServerAboutWireTests).</summary>
public class AboutPartsTests
{
    [Test]
    public async Task It_tells_of_the_app_and_where_it_reaches_MMS_Server()
    {
        await using var context = AppServices.NewContext();

        List<IAboutPart> parts = [.. context.Services.GetServices<IAboutPart>()];

        parts.Select(part => part.Title).Should().Equal("TinapayanMMS", "MMS Server");
        parts[1].Known.Should().Equal(new AboutFact("Address", "https://localhost:5292"));
    }
}
