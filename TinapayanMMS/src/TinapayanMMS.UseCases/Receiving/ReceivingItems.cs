using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.UseCases.Receiving;

/// <summary>
/// An item as a form's line picks it: its units with their factors, whether it expires, where it goes, and whether its
/// stock is kept (docs/adr/0047).
/// </summary>
public sealed record ReceivingItemChoice(
    int Id, string Name, bool IsActive, bool TracksExpiry, int? ShelfLifeDays, int? DefaultLocationId, string DefaultSublocation,
    int StandardUnitId, int? PurchasingUnitId, decimal? PurchasingFactor, int? IssuingUnitId, decimal? IssuingFactor, bool IsStocked = true);

/// <summary>What a form's lines need of their items (PurchaseOrderRules, PurchaseOrderReceivingRules): their names, expiry, and units' factors.</summary>
internal static class ReceivingItems
{
    public static async Task<IReadOnlyDictionary<int, ReceivingItem>> OfAsync(IItemRepository items, IEnumerable<int> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.ToHashSet();
        var all = (await items.ListAsync(cancellationToken)).Where(i => wanted.Contains(i.Id));
        return all.ToDictionary(i => i.Id, i => new ReceivingItem(i.Id, i.Name, i.TracksExpiry, FactorsOf(i), string.Empty, IsStocked(i)));
    }

    /// <summary>The same, each item's standard unit named too: a message about what came says how much in it.</summary>
    public static async Task<IReadOnlyDictionary<int, ReceivingItem>> OfAsync(
        IItemRepository items, IUnitOfMeasureRepository units, IEnumerable<int> ids, CancellationToken cancellationToken)
    {
        var names = (await units.GetAllAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.Abbreviation);
        var wanted = ids.ToHashSet();
        var all = (await items.ListAsync(cancellationToken)).Where(i => wanted.Contains(i.Id));
        return all.ToDictionary(
            i => i.Id, i => new ReceivingItem(i.Id, i.Name, i.TracksExpiry, FactorsOf(i), names.GetValueOrDefault(i.StandardUnitId, string.Empty), IsStocked(i)));
    }

    /// <summary>Whether the warehouse keeps the item's stock (docs/adr/0047).</summary>
    public static bool IsStocked(Item i)
    {
        ArgumentNullException.ThrowIfNull(i);
        return i.InventoryType == Domain.Enums.InventoryType.Stocked;
    }

    /// <summary>The item as a form's line picks it: its units, expiry, default place, and whether its stock is kept.</summary>
    public static ReceivingItemChoice ChoiceOf(Item i)
    {
        ArgumentNullException.ThrowIfNull(i);
        return new(
            i.Id, i.Name, i.IsActive, i.TracksExpiry, i.ShelfLifeDays, i.DefaultLocationId, i.DefaultSublocation,
            i.StandardUnitId, i.PurchasingUnitId, i.PurchasingFactor, i.IssuingUnitId, i.IssuingFactor, IsStocked(i));
    }

    /// <summary>The item's units, each with how many standard units one is.</summary>
    public static Dictionary<int, decimal> FactorsOf(Item i)
    {
        ArgumentNullException.ThrowIfNull(i);
        var factors = new Dictionary<int, decimal> { [i.StandardUnitId] = 1m };
        if (i.PurchasingUnitId is { } purchasing && i.PurchasingFactor is { } pf)
        {
            factors[purchasing] = pf;
        }

        if (i.IssuingUnitId is { } issuing && i.IssuingFactor is { } isf)
        {
            factors[issuing] = isf;
        }

        return factors;
    }
}
