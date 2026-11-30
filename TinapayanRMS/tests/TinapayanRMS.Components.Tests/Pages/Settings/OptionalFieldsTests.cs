using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Components.Pages.Settings;
using TinapayanRMS.Components.Tests.Fixtures;
using CostingDefaults = TinapayanRMS.Domain.Entities.CostingDefaults;

namespace TinapayanRMS.Components.Tests.Pages.Settings;

/// <summary>Settings → Optional Fields drawn as the window draws it, over the shop's settings held in memory.</summary>
public class OptionalFieldsTests
{
    [Test]
    public async Task It_has_a_box_for_each_optional_field_ticked_as_saved_and_a_tab_of_its_own()
    {
        var saved = new InMemoryCostingDefaults(new CostingDefaults { ShowTolerance = true });
        await using var context = AppServices.NewContext();
        context.Services.AddSingleton<ICostingDefaultsRepository>(saved);
        context.RenderingAsTheWebView();

        var page = context.Render<OptionalFields>();

        await page.WaitForAssertionAsync(() =>
            page.FindAll(".e-checkbox-wrapper").Select(box => (box.TextContent.Trim(), box.QuerySelector(".e-check") is not null))
                .Should().Equal(("Allergens", false), ("Tolerance %", true)));
        page.FindAll(".settings-tab").Select(tab => tab.TextContent).Should().ContainInOrder("Costing Defaults", "Optional Fields");
    }

    private sealed class InMemoryCostingDefaults(CostingDefaults defaults) : ICostingDefaultsRepository
    {
        public Task<CostingDefaults> GetAsync(CancellationToken cancellationToken) => Task.FromResult(defaults);

        public Task SetAsync(CostingDefaults value, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task SetOptionalFieldsAsync(bool showAllergens, bool showTolerance, CancellationToken cancellationToken)
        {
            (defaults.ShowAllergens, defaults.ShowTolerance) = (showAllergens, showTolerance);
            return Task.CompletedTask;
        }
    }
}
