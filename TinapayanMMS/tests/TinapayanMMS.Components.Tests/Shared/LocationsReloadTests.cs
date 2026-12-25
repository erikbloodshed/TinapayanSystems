using AwesomeAssertions;
using TinapayanMMS.Components.Pages.Settings;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.Components.Tests.Shared;

/// <summary>What EverySaveAnnouncesTests counts on: a sublocation a posting adds is told of as Stock.</summary>
public class LocationsReloadTests
{
    [Test]
    public void Settings_Locations_hears_of_a_sublocation_a_posting_added()
    {
        using var page = new Locations();

        page.ReloadsOn.Should().Contain([ChangeArea.Locations, ChangeArea.Stock]);
    }
}
