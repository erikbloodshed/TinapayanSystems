using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.Items;

/// <summary>
/// A supplier's price for an item from a Supplier Catalogs file, with Items' Edit right: the one way but a purchase order
/// it's written (docs/adr/0052).
/// </summary>
internal sealed class SupplierPriceImport(IItemRepository items, ICurrentUser current, IChangeFeed changes)
{
    public async Task SaveAsync(int itemId, CatalogEntry entry, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Items);
        await items.ImportCatalogEntryAsync(
            new SupplierItem { ItemId = itemId, SupplierId = entry.SupplierId, LastPrice = ItemRules.StoredPrice(entry.LastPrice), VatType = entry.VatType }, cancellationToken);
        changes.Published(ChangeArea.Items, itemId);
    }
}
