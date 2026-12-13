using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>MeasurementRules: an item's weight and dimensions as they're kept, and as a file writes them (docs/adr/0040).</summary>
public class MeasurementRulesTests
{
    [Test]
    public void One_that_was_not_typed_forgets_its_unit_and_one_that_was_keeps_it_as_typed()
    {
        var kept = MeasurementRules.Normalize(new() { NetWeight = 0.36m, NetWeightUnit = WeightUnit.Kilogram, LengthUnit = LengthUnit.Inch, Width = 12.00005m, WidthUnit = LengthUnit.Millimeter });

        kept.Should().Be(new ItemMeasurements { NetWeight = 0.36m, NetWeightUnit = WeightUnit.Kilogram, Width = 12.0001m, WidthUnit = LengthUnit.Millimeter });
    }

    [Test]
    [Arguments("0")]
    [Arguments("-1")]
    [Arguments("0.00001")]
    [Arguments("1000001")]
    public void A_measurement_of_nothing_or_too_much_is_refused(string typed)
    {
        var value = decimal.Parse(typed, System.Globalization.CultureInfo.InvariantCulture);

        var weighing = () => MeasurementRules.Normalize(new() { NetWeight = value });
        var measuring = () => MeasurementRules.Normalize(new() { Height = value });

        weighing.Should().Throw<BusinessRuleException>().WithMessage("The net weight is above 0*");
        measuring.Should().Throw<BusinessRuleException>().WithMessage("The height is above 0*");
    }

    [Test]
    public void A_file_s_measurement_is_a_number_with_its_unit()
    {
        MeasurementRules.ReadWeight("Net Weight", "360 g").Should().Be((360m, WeightUnit.Gram));
        MeasurementRules.ReadWeight("Net Weight", " 1,016.5KG ").Should().Be((1016.5m, WeightUnit.Kilogram));
        MeasurementRules.ReadLength("Length", "50 m").Should().Be((50m, LengthUnit.Meter));
        MeasurementRules.ReadLength("Length", "").Should().Be((null, LengthUnit.Centimeter));
        MeasurementRules.Write(16.5000m, "kg").Should().Be("16.5 kg");
        MeasurementRules.Write(null, "kg").Should().BeEmpty();
    }

    [Test]
    [Arguments("360")]
    [Arguments("360 ml")]
    [Arguments("g")]
    [Arguments("about 360 g")]
    public void One_without_its_unit_or_in_another_is_refused(string typed)
    {
        var reading = () => MeasurementRules.ReadWeight("Net Weight", typed);

        reading.Should().Throw<BusinessRuleException>().WithMessage($"Net Weight is a number and its unit (g, kg), as in 360 g, not {typed}.");
    }

    [Test]
    [Arguments("kg", true)]
    [Arguments("G", true)]
    [Arguments(" kilogram ", true)]
    [Arguments("tin", false)]
    [Arguments("", false)]
    public void A_kilogram_and_a_gram_need_no_net_weight(string unit, bool isWeight) => MeasurementRules.IsWeight(unit).Should().Be(isWeight);
}
