using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.ApplicationCore.Tests.Rules;

/// <summary>
/// A version's sections' places among their role's (VersionSection.SortOrder, schema 7): listed as a change when a role's
/// sections come in another order, not when the same order is only given places, and kept through the JSON.
/// </summary>
public class ProductVersionTabOrderTests
{
    private const int Ube = 1;
    private const int Cheese = 2;
    private static readonly VersionRole Filling = new(2, "Filling", 2, false, true);

    /// <summary>Ensaymada's two fillings, Ube's sub-assembly saved before Cheese's, at the places given (null for none).</summary>
    private static ProductVersionContent Ensaymada(int? ubePlace, int? cheesePlace) => new()
    {
        ProductName = "Ensaymada",
        QuantityRequired = 1,
        Sections =
        [
            new VersionSection(200, "Ensaymada Filling: Ube", true, Filling, UsageAuthoredField.WeightPerPiece, 10m, [new VersionLine(Ube, 200m, false, null)], [],
                Label: "Ube", SortOrder: ubePlace),
            new VersionSection(300, "Ensaymada Filling: Cheese", true, Filling, UsageAuthoredField.WeightPerPiece, 5m, [new VersionLine(Cheese, 100m, false, null)], [],
                Label: "Cheese", SortOrder: cheesePlace),
        ],
        Materials =
        [
            new VersionMaterial(Ube, "Ube Halaya", RawMaterialType.Ingredient, null, 0.2m, 0.2m, []),
            new VersionMaterial(Cheese, "Cheese", RawMaterialType.Ingredient, null, 0.3m, 0.3m, []),
        ],
    };

    [Test]
    public void A_roles_sections_in_another_order_are_listed()
    {
        ProductVersionRules.Changes(Ensaymada(null, null), Ensaymada(2, 1))
            .Should().Equal("Filling sections reordered: Filling: Cheese, Filling: Ube");
        ProductVersionRules.Changes(Ensaymada(2, 1), Ensaymada(1, 2))
            .Should().Equal("Filling sections reordered: Filling: Ube, Filling: Cheese");
    }

    [Test]
    public void The_same_order_given_places_is_no_change()
    {
        ProductVersionRules.IsSameRecipe(Ensaymada(null, null), Ensaymada(1, 2)).Should().BeTrue();
    }

    [Test]
    public void A_snapshot_keeps_its_places_and_an_older_one_has_none()
    {
        var read = ProductVersionContent.FromJson(Ensaymada(2, 1).ToJson());

        read.Sections.Select(s => s.SortOrder).Should().Equal(2, 1);
        ProductVersionContent.FromJson(Ensaymada(null, null).ToJson()).Sections.Should().OnlyContain(s => s.SortOrder == null);
        (Ensaymada(2, 1).ToJson().Split("\"SortOrder\"").Length - Ensaymada(null, null).ToJson().Split("\"SortOrder\"").Length).Should().Be(2, "a section with no place writes none, its role's own aside");
    }
}
