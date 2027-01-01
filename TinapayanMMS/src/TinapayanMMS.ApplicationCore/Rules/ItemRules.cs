using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>An item as it's kept (the Items screen, docs/adr/0021): each field trimmed and checked, refused with why.</summary>
public static class ItemRules
{

    public const decimal MaxQuantity = 99_999_999_999_999m;

    /// <summary>The inventory types, in the order a form offers them (docs/adr/0047).</summary>
    public static IReadOnlyList<InventoryType> InventoryTypes { get; } = [InventoryType.Stocked, InventoryType.NonStocked];

    /// <summary>An inventory type in words, as the screens and the Items file say it: "Stocked", "Non-stocked".</summary>
    public static string Words(InventoryType type) => type switch
    {
        InventoryType.NonStocked => "Non-stocked",
        _ => "Stocked",
    };

    /// <summary>An inventory type from its words, case and spaces aside ("non stocked" too); refused with why.</summary>
    public static InventoryType InventoryTypeOf(string column, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var bare = new string([.. text.Where(char.IsLetter)]).ToUpperInvariant();
        return bare switch
        {
            "" or "STOCKED" => InventoryType.Stocked,
            "NONSTOCKED" => InventoryType.NonStocked,
            _ => throw new BusinessRuleException($"{column} is Stocked or Non-stocked, not {text}."),
        };
    }

    public static void Normalize(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        item.Name = TextRules.Required(item.Name, Item.NameMaxLength, "the item's name");
        item.Description = TextRules.Optional(item.Description, Item.DescriptionMaxLength, "the description");
        item.Remarks = TextRules.Optional(item.Remarks, Item.RemarksMaxLength, "the remarks");
        item.DefaultSublocation = LocationRules.StoredSublocation(item.DefaultSublocation);
        if (item.DefaultLocationId is null)
        {
            item.DefaultSublocation = string.Empty;
        }

        if (item.StandardUnitId <= 0)
        {
            throw new BusinessRuleException("Select the unit the item's stock is kept in.");
        }

        (item.PurchasingUnitId, item.PurchasingFactor) = Unit(item.StandardUnitId, item.PurchasingUnitId, item.PurchasingFactor, "purchasing unit");
        (item.IssuingUnitId, item.IssuingFactor) = Unit(item.StandardUnitId, item.IssuingUnitId, item.IssuingFactor, "issuing unit");
        item.CountsIn = CountingUnitOf(item) is null ? CountedIn.StandardUnit : item.CountsIn;
        item.ReorderPoint = Quantity(item.ReorderPoint, "The reorder point");
        item.ReorderQuantity = Quantity(item.ReorderQuantity, "The reorder quantity");
        item.Measurements = MeasurementRules.Normalize(item.Measurements);
    }

    /// <summary>
    /// The unit an item is counted in (docs/adr/0060), with how many standard units one is; null when that's its standard unit,
    /// or the unit it names isn't there.
    /// </summary>
    public static (int UnitId, decimal Factor)? CountingUnitOf(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.CountsIn switch
        {
            CountedIn.PurchasingUnit when item is { PurchasingUnitId: { } id, PurchasingFactor: { } factor } => (id, factor),
            CountedIn.IssuingUnit when item is { IssuingUnitId: { } id, IssuingFactor: { } factor } => (id, factor),
            _ => null,
        };
    }

    /// <summary>
    /// How a save rescales the item's supplier prices (docs/adr/0052): each is of one purchasing unit, or one standard unit
    /// where there's none, so another unit there makes it a price of that one. The standard units in the unit it was of and
    /// in the one it's of now; null where that unit is the same one, or nothing says what one is of the other.
    /// </summary>
    /// <param name="perOld">How many of the new standard unit one of the old is; null for a change made without a conversion.</param>
    public static (decimal From, decimal To)? PriceRescale(Item was, Item now, decimal? perOld)
    {
        ArgumentNullException.ThrowIfNull(was);
        ArgumentNullException.ThrowIfNull(now);
        if ((was.PurchasingUnitId ?? was.StandardUnitId) == (now.PurchasingUnitId ?? now.StandardUnitId)
            || (perOld is null && was.StandardUnitId != now.StandardUnitId))
        {
            return null;
        }

        return ((was.PurchasingFactor ?? 1m) * (perOld ?? 1m), now.PurchasingFactor ?? 1m);
    }

    /// <summary>A supplier's last price as it's kept: to 4 decimals, refused below 0.</summary>
    public static decimal? StoredPrice(decimal? price) => Quantity(price, "A price");

    // A unit other than the standard one keeps its factor; the standard one, or none, is no unit of its own.
    private static (int? UnitId, decimal? Factor) Unit(int standardUnitId, int? unitId, decimal? factor, string what) =>
        unitId is { } id && id != standardUnitId ? (id, UnitConversionRules.StoredFactor(factor ?? 0m, what)) : (null, null);

    private static decimal? Quantity(decimal? quantity, string what) => quantity switch
    {
        null => null,
        < 0m => throw new BusinessRuleException($"{what} cannot be below 0."),
        > MaxQuantity => throw new BusinessRuleException($"{what} is too large."),
        _ => Math.Round(quantity.Value, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero),
    };
}
