using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>An item as it's kept (the Items screen, docs/adr/0021): each field trimmed and checked, refused with why.</summary>
public static class ItemRules
{
    public const int MaxShelfLifeDays = 3650;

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
            throw new BusinessRuleException("Pick the unit the item's stock is kept in.");
        }

        (item.PurchasingUnitId, item.PurchasingFactor) = Unit(item.StandardUnitId, item.PurchasingUnitId, item.PurchasingFactor, "purchasing unit");
        (item.IssuingUnitId, item.IssuingFactor) = Unit(item.StandardUnitId, item.IssuingUnitId, item.IssuingFactor, "issuing unit");
        item.ReorderPoint = Quantity(item.ReorderPoint, "The reorder point");
        item.ReorderQuantity = Quantity(item.ReorderQuantity, "The reorder quantity");
        item.Measurements = MeasurementRules.Normalize(item.Measurements);
        if (item.ShelfLifeDays is < 1 or > MaxShelfLifeDays)
        {
            throw new BusinessRuleException($"A shelf life is from 1 to {MaxShelfLifeDays} days.");
        }

        if (!item.TracksExpiry)
        {
            item.ShelfLifeDays = null;
        }

        var seen = new HashSet<int>();
        foreach (var entry in item.Suppliers)
        {
            if (!seen.Add(entry.SupplierId))
            {
                throw new BusinessRuleException("A supplier is listed once on an item.");
            }

            entry.SupplierCode = TextRules.Optional(entry.SupplierCode, SupplierItem.SupplierCodeMaxLength, "the supplier's code");
            entry.PackFactor = entry.PackUnitId is null ? null : UnitConversionRules.StoredFactor(entry.PackFactor ?? 0m, "pack");
            if (entry.LastPrice is < 0m)
            {
                throw new BusinessRuleException("A price can't be below 0.");
            }

            if (entry.LeadTimeDays is < 0 or > SupplierRules.MaxLeadTimeDays)
            {
                throw new BusinessRuleException($"A lead time is from 0 to {SupplierRules.MaxLeadTimeDays} days.");
            }
        }
    }

    // A unit other than the standard one keeps its factor; the standard one, or none, is no unit of its own.
    private static (int? UnitId, decimal? Factor) Unit(int standardUnitId, int? unitId, decimal? factor, string what) =>
        unitId is { } id && id != standardUnitId ? (id, UnitConversionRules.StoredFactor(factor ?? 0m, what)) : (null, null);

    private static decimal? Quantity(decimal? quantity, string what) => quantity switch
    {
        null => null,
        < 0m => throw new BusinessRuleException($"{what} can't be below 0."),
        > MaxQuantity => throw new BusinessRuleException($"{what} is too large."),
        _ => Math.Round(quantity.Value, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero),
    };
}
