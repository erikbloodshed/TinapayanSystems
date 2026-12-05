using System.Collections.ObjectModel;
using AwesomeAssertions;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.Presentation.Shared;
using TinapayanRMS.Presentation.SubRecipes;

namespace TinapayanRMS.Presentation.Tests.SubRecipes;

/// <summary>The Sub-Recipes form's Kits table and the printout's Kit column, from the lines as they stand.</summary>
public class SubRecipeKitsTests
{
    private static readonly RawMaterial Flour = new() { Id = 11, Name = "Bread Flour", Type = RawMaterialType.Ingredient };
    private static readonly RawMaterial Milk = new() { Id = 12, Name = "Milk", Type = RawMaterialType.Ingredient };
    private static readonly RawMaterial Yeast = new() { Id = 13, Name = "Yeast", Type = RawMaterialType.Ingredient };

    private static readonly List<Kit> Kits = [new() { Id = 1, Name = "Dry", SortOrder = 0 }, new() { Id = 2, Name = "Wet", SortOrder = 1 }];

    private static List<string> Totals(SubRecipeKits kits) =>
        [.. kits.Kits.Select(k => $"{k.Kit?.Name ?? "Own"} {k.LineCount} {k.Grams:0.#} {k.Percent:0.#}")];

    [Test]
    public void The_lines_are_totalled_by_kit_and_follow_a_kit_picked()
    {
        ObservableCollection<IngredientLineRow> lines = [new(Flour, 600m, kitId: 1), new(Milk, 300m, kitId: 2), new(Yeast, 100m)];
        var kits = new SubRecipeKits(lines, Kits);

        Totals(kits).Should().Equal("Dry 1 600 60", "Wet 1 300 30", "Own 1 100 10");

        lines[2].KitId = 1;

        Totals(kits).Should().Equal("Dry 2 700 70", "Wet 1 300 30");
    }

    [Test]
    public void With_no_kit_picked_there_s_no_table_and_the_printout_has_no_kit_column()
    {
        ObservableCollection<IngredientLineRow> lines = [new(Flour, 600m), new(Milk, 300m)];
        var kits = new SubRecipeKits(lines, Kits);
        var table = new PrintedTable(null, [new("Ingredient")], [["Bread Flour"], ["Milk"]]) { Total = ["Total"] };

        kits.HasKits.Should().BeFalse();
        kits.WithKitColumn(table, "Sweet Dough").Should().BeSameAs(table);

        lines[1].KitId = 2;

        var printed = kits.WithKitColumn(table, "Sweet Dough");
        printed.Columns.Select(c => c.Header).Should().Equal("Ingredient", "Kit");
        printed.Rows.Select(r => string.Join("|", r)).Should().Equal("Bread Flour|Sweet Dough", "Milk|Wet");
        printed.Total.Should().Equal("Total", "");
    }
}
