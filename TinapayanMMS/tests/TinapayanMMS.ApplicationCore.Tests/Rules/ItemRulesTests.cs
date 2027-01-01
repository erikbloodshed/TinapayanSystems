using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>ItemRules and UnitConversionRules: an item as it's kept, and its units (docs/adr/0021).</summary>
public class ItemRulesTests
{
    [Test]
    public async Task An_inventory_type_is_read_from_its_words_whatever_their_case_and_spacing_and_said_back_in_them()
    {
        ItemRules.InventoryTypeOf("Inventory Type", "Stocked").Should().Be(Domain.Enums.InventoryType.Stocked);
        ItemRules.InventoryTypeOf("Inventory Type", "").Should().Be(Domain.Enums.InventoryType.Stocked);
        ItemRules.InventoryTypeOf("Inventory Type", "non stocked").Should().Be(Domain.Enums.InventoryType.NonStocked);
        ItemRules.InventoryTypeOf("Inventory Type", "Non-Stocked").Should().Be(Domain.Enums.InventoryType.NonStocked);
        var other = () => ItemRules.InventoryTypeOf("Inventory Type", "Serialized");
        other.Should().Throw<BusinessRuleException>().WithMessage("Inventory Type is Stocked or Non-stocked, not Serialized.");
        ItemRules.InventoryTypes.Select(ItemRules.Words).Should().Equal("Stocked", "Non-stocked");
        await Task.CompletedTask;
    }

    [Test]
    public void A_unit_the_same_as_the_standard_one_is_no_unit_of_its_own()
    {
        var item = Flour();
        (item.PurchasingUnitId, item.PurchasingFactor) = (1, 3m);

        ItemRules.Normalize(item);

        (item.PurchasingUnitId, item.PurchasingFactor).Should().Be(((int?)null, (decimal?)null));
    }

    [Test]
    public void A_purchasing_unit_needs_a_factor_above_zero()
    {
        var item = Flour();
        item.PurchasingUnitId = 2;

        var normalizing = () => ItemRules.Normalize(item);

        normalizing.Should().Throw<BusinessRuleException>().WithMessage("How many standard units one purchasing unit is must be above 0*");
    }

    [Test]
    public void An_item_without_a_default_location_keeps_no_sublocation()
    {
        var item = Flour();
        item.DefaultSublocation = " A1 ";

        ItemRules.Normalize(item);

        item.DefaultSublocation.Should().BeEmpty();
    }

    [Test]
    public void A_reorder_point_below_zero_is_refused()
    {
        var item = Flour();
        item.ReorderPoint = -1m;

        var normalizing = () => ItemRules.Normalize(item);

        normalizing.Should().Throw<BusinessRuleException>().WithMessage("The reorder point cannot be below 0.");
    }

    [Test]
    [MethodDataSource(nameof(PriceUnits))]
    public void A_price_is_rescaled_when_the_unit_it_is_of_is_another(
        (int Standard, int? Bought, decimal? Factor) was, (int Standard, int? Bought, decimal? Factor) now, decimal? perOld, (decimal, decimal)? expected)
    {
        static Item Of((int Standard, int? Bought, decimal? Factor) u) => new() { Name = "Flour", StandardUnitId = u.Standard, PurchasingUnitId = u.Bought, PurchasingFactor = u.Factor };

        ItemRules.PriceRescale(Of(was), Of(now), perOld).Should().Be(expected);
    }

    public static IEnumerable<Func<((int, int?, decimal?), (int, int?, decimal?), decimal?, (decimal, decimal)?)>> PriceUnits()
    {
        // Units: 1 kg, 2 g, 3 sack, 4 box.
        yield return () => ((1, 3, 25m), (1, 3, 50m), null, null);
        yield return () => ((1, 3, 25m), (1, 4, 10m), null, (25m, 10m));
        yield return () => ((1, null, null), (1, 3, 25m), null, (1m, 25m));
        yield return () => ((1, 3, 25m), (1, null, null), null, (25m, 1m));
        yield return () => ((1, null, null), (2, null, null), 1000m, (1000m, 1m));
        yield return () => ((1, 3, 25m), (2, 3, 25_000m), 1000m, null);
        yield return () => ((1, null, null), (2, 1, 1000m), 1000m, null);
        yield return () => ((1, null, null), (2, null, null), null, null);
    }

    [Test]
    public void A_price_is_kept_to_four_decimals_and_never_below_zero()
    {
        var below = () => ItemRules.StoredPrice(-1m);

        below.Should().Throw<BusinessRuleException>().WithMessage("A price cannot be below 0.");
        (ItemRules.StoredPrice(1.23456m), ItemRules.StoredPrice(null)).Should().Be(((decimal?)1.2346m, (decimal?)null));
    }

    [Test]
    [MethodDataSource(nameof(Conversions))]
    public void A_quantity_in_another_unit_is_kept_in_standard_units_to_four_decimals(decimal quantity, decimal factor, decimal standard)
    {
        UnitConversionRules.ToStandard(quantity, factor).Should().Be(standard);
    }

    public static IEnumerable<Func<(decimal, decimal, decimal)>> Conversions()
    {
        yield return () => (4m, 25m, 100m);
        yield return () => (0.5m, 0.333333m, 0.1667m);
        yield return () => (1m, 0.00005m, 0.0001m);
    }

    [Test]
    public void A_price_per_sack_is_a_price_per_kg_rescaled()
    {
        UnitConversionRules.Rescale(1250m, 25m, 1m).Should().Be(50m);
    }

    [Test]
    public void A_unit_is_described_by_what_its_worth()
    {
        UnitConversionRules.Describe("sack", 25m, "kg").Should().Be("sack (= 25 kg)");
        UnitConversionRules.Describe("tray", 0.36m, "kg").Should().Be("tray (= 0.36 kg)");
        UnitConversionRules.Describe("kg", 1m, "kg").Should().Be("kg");
    }

    private static Item Flour() => new() { Name = " Flour ", StandardUnitId = 1 };
}
