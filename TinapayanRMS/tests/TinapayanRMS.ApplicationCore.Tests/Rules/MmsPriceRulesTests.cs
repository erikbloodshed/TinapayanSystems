using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.ApplicationCore.Tests.Rules;

public class MmsPriceRulesTests
{
    private static MmsSupplierPrice Bag(decimal? price, decimal vat = 12m, decimal kilograms = 25m) => new(1, "Mill", null, "bag", kilograms, price, vat, null);

    [Test]
    public void A_price_is_told_with_VAT_for_the_pack_here_whatever_pack_the_supplier_sells()
    {
        MmsPriceRules.PriceFor(Bag(1180m), 1000m, 25000m).Should().Be(1321.60m, "a 25 kg bag, with 12% VAT");
        MmsPriceRules.PriceFor(Bag(1180m), 1000m, 1000m).Should().Be(52.864m, "a kilogram of it, not to the centavo");
        MmsPriceRules.PriceFor(Bag(1180m), 1000m, 1m).Should().Be(0.0529m, "a gram of it, to 4 places");
        MmsPriceRules.PriceFor(Bag(1180m, vat: 0m), 1000m, 25000m).Should().Be(1180m, "the supplier isn't registered for VAT");
        MmsPriceRules.PriceFor(new(1, "Ribbons", null, "roll", 100m, 50m, 12m, null), 1000m, 10m).Should().Be(0.0056m, "a centimetre of a 100 m roll: to the centavo it would be nearly twice as much");
        MmsPriceRules.PriceFor(new(1, "Farm", null, "tray", 1m, 235m, 0m, null), 1500m, 1500m).Should().Be(235m, "a tray MMS counts in trays holds 1,500 g here");
    }

    [Test]
    public void No_price_is_told_while_theres_none_or_its_too_small_to_show()
    {
        MmsPriceRules.PriceFor(Bag(null), 1000m, 1000m).Should().BeNull();
        MmsPriceRules.PriceFor(Bag(0m), 1000m, 1000m).Should().BeNull();
        MmsPriceRules.PriceFor(Bag(0.01m), 1000m, 1m).Should().BeNull();
    }

    [Test]
    public void A_unit_that_converts_isnt_typed_and_one_that_doesnt_is()
    {
        var piece = new UnitOfMeasure { Name = "piece", Abbreviation = "pc" };
        var millimeter = new UnitOfMeasure { Name = "millimeter", Abbreviation = "mm" };

        MmsPriceRules.UnitSizeOf("kg", RawMaterialType.Ingredient, null).Should().Be(1000m);
        MmsPriceRules.UnitSizeOf("g", RawMaterialType.Ingredient, null).Should().Be(1m);
        MmsPriceRules.UnitSizeOf("pc", RawMaterialType.Packaging, piece).Should().Be(1m);
        MmsPriceRules.UnitSizeOf("m", RawMaterialType.Packaging, millimeter).Should().Be(1000m);
        MmsPriceRules.UnitSizeOf("pc", RawMaterialType.Ingredient, null).Should().BeNull("an egg's weight is typed");
        MmsPriceRules.UnitSizeOf("kg", RawMaterialType.Packaging, piece).Should().BeNull("a kilogram of wrappers is however many there are");
        FluentActions.Invoking(() => MmsPriceRules.EnsureValid(new MmsMatch(1, 2, "Eggs · Farm", "tray", 0m, true))).Should().Throw<BusinessRuleException>();
    }

    [Test]
    public void A_tin_is_its_net_weight_and_a_roll_its_length_when_TinapayanMMS_has_them()
    {
        var millimeter = new UnitOfMeasure { Name = "millimeter", Abbreviation = "mm" };
        var inch = new UnitOfMeasure { Name = "inch", Abbreviation = "in" };

        MmsPriceRules.UnitSizeOf(One("tin", weight: new(360m, "g")), RawMaterialType.Ingredient, null).Should().Be(new MmsUnitSize(360m, MmsSizeSource.NetWeight));
        MmsPriceRules.UnitSizeOf(One("tin", weight: new(16m, "kg"), length: new(30m, "cm")), RawMaterialType.Ingredient, null).Should().Be(new MmsUnitSize(16000m, MmsSizeSource.NetWeight));
        MmsPriceRules.UnitSizeOf(One("roll", weight: new(90m, "g"), length: new(50m, "m")), RawMaterialType.Packaging, millimeter).Should().Be(new MmsUnitSize(50000m, MmsSizeSource.Length));
        MmsPriceRules.UnitSizeOf(One("roll", length: new(50m, "m")), RawMaterialType.Packaging, inch).Should().Be(new MmsUnitSize(1968.5039m, MmsSizeSource.Length));
        MmsPriceRules.UnitSizeOf(One("kg", weight: new(5m, "g")), RawMaterialType.Ingredient, null).Should().Be(new MmsUnitSize(1000m, MmsSizeSource.Unit), "a kilogram is one, whatever was typed");
    }

    [Test]
    public void What_TinapayanMMS_doesnt_say_or_says_of_something_else_is_typed_here()
    {
        var piece = new UnitOfMeasure { Name = "piece", Abbreviation = "pc" };

        MmsPriceRules.UnitSizeOf(One("tin"), RawMaterialType.Ingredient, null).Should().BeNull();
        MmsPriceRules.UnitSizeOf(One("tin", length: new(10m, "cm")), RawMaterialType.Ingredient, null).Should().BeNull();
        MmsPriceRules.UnitSizeOf(One("tin", weight: new(0m, "g")), RawMaterialType.Ingredient, null).Should().BeNull();
        MmsPriceRules.UnitSizeOf(One("ream", weight: new(2m, "kg"), length: new(30m, "cm")), RawMaterialType.Packaging, piece).Should().BeNull("neither says how many sheets");
        MmsPriceRules.UnitSizeOf(One("pc", weight: new(20m, "g")), RawMaterialType.Packaging, piece).Should().Be(new MmsUnitSize(1m, MmsSizeSource.Unit));
    }

    [Test]
    public void A_length_is_rounded_once_its_whole_and_follows_a_base_unit_picked_after()
    {
        var foot = new UnitOfMeasure { Name = "foot", Abbreviation = "ft" };
        var inch = new UnitOfMeasure { Name = "inch", Abbreviation = "in" };
        var millimeter = new UnitOfMeasure { Name = "millimeter", Abbreviation = "mm" };
        var piece = new UnitOfMeasure { Name = "piece", Abbreviation = "pc" };
        var roll = new MmsMatch(1, 2, "Tape · Shop", "roll", 50000m, true);

        MmsPriceRules.UnitSizeOf(One("roll", length: new(50000m, "mm")), RawMaterialType.Packaging, foot)!.Value.Size.Should().Be(164.042m, "as 50 m is");
        MmsPriceRules.Rebased(roll, millimeter, RawMaterialType.Packaging, inch).Should().Be(1968.5039m);
        MmsPriceRules.Rebased(roll, millimeter, RawMaterialType.Packaging, piece).Should().BeNull();
        MmsPriceRules.Rebased(roll, null, RawMaterialType.Ingredient, null).Should().BeNull();
        MmsPriceRules.Rebased(roll with { Unit = "m", UnitSize = 1000m }, millimeter, RawMaterialType.Packaging, inch).Should().Be(39.3701m);
    }

    private static MmsItem One(string unit, MmsMeasure? weight = null, MmsMeasure? length = null) => new(1, "C1", "It", null, unit, [], weight, length);
}
