using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Tests.Rules;

/// <summary>ItemRules and UnitConversionRules: an item as it's kept, and its units (docs/adr/0021).</summary>
public class ItemRulesTests
{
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
    public void An_item_without_expiry_keeps_no_shelf_life_and_without_a_default_location_no_sublocation()
    {
        var item = Flour();
        (item.ShelfLifeDays, item.DefaultSublocation) = (90, " A1 ");

        ItemRules.Normalize(item);

        (item.ShelfLifeDays, item.DefaultSublocation).Should().Be(((int?)null, ""));
    }

    [Test]
    public void A_reorder_point_below_zero_is_refused()
    {
        var item = Flour();
        item.ReorderPoint = -1m;

        var normalizing = () => ItemRules.Normalize(item);

        normalizing.Should().Throw<BusinessRuleException>().WithMessage("The reorder point can't be below 0.");
    }

    [Test]
    public void A_supplier_is_listed_once_on_an_item()
    {
        var item = Flour();
        item.Suppliers = [new SupplierItem { SupplierId = 3 }, new SupplierItem { SupplierId = 3 }];

        var normalizing = () => ItemRules.Normalize(item);

        normalizing.Should().Throw<BusinessRuleException>().WithMessage("A supplier is listed once on an item.");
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

    private static Item Flour() => new() { Code = " FLR-0001 ", Name = " Flour ", StandardUnitId = 1 };
}
