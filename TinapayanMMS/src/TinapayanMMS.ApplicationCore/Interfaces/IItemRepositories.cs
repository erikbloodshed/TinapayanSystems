using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>The items, each read with its suppliers' catalog entries, which the orders write (docs/adr/0052).</summary>
public interface IItemRepository
{
    /// <summary>Every item, active or not, by name, without their catalogs.</summary>
    Task<IReadOnlyList<Item>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Every item, active or not, by name, with their catalogs.</summary>
    Task<IReadOnlyList<Item>> ListWithCatalogsAsync(CancellationToken cancellationToken);

    /// <summary>The item with its catalog.</summary>
    Task<Item?> FindAsync(int id, CancellationToken cancellationToken);

    /// <summary>Another item with the name, ignoring case; null with none.</summary>
    Task<Item?> FindClashAsync(int id, string name, CancellationToken cancellationToken);

    /// <summary>The catalog entries of a supplier, with their items.</summary>
    Task<IReadOnlyList<(SupplierItem Entry, Item Item)>> CatalogOfAsync(int supplierId, CancellationToken cancellationToken);

    /// <summary>Writes the item's name and category alone, stamping it saved now (the list's Rename and moves).</summary>
    Task UpdateNameAndCategoryAsync(int id, string name, int? categoryId, CancellationToken cancellationToken);

    /// <summary>
    /// The supplier's last price for the item, as a placed purchase order confirms it: per the item's purchasing
    /// unit (its standard unit with none), with how the order's prices stand to VAT, dated today, its catalog entry made when there's none.
    /// </summary>
    Task SetLastPriceAsync(int itemId, int supplierId, decimal unitPrice, decimal unitFactor, VatType vatType, CancellationToken cancellationToken);

    /// <summary>Puts the item in the supplier's catalog with no price, when it isn't there; an entry it has stays as it is.</summary>
    Task AddToCatalogAsync(int itemId, int supplierId, CancellationToken cancellationToken);

    /// <summary>An import's entry: made, or its price and VAT written over, dated today where either is another.</summary>
    Task ImportCatalogEntryAsync(SupplierItem entry, CancellationToken cancellationToken);

    /// <summary>
    /// The item's last prices, each of a unit of <paramref name="fromFactor"/> standard units, made prices of one of
    /// <paramref name="toFactor"/> (ItemRules.PriceRescale): the same prices, so each keeps its day.
    /// </summary>
    Task RescaleLastPricesAsync(int itemId, decimal fromFactor, decimal toFactor, CancellationToken cancellationToken);

    /// <summary>The changes of the item's standard unit made after <paramref name="after"/>, the first first.</summary>
    Task<IReadOnlyList<ItemUnitChange>> UnitChangesAfterAsync(int itemId, DateTime after, CancellationToken cancellationToken);

    /// <summary>Each unit one of the items was kept in before its standard unit changed (docs/adr/0044), with the item.</summary>
    Task<IReadOnlySet<(int ItemId, int UnitId)>> FormerStandardUnitsAsync(IEnumerable<int> itemIds, CancellationToken cancellationToken);

    /// <summary>Adds the item, or writes over the saved one with its id; its id. Its catalog is left as it is.</summary>
    Task<int> SaveAsync(Item item, CancellationToken cancellationToken);
}
