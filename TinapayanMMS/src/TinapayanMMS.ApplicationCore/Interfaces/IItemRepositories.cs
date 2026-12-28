using TinapayanMMS.Domain.Entities;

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

    /// <summary>Every price there is, each with its item: read at once, so a price is of the purchasing unit its item says.</summary>
    Task<IReadOnlyList<(SupplierItem Entry, Item Item)>> PricedItemsAsync(CancellationToken cancellationToken);

    /// <summary>Every supplier's catalog entries.</summary>
    Task<IReadOnlyList<SupplierItem>> CatalogEntriesAsync(CancellationToken cancellationToken);

    /// <summary>Writes the item's name and category alone, stamping it saved now (the list's Rename and moves).</summary>
    Task UpdateNameAndCategoryAsync(int id, string name, int? categoryId, CancellationToken cancellationToken);

    /// <summary>
    /// The supplier's last price for each of the items, as their deliveries now say (docs/adr/0053): what was paid on the latest
    /// one with a price, any VAT in it, before discount, per the item's purchasing unit (its standard unit with none), dated the
    /// day it came; or an import's, where that's later or none has a price. With neither, the item is the supplier's with no
    /// price while something of it came from them, and else isn't theirs.
    /// </summary>
    Task PriceFromDeliveriesAsync(int supplierId, IEnumerable<int> itemIds, CancellationToken cancellationToken);

    /// <summary>
    /// Locks the items until the transaction ends, by id, against another save that would price them or post their stock: taken
    /// for all of them before either is written, so two saves of the same items wait and never lock each other out.
    /// </summary>
    Task LockAsync(IEnumerable<int> itemIds, CancellationToken cancellationToken);

    /// <summary>
    /// An import's entry: made, or its price written over, dated today where it's another. With <paramref name="isPriceSaid"/> false the
    /// file has no price column: the supplier is only listed.
    /// </summary>
    Task ImportCatalogEntryAsync(SupplierItem entry, bool isPriceSaid, CancellationToken cancellationToken);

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
