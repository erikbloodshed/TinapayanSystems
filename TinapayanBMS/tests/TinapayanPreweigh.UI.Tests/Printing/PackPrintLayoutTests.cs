using System.Windows;
using System.Windows.Controls;
using AwesomeAssertions;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;
using TinapayanPreweigh.UI.Printing;
using TinapayanPreweigh.UI.Tests.Fixtures;

namespace TinapayanPreweigh.UI.Tests.Printing;

/// <summary>A recorded session's printout: the labels 21 to a page, and a weighing sheet that runs on to more pages when long.</summary>
public class PackPrintLayoutTests
{
    // An A4 page's printable area at 96 dpi, less 1 cm margins.
    private static readonly Size A4 = new(718, 1047);

    // Each mix: a whole batch and a half one, each in two groups.
    private static readonly (int Number, decimal Fraction)[] Batches = [(1, 1m), (2, 0.5m)];
    private static readonly string[] Groups = ["Main", "Wet"];

    private static PrepSession Session(int mixes, int linesPerMix)
    {
        var id = 100;
        var weighed = new DateTime(2026, 11, 2, 5, 30, 0);
        return new PrepSession
        {
            PreparedAt = weighed,
            Source = PrepSource.Mixes,
            SourceDescription = "Test",
            Packs =
            [
                .. Enumerable.Range(1, mixes).SelectMany(m => Batches.SelectMany(batch => Groups.Select(group => new Pack
                {
                    Id = ++id,
                    RmsSubAssemblyId = m,
                    MixName = $"Mix {m}",
                    RoleName = "Dough",
                    BatchNumber = batch.Number,
                    BatchFraction = batch.Fraction,
                    GroupName = group,
                    TotalGrams = linesPerMix * 100m * batch.Fraction,
                    PreparedAt = weighed,
                    UseBy = group == "Wet" ? weighed.AddHours(12) : null,
                    Lines = [.. Enumerable.Range(0, linesPerMix).Select(i => new PackLine { IngredientName = $"Ingredient {i}", Grams = 100m * batch.Fraction, SortOrder = i })],
                }))),
            ],
        };
    }

    [Fact]
    public void The_labels_go_21_to_a_page_one_per_pack()
    {
        StaThread.Run(() =>
        {
            // 7 mixes of 1½ batches in 2 groups: 28 packs, so 21 on the first page and 7 on the second.
            var layout = new PackPrintLayout(Session(mixes: 7, linesPerMix: 2), PackPrintKind.Labels, A4);

            layout.PageCount.Should().Be(2);
            ((Grid)layout.BuildPage(1)).Children.Count.Should().Be(21);
            ((Grid)layout.BuildPage(2)).Children.Count.Should().Be(7);
            layout.DocumentName.Should().Be("Test — Labels");
        });
    }

    [Fact]
    public void A_short_sheet_fits_a_page_and_a_long_one_runs_on()
    {
        StaThread.Run(() =>
        {
            new PackPrintLayout(Session(mixes: 1, linesPerMix: 3), PackPrintKind.Sheet, A4).PageCount.Should().Be(1);

            var longSheet = new PackPrintLayout(Session(mixes: 6, linesPerMix: 12), PackPrintKind.Sheet, A4);
            longSheet.PageCount.Should().BeGreaterThan(1);
            for (var page = 1; page <= longSheet.PageCount; page++)
            {
                var built = longSheet.BuildPage(page);
                built.Measure(A4);
                built.DesiredSize.Height.Should().BeLessThanOrEqualTo(A4.Height);
            }
        });
    }
}
