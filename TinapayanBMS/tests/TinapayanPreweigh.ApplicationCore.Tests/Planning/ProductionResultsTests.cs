using AwesomeAssertions;
using TinapayanPreweigh.ApplicationCore.Planning;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.ApplicationCore.Tests.Planning;

/// <summary>Production Results, the saved plans' results by product category in pieces: RMS's ProductionResultsAnalysisTests, ported.</summary>
public class ProductionResultsTests
{
    private static readonly Dictionary<int, PlanProduct> Products = new()
    {
        [10] = new PlanProduct(10, "Pandesal", [], "Breads", QuantityRequired: 1, WastagePercent: 3m),
        [11] = new PlanProduct(11, "Ensaymada Box of 8", [], "Breads", QuantityRequired: 8, WastagePercent: 3m),
        [12] = new PlanProduct(12, "Chiffon", [], "Cakes", QuantityRequired: 1, WastagePercent: 5m),
        [13] = new PlanProduct(13, "Cookie", [], null, QuantityRequired: 1, WastagePercent: 3m),
    };

    [Fact]
    public void Results_add_up_by_category_in_pieces_and_leave_out_lines_with_nothing_made_typed()
    {
        SavedPlan[] plans =
        [
            Plan(1, Line(10, 1000m, made: 950m, left: 40m), Line(11, 10m, made: 10m), Line(12, 20m)),
            Plan(2, Line(10, 500m, made: 500m, left: 10m), Line(13, 100m, made: 90m)),
            Plan(3, Line(12, 10m, made: 9m, left: 1m)),
        ];

        var rows = ProductionResults.Analyse(plans, Products);

        rows.Select(r => (r.Category, r.Plans, r.PlannedPieces, r.MadePieces, r.LeftoverPieces, r.WastagePercent)).Should().Equal(
            ("Breads", 2, 1580m, 1530m, 50m, 3m),
            ("Cakes", 1, 10m, 9m, 1m, 5m),
            ("Uncategorized", 1, 100m, 90m, 0m, 3m));

        // Breads: 50 of 1,580 short is 3.16%, a hair over the 3% wastage; Cakes: 1 of 10 is 10%, over its 5%.
        rows[0].ShortPercent.Should().BeApproximately(3.1646m, 0.0001m);
        rows[0].LeftoverPercent.Should().BeApproximately(3.2680m, 0.0001m);
        rows[0].IsShortOverWastage.Should().BeTrue();
        rows[1].Note.Should().Be("Short by more than its Wastage %");
    }

    [Fact]
    public void A_category_making_more_than_planned_is_short_by_less_than_0_and_not_over_its_wastage()
    {
        var rows = ProductionResults.Analyse([Plan(1, Line(10, 100m, made: 104m))], Products);

        rows.Single().ShortPercent.Should().Be(-4m);
        rows.Single().IsShortOverWastage.Should().BeFalse();
        rows.Single().Note.Should().BeEmpty();
    }

    [Fact]
    public void A_product_the_copy_no_longer_has_is_left_out()
    {
        ProductionResults.Analyse([Plan(1, Line(99, 100m, made: 80m))], Products).Should().BeEmpty();
    }

    private static SavedPlan Plan(int id, params SavedPlanLine[] lines) => new() { Id = id, Name = $"Plan {id}", Lines = [.. lines] };

    private static SavedPlanLine Line(int productId, decimal units, decimal? made = null, decimal? left = null) =>
        new() { ProductId = productId, Units = units, MadeUnits = made, LeftoverUnits = left };
}
