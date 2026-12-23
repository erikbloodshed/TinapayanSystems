using Tinapayan.Shared.Core.Interfaces;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.Items;

/// <summary>
/// A supplier's price for an item from a Supplier Catalogs file, with Items' Edit right: the one way but goods coming in it's
/// written (docs/adr/0053).
/// </summary>
internal sealed class SupplierPriceImport(
    IUnitOfWork unitOfWork, IItemRepository items, ISupplierRepository suppliers, ITaxingSchemeRepository schemes, ICurrentUser current, IChangeFeed changes)
{
    /// <summary>
    /// Runs <paramref name="import"/>, which reads the item and saves its price, with the item held: a save of it on another PC that
    /// gives it another purchasing unit, or a delivery that prices it, is waited for or waits.
    /// </summary>
    public async Task<T> HoldingAsync<T>(int itemId, Func<Task<T>> import, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Items);
        var result = await unitOfWork.RunAsync(
            async () =>
            {
                await items.LockAsync([itemId], cancellationToken);
                return await import();
            },
            cancellationToken);
        changes.Published(ChangeArea.Items, itemId);
        return result;
    }

    /// <summary>
    /// Saves the price, what is paid with any VAT in it, or only lists the supplier where the file says none; inside
    /// <see cref="HoldingAsync"/>.
    /// </summary>
    public Task SaveAsync(int itemId, CatalogEntry entry, bool isPriceSaid, CancellationToken cancellationToken) =>
        items.ImportCatalogEntryAsync(
            new SupplierItem { ItemId = itemId, SupplierId = entry.SupplierId, LastPrice = ItemRules.StoredPrice(entry.LastPrice) }, isPriceSaid, cancellationToken);

    /// <summary>
    /// What is paid for a price a file says stands to VAT as <paramref name="said"/>; nothing said goes by the supplier's taxing
    /// scheme, as it did in the files that had the column.
    /// </summary>
    public async Task<decimal> PaidAsync(int supplierId, decimal price, VatType? said, CancellationToken cancellationToken)
    {
        var schemeId = (await suppliers.FindAsync(supplierId, cancellationToken))?.TaxingSchemeId;
        var all = await schemes.GetAllAsync(cancellationToken);
        var theirs = all.FirstOrDefault(t => t.Id == schemeId && t.IsActive)?.Rate ?? 0m;
        return VatRules.Paid(price, VatRules.Of(said, theirs), VatRules.AddedRate(schemeId, all));
    }
}
