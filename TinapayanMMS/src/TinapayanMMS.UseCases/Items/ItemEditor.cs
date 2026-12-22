using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.StockControl;

namespace TinapayanMMS.UseCases.Items;

/// <summary>The Items screen's reads, with Items' View right (the catalog, Suppliers').</summary>
public interface IItemQueries
{
    Task<IReadOnlyList<ItemSummary>> ListAsync(CancellationToken cancellationToken);

    Task<ItemDetail> GetAsync(int id, CancellationToken cancellationToken);

    Task<ItemChoices> GetChoicesAsync(CancellationToken cancellationToken);

    /// <summary>What a supplier sells, with Suppliers' View right.</summary>
    Task<IReadOnlyList<SupplierCatalogLine>> GetCatalogAsync(int supplierId, CancellationToken cancellationToken);
}

/// <summary>An item's Save, with Items' Edit right.</summary>
public interface IItemEditor
{
    /// <summary>Adds or saves an item, its suppliers left as the orders keep them (docs/adr/0052); its id.</summary>
    Task<int> SaveAsync(ItemSaveRequest request, CancellationToken cancellationToken);

    /// <summary>The list's Rename, saved at once: refused over a save made since a form holding it took it.</summary>
    Task RenameAsync(ItemRename rename, CancellationToken cancellationToken);

    /// <summary>The list's moves to another category, saved together: refused over a save made since a form holding one took it.</summary>
    Task MoveAsync(ItemMoves moves, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IItemQueries"/>
internal sealed class ItemQueries(
    IItemRepository items, ICategoryRepository categories, IUnitOfMeasureRepository units, ILocationRepository locations, ISupplierRepository suppliers,
    IStockReads stock, IStoresSettingsRepository settings, ITaxingSchemeRepository schemes, ICurrentUser current) : IItemQueries
{
    public const string GoneText = "That item isn't there any more.";

    public async Task<IReadOnlyList<ItemSummary>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Items);
        var categoryNames = (await categories.GetAllAsync(cancellationToken)).ToDictionary(c => c.Id, c => c.Name);
        var abbreviations = (await units.GetAllAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.Abbreviation);
        var onHand = await stock.OnHandAsync(cancellationToken);
        return
        [
            .. (await items.ListAsync(cancellationToken)).Select(i => new ItemSummary(
                i.Id,
                i.Name,
                i.CategoryId,
                i.CategoryId is { } category && categoryNames.TryGetValue(category, out var named) ? named : null,
                abbreviations.TryGetValue(i.StandardUnitId, out var abbreviation) ? abbreviation : string.Empty,
                onHand.TryGetValue(i.Id, out var quantity) ? quantity : 0m,
                i.IsActive,
                i.RmsMaterialId,
                i.UpdatedAt,
                i.InventoryType)),
        ];
    }

    public async Task<ItemDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Items);
        var item = await items.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        if (item.Suppliers.Count == 0)
        {
            return ItemMapping.Detail(item, []);
        }

        // A scheme out of use taxes no new order, so it says nothing of a price either.
        var rates = (await schemes.GetAllAsync(cancellationToken)).Where(t => t.IsActive).ToDictionary(t => t.Id, t => t.Rate);
        var supplierRates = (await suppliers.ListAsync(cancellationToken))
            .ToDictionary(s => s.Id, s => s.TaxingSchemeId is { } scheme ? rates.GetValueOrDefault(scheme) : 0m);
        return ItemMapping.Detail(item, supplierRates);
    }

    public async Task<ItemChoices> GetChoicesAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Items);
        return new(
            [.. (await categories.GetAllAsync(cancellationToken)).Select(c => new Choice(c.Id, c.Name, true))],
            [.. (await units.GetAllAsync(cancellationToken)).Select(u => new UnitOfMeasureDetail(u.Id, u.Name, u.Abbreviation))],
            [.. (await locations.GetAllAsync(cancellationToken)).Select(LocationDetails.Of)],
            [.. (await suppliers.ListAsync(cancellationToken)).Select(s => new Choice(s.Id, s.Name, s.IsActive))],
            ReceivingFields.Of(await settings.GetAsync(cancellationToken)));
    }

    public async Task<IReadOnlyList<SupplierCatalogLine>> GetCatalogAsync(int supplierId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Suppliers);
        var unitNames = (await units.GetAllAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.Abbreviation);
        var schemeId = (await suppliers.FindAsync(supplierId, cancellationToken))?.TaxingSchemeId;
        var rate = (await schemes.GetAllAsync(cancellationToken)).FirstOrDefault(t => t.Id == schemeId && t.IsActive)?.Rate ?? 0m;
        return [.. (await items.CatalogOfAsync(supplierId, cancellationToken)).Select(row => new SupplierCatalogLine(
            row.Item.Id, row.Item.Name, row.Entry.LastPrice,
            unitNames.GetValueOrDefault(row.Item.PurchasingUnitId ?? row.Item.StandardUnitId, string.Empty), row.Entry.PricedOn,
            VatRules.Of(row.Entry.VatType, rate)))];
    }
}

/// <inheritdoc cref="IItemEditor"/>
internal sealed class ItemEditor(
    IUnitOfWork unitOfWork, IItemRepository items, IUnitOfMeasureRepository units, IStandardUnitConversion conversion,
    IStockPoster stock, ItemStoragePosting storage, ICurrentUser current, IChangeFeed changes) : IItemEditor
{
    // What a change of standard unit rewrites besides the item (docs/adr/0044): the screens showing them read them again.
    private static readonly ChangeArea[] ConvertedAreas =
        [ChangeArea.Stock, ChangeArea.PurchaseOrders, ChangeArea.Receiving, ChangeArea.MaterialTransfers, ChangeArea.Returns, ChangeArea.StockControl];

    public async Task<int> SaveAsync(ItemSaveRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Items);
        var item = ItemMapping.Entity(request.Item);
        decimal? perOld = null;
        int? adjusted = null;
        var id = await unitOfWork.RunAsync(
            async () =>
            {
                Item? was = null;
                if (item.Id != 0)
                {
                    var stored = await items.FindAsync(item.Id, cancellationToken) ?? throw new BusinessRuleException(ItemQueries.GoneText);
                    SavedVersionRules.EnsureNotSavedSince(stored.Name, stored.UpdatedAt, request.OpenedSavedAt);

                    if (item.StandardUnitId != stored.StandardUnitId)
                    {
                        perOld = await ChangeStandardUnitAsync(stored, item, request.StandardUnitConversion, cancellationToken);
                    }

                    // Set by the app itself, never by the form.
                    item.LastSupplierId = stored.LastSupplierId;
                    item.RmsMaterialId = stored.RmsMaterialId;
                    item.Measurements = request.Item.Measurements ?? stored.Measurements;

                    // It changes at any time (docs/adr/0047): what its forms' lines brought in or took out stays as it was.
                    item.InventoryType = request.Item.InventoryType ?? stored.InventoryType;
                    was = stored;
                }

                ItemRules.Normalize(item);
                await ItemMapping.EnsureApartAsync(items, item, cancellationToken);
                var saved = await items.SaveAsync(item, cancellationToken);
                if (was is not null && ItemRules.PriceRescale(was, item, perOld) is { } rescale)
                {
                    await items.RescaleLastPricesAsync(saved, rescale.From, rescale.To, cancellationToken);
                }

                // The Storage table's changes (docs/adr/0048), posted in the same transaction: in the unit the item was
                // read in, so not with a change of it.
                if (request.Storage is { Count: > 0 } places)
                {
                    if (perOld is not null)
                    {
                        throw new BusinessRuleException(StorageWithNewUnitText(item.Name));
                    }

                    item.Id = saved;
                    adjusted = await storage.PostAsync(item, places, cancellationToken);
                }

                return saved;
            },
            cancellationToken);
        changes.Published(ChangeArea.Items, id);
        if (adjusted is { } adjustment)
        {
            StockAdjustmentEditor.Published(changes, adjustment, []);
        }

        if (perOld is not null)
        {
            foreach (var area in ConvertedAreas)
            {
                changes.Published(area, 0);
            }
        }

        return id;
    }

    public static string StorageWithNewUnitText(string name) =>
        $"{name}'s standard unit changes in this save, and its Storage quantities are in the old one. Save the new unit first, then the quantities.";

    /// <summary>A conversion answered for a standard unit the item's no longer kept in: another PC changed it first.</summary>
    public static string ConvertedSinceText(string name) =>
        $"{name}'s standard unit was changed on another PC while yours was being picked. Open it again without saving, and pick the unit again.";

    public static string StandardUnitFixedText(string name) =>
        $"{name} has stock, forms or prices in its standard unit, so it changes only on the Items screen, which asks how many of the new unit one of the old is.";

    // A saved item's standard unit changed: its records converted by how many of the new unit one of the old is, or, with
    // no conversion, refused while it has any. The conversion as it was made; null with none.
    private async Task<decimal?> ChangeStandardUnitAsync(Item stored, Item typed, UnitConversionAnswer? answer, CancellationToken cancellationToken)
    {
        if (answer is null)
        {
            // A supplier's price of a unit it would be of no more is one too: nothing says what it would be (docs/adr/0052).
            var losesPrices = (stored.PurchasingUnitId ?? stored.StandardUnitId) != (typed.PurchasingUnitId ?? typed.StandardUnitId)
                && stored.Suppliers.Any(s => s.LastPrice is not null);
            return losesPrices || await conversion.HasRecordsAsync(stored.Id, cancellationToken)
                ? throw new BusinessRuleException(StandardUnitFixedText(stored.Name))
                : null;
        }

        if (answer.FromUnitId != stored.StandardUnitId)
        {
            throw new BusinessRuleException(ConvertedSinceText(stored.Name));
        }

        var newUnitId = typed.StandardUnitId;
        var all = await units.GetAllAsync(cancellationToken);
        var from = all.FirstOrDefault(u => u.Id == stored.StandardUnitId)?.Abbreviation ?? string.Empty;
        var to = all.FirstOrDefault(u => u.Id == newUnitId)?.Abbreviation ?? throw new BusinessRuleException("That unit isn't there any more.");
        var change = new StandardUnitChange(
            stored.Id, stored.Name, stored.StandardUnitId, from, newUnitId, to, UnitConversionRules.StoredConversion(answer.PerOld, from, to), current.User.Id);
        await conversion.ConvertAsync(change, cancellationToken);
        await stock.RescaleAsync(stored.Id, change.PerOld, cancellationToken);
        return change.PerOld;
    }

    public async Task RenameAsync(ItemRename rename, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Items);
        var name = TextRules.Required(rename.Name, Item.NameMaxLength, "the item's name");
        await unitOfWork.RunAsync(
            async () =>
            {
                var stored = await EnsureNotSavedSinceAsync(rename.ItemId, rename.Checks, cancellationToken);
                stored.Name = name;
                await ItemMapping.EnsureApartAsync(items, stored, cancellationToken);
                await items.UpdateNameAndCategoryAsync(stored.Id, name, stored.CategoryId, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.Items, rename.ItemId);
    }

    public async Task MoveAsync(ItemMoves moves, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Items);
        await unitOfWork.RunAsync(
            async () =>
            {
                foreach (var move in moves.Moves)
                {
                    var stored = await EnsureNotSavedSinceAsync(move.ItemId, moves.Checks, cancellationToken);
                    await items.UpdateNameAndCategoryAsync(stored.Id, stored.Name, move.CategoryId, cancellationToken);
                }

                return true;
            },
            cancellationToken);
        foreach (var move in moves.Moves)
        {
            changes.Published(ChangeArea.Items, move.ItemId);
        }
    }

    // The item as stored, once no form holding it with changes took it before a save made since.
    private async Task<Item> EnsureNotSavedSinceAsync(int id, IReadOnlyList<SavedVersionCheck> checks, CancellationToken cancellationToken)
    {
        var stored = await items.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(ItemQueries.GoneText);
        if (checks.FirstOrDefault(c => c.RecordId == id) is { } check)
        {
            SavedVersionRules.EnsureNotSavedSince(stored.Name, stored.UpdatedAt, check.OpenedSavedAt);
        }

        return stored;
    }
}

/// <summary>An item to and from what crosses the wire.</summary>
internal static class ItemMapping
{
    /// <param name="supplierRates">The rate of each supplier's taxing scheme, by the supplier's id.</param>
    public static ItemDetail Detail(Item i, Dictionary<int, decimal> supplierRates) => new(
        i.Id, i.Name, i.Description, i.CategoryId, i.StandardUnitId, i.PurchasingUnitId, i.PurchasingFactor, i.IssuingUnitId, i.IssuingFactor,
        i.ReorderPoint, i.ReorderQuantity, i.PreferredSupplierId, i.LastSupplierId, i.DefaultLocationId, i.DefaultSublocation,
        i.Remarks, i.IsActive, i.RmsMaterialId, i.UpdatedAt,
        [.. i.Suppliers.Select(s => new CatalogEntry(
            s.SupplierId, s.LastPrice, s.VatType, VatRules.Of(null, supplierRates.GetValueOrDefault(s.SupplierId))))], i.Measurements,
        i.InventoryType);

    public static Item Entity(ItemDetail d) => new()
    {
        Id = d.Id,
        Name = d.Name,
        Description = d.Description,
        CategoryId = d.CategoryId,
        StandardUnitId = d.StandardUnitId,
        PurchasingUnitId = d.PurchasingUnitId,
        PurchasingFactor = d.PurchasingFactor,
        IssuingUnitId = d.IssuingUnitId,
        IssuingFactor = d.IssuingFactor,
        ReorderPoint = d.ReorderPoint,
        ReorderQuantity = d.ReorderQuantity,
        PreferredSupplierId = d.PreferredSupplierId,
        DefaultLocationId = d.DefaultLocationId,
        DefaultSublocation = d.DefaultSublocation,
        Measurements = d.Measurements ?? ItemMeasurements.None,
        InventoryType = d.InventoryType ?? InventoryType.Stocked,
        Remarks = d.Remarks,
        IsActive = d.IsActive,
    };

    /// <summary>Refuses an item whose name another has, ignoring case.</summary>
    public static async Task EnsureApartAsync(IItemRepository items, Item item, CancellationToken cancellationToken)
    {
        if (await items.FindClashAsync(item.Id, item.Name, cancellationToken) is { } clash)
        {
            throw new BusinessRuleException($"There's already an item named {clash.Name}. Each item needs a name of its own.");
        }
    }
}
