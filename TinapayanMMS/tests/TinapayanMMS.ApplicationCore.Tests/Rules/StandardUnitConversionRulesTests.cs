using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>UnitConversionRules as an item's standard unit changes (docs/adr/0044): what converts exactly, and the refusal of what doesn't.</summary>
public class StandardUnitConversionRulesTests
{
    public static IEnumerable<Func<(decimal Quantity, decimal PerOld, bool Exact)>> Quantities()
    {
        yield return () => (62.5m, 1000m, true);
        yield return () => (12.5m, 0.001m, true);
        yield return () => (12.55m, 0.001m, false);
        yield return () => (-3.25m, 4m, true);
        yield return () => (ItemRules.MaxQuantity, 2m, false);
    }

    [Test]
    [MethodDataSource(nameof(Quantities))]
    public void A_quantity_converts_exactly_only_to_four_decimals_and_within_what_is_kept(decimal quantity, decimal perOld, bool exact) =>
        UnitConversionRules.ConvertsExactly(quantity, perOld).Should().Be(exact);

    public static IEnumerable<Func<(decimal Factor, decimal PerOld, bool Exact)>> Factors()
    {
        yield return () => (25m, 1000m, true);
        yield return () => (25m, 0.04m, true);
        yield return () => (0.001m, 0.001m, true);
        yield return () => (0.0015m, 0.001m, false);
        yield return () => (1000m, 10_000m, false);
    }

    [Test]
    [MethodDataSource(nameof(Factors))]
    public void A_factor_converts_exactly_only_to_six_decimals_and_within_a_factors_range(decimal factor, decimal perOld, bool exact) =>
        UnitConversionRules.FactorConvertsExactly(factor, perOld).Should().Be(exact);

    public static IEnumerable<Func<decimal>> BadConversions()
    {
        yield return () => 0m;
        yield return () => -1m;
        yield return () => 0.0000001m;
        yield return () => 1_000_001m;
    }

    [Test]
    [MethodDataSource(nameof(BadConversions))]
    public void A_conversion_is_above_zero_at_most_a_million_with_six_decimals(decimal perOld)
    {
        var storing = () => UnitConversionRules.StoredConversion(perOld, "kg", "g");

        storing.Should().Throw<BusinessRuleException>().WithMessage("How many g one kg is must be above 0, at most a million, with at most 6 decimals.");
    }

    [Test]
    public void The_first_figure_that_wont_convert_is_named_with_what_it_would_be()
    {
        var change = new StandardUnitChange(1, "Flour", 2, "g", 1, "kg", 0.001m, 1);
        var figures = new[]
        {
            new ConvertedFigure(1500m, false, "on hand"),
            new ConvertedFigure(12.55m, false, "on RR-2026-0012"),
            new ConvertedFigure(0.5m, true, "on PO-2026-0001"),
        };

        var converting = () => UnitConversionRules.EnsureConverts(change, figures);

        converting.Should().Throw<BusinessRuleException>().WithMessage(
            "Flour has 12.55 g on RR-2026-0012, which would be 0.01255 kg: more than 4 decimals, or more than is kept. Select a unit it converts to exactly.");
    }

    [Test]
    public void Figures_that_all_convert_pass()
    {
        var converting = () => UnitConversionRules.EnsureConverts(
            new StandardUnitChange(1, "Flour", 1, "kg", 2, "g", 1000m, 1), [new ConvertedFigure(62.5m, false, "on hand"), new ConvertedFigure(25m, true, "on PO-2026-0001")]);

        converting.Should().NotThrow();
    }
}
