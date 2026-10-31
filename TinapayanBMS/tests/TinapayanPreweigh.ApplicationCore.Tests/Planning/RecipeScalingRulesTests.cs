using AwesomeAssertions;
using TinapayanPreweigh.ApplicationCore.Planning;

namespace TinapayanPreweigh.ApplicationCore.Tests.Planning;

/// <summary>The cases of TinapayanRMS's RecipeScalingRulesTests for what came over with the plan (2026-10-31).</summary>
public class RecipeScalingRulesTests
{
    [Fact]
    public void PiecesFor_counts_the_pieces_in_the_sellable_units()
    {
        RecipeScalingRules.PiecesFor(20m, 8).Should().Be(160m);
        RecipeScalingRules.PiecesFor(20m, 1).Should().Be(20m);
    }

    [Fact]
    public void BatchRatio_works_from_the_typed_weight_so_a_worked_out_yield_adds_no_batch()
    {
        // 1,700 g at 60 g a piece yields 28.333…; 85 pieces are exactly 3 batches, and a yield rounded off would read 4.
        RecipeScalingRules.WholeBatches(RecipeScalingRules.BatchRatio(85m, UsageAuthoredField.WeightPerPiece, 60m, 1700m)).Should().Be(3m);
    }

    [Theory]
    [InlineData(0, 1000)]
    [InlineData(10, 0)]
    public void BatchRatio_is_0_for_a_section_with_no_piece_size_or_no_batch(int authoredValue, int finalWeight)
    {
        RecipeScalingRules.BatchRatio(160m, UsageAuthoredField.WeightPerPiece, authoredValue, finalWeight).Should().Be(0m);
    }

    [Fact]
    public void ScaleBom_scales_the_lines_to_make_the_grams_after_weight_loss()
    {
        // Syrup: 1,000 g sugar and 500 g water at 20% loss make 1,200 g. 600 g of it takes half.
        var scaled = RecipeScalingRules.ScaleBom(600m, [1000m, 500m], 20m);

        scaled.Should().Equal(500m, 250m);
    }

    [Fact]
    public void ScaleBom_scales_a_bom_that_makes_nothing_to_nothing()
    {
        RecipeScalingRules.ScaleBom(600m, [0m], 0m).Should().Equal(0m);
    }

    [Fact]
    public void BatchRatio_is_the_batches_before_rounding_and_WholeBatches_rounds_them_up()
    {
        RecipeScalingRules.BatchRatio(160m, UsageAuthoredField.WeightPerPiece, 10m, 1000m).Should().Be(1.6m);
        RecipeScalingRules.BatchRatio(50m, UsageAuthoredField.Yield, 24m, 1500m).Should().BeApproximately(2.0833m, 0.0001m);
        RecipeScalingRules.BatchRatio(50m, UsageAuthoredField.Yield, 0m, 1500m).Should().Be(0m);
        RecipeScalingRules.WholeBatches(1.6m).Should().Be(2m);
        RecipeScalingRules.WholeBatches(3.00001m).Should().Be(3m, "a hair over a whole batch is decimal noise");
        RecipeScalingRules.WholeBatches(0.00001m).Should().Be(1m, "but a need too small to survive that is still a batch");
        RecipeScalingRules.WholeBatches(0m).Should().Be(0m);
    }

    [Fact]
    public void HalfBatches_rounds_up_to_the_next_half_batch()
    {
        RecipeScalingRules.HalfBatches(1.2m).Should().Be(1.5m);
        RecipeScalingRules.HalfBatches(1.6m).Should().Be(2m);
        RecipeScalingRules.HalfBatches(2.50001m).Should().Be(2.5m, "a hair over a half batch is decimal noise");
        RecipeScalingRules.HalfBatches(0.00001m).Should().Be(0.5m, "but a need too small to survive that is still half a batch");
        RecipeScalingRules.HalfBatches(0m).Should().Be(0m);
        RecipeScalingRules.BatchesToMake(1.2m, halfBatches: false).Should().Be(2m);
        RecipeScalingRules.BatchesToMake(1.2m, halfBatches: true).Should().Be(1.5m);
    }

    [Fact]
    public void UnitsToBuy_rounds_up_to_whole_purchase_units()
    {
        RecipeScalingRules.UnitsToBuy(30000m, 25000m).Should().Be(2m);
        RecipeScalingRules.UnitsToBuy(50000m, 25000m).Should().Be(2m, "an exact multiple isn't one more");
        RecipeScalingRules.UnitsToBuy(1m, 25000m).Should().Be(1m);
        RecipeScalingRules.UnitsToBuy(1500m, 1m).Should().Be(1500m);
    }

    [Fact]
    public void InDependencyOrder_puts_each_ingredient_after_what_it_is_made_from_and_survives_a_cycle()
    {
        // Glaze is made from syrup, syrup from sugar; a and b are made from each other.
        var order = RecipeScalingRules.InDependencyOrder(
            [3, 2, 1, 10, 11],
            new Dictionary<int, IReadOnlyList<int>> { [3] = [2], [2] = [1], [10] = [11], [11] = [10] }).ToList();

        order.Should().HaveCount(5);
        order.IndexOf(1).Should().BeLessThan(order.IndexOf(2));
        order.IndexOf(2).Should().BeLessThan(order.IndexOf(3));
    }
}
