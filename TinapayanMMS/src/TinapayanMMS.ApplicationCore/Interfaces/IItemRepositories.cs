using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>The items, each read and written with its suppliers' catalog entries.</summary>
public interface IItemRepository
{
    /// <summary>Every item, active or not, by name, without their catalogs.</summary>
    Task<IReadOnlyList<Item>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Every item, active or not, by name, with their catalogs.</summary>
    Task<IReadOnlyList<Item>> ListWithCatalogsAsync(CancellationToken cancellationToken);

    /// <summary>The item with its catalog.</summary>
    Task<Item?> FindAsync(int id, CancellationToken cancellationToken);

    /// <summary>Another item with the code or the name, ignoring case; null with none.</summary>
    Task<Item?> FindClashAsync(int id, string code, string name, CancellationToken cancellationToken);

    /// <summary>The codes of the items in a category, for its next code.</summary>
    Task<IReadOnlyList<string>> CodesInAsync(int categoryId, CancellationToken cancellationToken);

    /// <summary>The TinapayanRMS raw material ids already linked to an item.</summary>
    Task<IReadOnlySet<int>> LinkedRmsIdsAsync(CancellationToken cancellationToken);

    /// <summary>The catalog entries of a supplier, with their items.</summary>
    Task<IReadOnlyList<(SupplierItem Entry, Item Item)>> CatalogOfAsync(int supplierId, CancellationToken cancellationToken);

    /// <summary>Writes the item's name and category alone, stamping it saved now (the list's Rename and moves).</summary>
    Task UpdateNameAndCategoryAsync(int id, string name, int? categoryId, CancellationToken cancellationToken);

    /// <summary>
    /// The supplier's last price for the item, as a placed purchase order confirms it: per their pack (their own, or the
    /// item's purchasing unit), dated today, its catalog entry made when there's none.
    /// </summary>
    Task SetLastPriceAsync(int itemId, int supplierId, decimal unitPrice, decimal unitFactor, CancellationToken cancellationToken);

    /// <summary>Adds the item, or writes over the saved one with its id, its catalog whole, a price changed there dated today; its id.</summary>
    Task<int> SaveAsync(Item item, CancellationToken cancellationToken);
}

/// <summary>Settings → TinapayanRMS: one row, its defaults when there's none.</summary>
public interface IRmsSettingsRepository
{
    Task<RmsSettings> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(RmsSettings settings, CancellationToken cancellationToken);
}
