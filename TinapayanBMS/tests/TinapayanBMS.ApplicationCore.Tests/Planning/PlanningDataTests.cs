using AwesomeAssertions;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;

namespace TinapayanBMS.ApplicationCore.Tests.Planning;

/// <summary>What the plan's data keeps of RMS's allergens, tolerances and recipe versions for the schedule and its Batch Sheets.</summary>
public class PlanningDataTests
{
    [Test]
    public void The_allergens_tolerances_and_recipe_versions_come_from_the_copy_each_allergen_once()
    {
        var data = PlanningData.From(
            [new(1, "Pandesal 40g", "Bread", "Production", false, 1), new(2, "Cheese Roll", "Bread", "Production", false, 1)],
            [
                new(1, 1, [], [], RecipeVersion: 3, RecipeVersionSavedAt: new DateTime(2026, 11, 28, 9, 30, 0)),
                new(2, 1, [], []),
            ],
            [
                new(10, "Flour", 1, "Flour", "Purchased", Allergens: ["Wheat"], TolerancePercent: 2m),
                new(11, "Cheese", 2, "Dairy", "Purchased", Allergens: ["Milk"]),
                new(12, "Butter", 2, "Dairy", "Purchased", Allergens: ["Milk"]),
                new(13, "Water", 3, "Liquids", "Purchased"),
            ],
            []);

        data.AllergensOf([10, 11, 12, 13]).Should().Equal("Milk", "Wheat");
        data.AllergensOf([13]).Should().BeEmpty();
        data.Tolerances.Should().Equal(new Dictionary<int, decimal> { [10] = 2m });
        data.Products[1].VersionText.Should().Be("Pandesal 40g v3");
        data.Products[2].VersionText.Should().Be("Cheese Roll", "RMS has no version of it yet");
    }
}
