using System.Text.Json.Nodes;
using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.ApplicationCore.Tests.Rules;

/// <summary>
/// A version's snapshot keeps the names sub-recipes had before 2026-12-05 (SubAssemblyId, SubAssemblyName,
/// GoesIntoSubAssemblyId), as every snapshot in the database has them: read from JSON written as the app wrote it then, and
/// written under them still. A round trip through ToJson can't tell, since it writes and reads under the same names.
/// </summary>
public class ProductVersionStoredNamesTests
{
    /// <summary>
    /// A schema 7 snapshot as the app wrote it before the rename: a dough with the sponge on its lines, a schema 4 starter
    /// that went whole into the sponge, and packaging linked to a set.
    /// </summary>
    private const string Stored = """
        {
          "Schema": 7,
          "ProductName": "Spanish Bread",
          "QuantityRequired": 1,
          "Sections": [
            {
              "SubAssemblyId": 100, "SubAssemblyName": "Spanish Bread Dough", "IsOwn": true,
              "Role": { "Id": 1, "Name": "Dough", "SortOrder": 1, "IsPackaging": false, "IsProductOwned": true },
              "AuthoredField": "WeightPerPiece", "AuthoredValue": 70,
              "Lines": [ { "IngredientId": 1, "Grams": 1000, "IsFormulaBase": true } ], "AddIns": [],
              "SectionLines": [ { "SubAssemblyId": 200, "Grams": 400, "Position": 1 } ]
            },
            {
              "SubAssemblyId": 200, "SubAssemblyName": "Spanish Bread Sponge", "IsOwn": true,
              "Role": { "Id": 2, "Name": "Sponge", "SortOrder": 2, "IsPackaging": false, "IsProductOwned": true },
              "AuthoredField": "WeightPerPiece", "AuthoredValue": 0,
              "Lines": [ { "IngredientId": 1, "Grams": 400, "IsFormulaBase": false } ], "AddIns": []
            },
            {
              "SubAssemblyId": 300, "SubAssemblyName": "Spanish Bread Starter", "IsOwn": true,
              "Role": { "Id": 3, "Name": "Starter", "SortOrder": 3, "IsPackaging": false, "IsProductOwned": true },
              "AuthoredField": "WeightPerPiece", "AuthoredValue": 0,
              "Lines": [ { "IngredientId": 1, "Grams": 30, "IsFormulaBase": false } ], "AddIns": [],
              "GoesIntoSubAssemblyId": 200
            }
          ],
          "PackagingLink": { "SubAssemblyId": 400, "Name": "Bread Bag Set" }
        }
        """;

    [Test]
    public void A_snapshot_stored_before_the_rename_reads_its_sub_recipes()
    {
        var read = ProductVersionContent.FromJson(Stored);

        read.Sections.Select(s => (s.SubRecipeId, s.SubRecipeName)).Should().Equal(
            (100, "Spanish Bread Dough"), (200, "Spanish Bread Sponge"), (300, "Spanish Bread Starter"));
        read.Sections[0].SectionLines!.Select(l => l.SubRecipeId).Should().Equal(200);
        read.Sections[1].SectionLines!.Select(l => (l.SubRecipeId, l.Grams)).Should().Equal(
            [(300, 30m)], "the starter that went whole into the sponge is read as a line of its whole batch there");
        read.PackagingLink!.SubRecipeId.Should().Be(400);
    }

    [Test]
    public void A_snapshot_is_written_under_the_names_stored_before_the_rename()
    {
        var content = new ProductVersionContent
        {
            ProductName = "Spanish Bread",
            Sections =
            [
                new VersionSection(100, "Spanish Bread Dough", true, new VersionRole(1, "Dough", 1, false, true),
                    UsageAuthoredField.WeightPerPiece, 70m, [new VersionLine(1, 1000m, true, null)], [],
                    GoesIntoSubRecipeId: 200, SectionLines: [new VersionSectionLine(200, 400m, null, 1)]),
            ],
            PackagingLink = new VersionPackagingLink(null, 400, "Bread Bag Set"),
        };

        var json = JsonNode.Parse(content.ToJson())!;

        var section = json["Sections"]![0]!.AsObject();
        section.Select(p => p.Key).Should().Contain(["SubAssemblyId", "SubAssemblyName", "GoesIntoSubAssemblyId"])
            .And.NotContain(["SubRecipeId", "SubRecipeName", "GoesIntoSubRecipeId"]);
        section["SectionLines"]![0]!.AsObject().Select(p => p.Key).Should().Contain("SubAssemblyId").And.NotContain("SubRecipeId");
        json["PackagingLink"]!.AsObject().Select(p => p.Key).Should().Contain("SubAssemblyId").And.NotContain("SubRecipeId");
    }
}
