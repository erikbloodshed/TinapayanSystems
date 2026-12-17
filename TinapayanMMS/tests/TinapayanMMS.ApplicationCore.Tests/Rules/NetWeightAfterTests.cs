using AwesomeAssertions;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>What one of an item's new standard unit weighs, from one of its old (MeasurementRules.NetWeightAfter, docs/adr/0044).</summary>
public class NetWeightAfterTests
{
    public static IEnumerable<Func<(decimal OldValue, WeightUnit OldUnit, decimal PerOld, decimal Value, WeightUnit Unit)>> Weights() =>
    [
        () => (1m, WeightUnit.Kilogram, 0.04m, 25m, WeightUnit.Kilogram),
        () => (25m, WeightUnit.Kilogram, 50m, 0.5m, WeightUnit.Kilogram),
        () => (370m, WeightUnit.Gram, 0.05m, 7400m, WeightUnit.Gram),
        () => (1m, WeightUnit.Kilogram, 3m, 333.3333m, WeightUnit.Gram),
        () => (2m, WeightUnit.Gram, 0.000001m, 2000m, WeightUnit.Kilogram),
    ];

    [Test]
    [MethodDataSource(nameof(Weights))]
    public void One_of_the_new_weighs_one_of_the_old_divided_in_its_own_weight_while_that_s_exact_else_in_the_other_else_in_grams_to_four_decimals(
        (decimal OldValue, WeightUnit OldUnit, decimal PerOld, decimal Value, WeightUnit Unit) weight) =>
        MeasurementRules.NetWeightAfter((weight.OldValue, weight.OldUnit), weight.PerOld).Should().Be((weight.Value, weight.Unit));

    [Test]
    public void No_weight_known_gives_none() => MeasurementRules.NetWeightAfter(null, 1000m).Should().BeNull();

    [Test]
    public void A_weight_too_small_to_keep_is_none() =>
        MeasurementRules.NetWeightAfter((1m, WeightUnit.Gram), 1_000_000m).Should().BeNull("0.000001 g is 0 at four decimals");
}
