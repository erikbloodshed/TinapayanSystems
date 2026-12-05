using System.Globalization;
using AwesomeAssertions;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Presentation.Batches;

namespace TinapayanRMS.Presentation.Tests.Batches;

/// <summary>A batch's kit sheet: a table for each kit, the batch's own last under its sub-recipe's name, with each line's grams a batch and in all.</summary>
public class KitSheetTests
{
    private static readonly Kit Dry = new() { Id = 1, Name = "Dry", SortOrder = 1 };

    private static readonly BatchSource UbeFilling = new(20, "Ube Filling", "Filling", 2, [new("Ube Halaya", 500m, null, 3), new("Sugar", 100.25m, Dry.Id, 5)]);

    private static readonly Batch Filling = new("20|", UbeFilling, "Ube Filling", ["Ube Roll", "Ube Pandesal"], UbeFilling.Lines, 0);

    [Test]
    public void It_has_a_table_for_each_kit_with_the_grams_a_batch_and_in_all()
    {
        var sheet = KitSheet.Of(Filling, [Dry], 2m, new DateTime(2026, 12, 5, 9, 30, 0));

        sheet.Title.Should().Be("Ube Filling × 2");
        sheet.Lines.Should().Equal("Filling · Batches · the kits for 2 batches", "For Ube Roll, Ube Pandesal");
        sheet.Tables.Select(t => t.Heading).Should().Equal("Dry", "Ube Filling");
        sheet.Tables[0].Columns.Select(c => c.Header).Should().Equal("Ingredient", "Per Batch (g)", "Total (g)", "Weighed");
        sheet.Tables[0].Rows.Single().Should().Equal("Sugar", 100.25m.ToString("N1", CultureInfo.CurrentCulture), 200.5m.ToString("N1", CultureInfo.CurrentCulture), "");
        sheet.Tables[1].Total.Should().Equal("Total", 500m.ToString("N1", CultureInfo.CurrentCulture), 1000m.ToString("N1", CultureInfo.CurrentCulture), "");
    }

    [Test]
    public void One_batch_is_named_without_a_count() =>
        KitSheet.Of(Filling, [Dry], 1m, DateTime.Now).Title.Should().Be("Ube Filling");
}
