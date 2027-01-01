using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Infrastructure.Services;

namespace TinapayanMMS.Infrastructure.Repositories;

public sealed class ItemRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IItemRepository
{
    public async Task<IReadOnlyList<Item>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Items.AsNoTracking().OrderBy(i => i.Name).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Item>> ListWithCatalogsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Items.AsNoTracking().Include(i => i.Suppliers.OrderBy(s => s.Id)).OrderBy(i => i.Name).AsSplitQuery().ToListAsync(cancellationToken);
    }

    public async Task<Item?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var item = await dbContext.Items.AsNoTracking().Include(i => i.Suppliers).SingleOrDefaultAsync(i => i.Id == id, cancellationToken);
        item?.Suppliers.Sort((a, b) => a.Id.CompareTo(b.Id));
        return item;
    }

    public async Task<Item?> FindClashAsync(int id, string name, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        // The column's collation ignores case, so = matches "FLOUR" to "Flour".
        return await dbContext.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id != id && i.Name == name, cancellationToken);
    }

    public async Task<IReadOnlyList<(SupplierItem Entry, Item Item)>> CatalogOfAsync(int supplierId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await dbContext.Set<SupplierItem>().AsNoTracking()
            .Where(s => s.SupplierId == supplierId)
            .Join(dbContext.Items.AsNoTracking(), s => s.ItemId, i => i.Id, (s, i) => new { Entry = s, Item = i })
            .OrderBy(row => row.Item.Name)
            .ToListAsync(cancellationToken);
        return [.. rows.Select(row => (row.Entry, row.Item))];
    }

    public async Task<IReadOnlyList<(SupplierItem Entry, Item Item)>> PricedItemsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var rows = await dbContext.Set<SupplierItem>().AsNoTracking()
            .Where(s => s.LastPrice != null)
            .Join(dbContext.Items.AsNoTracking(), s => s.ItemId, i => i.Id, (s, i) => new { Entry = s, Item = i })
            .ToListAsync(cancellationToken);
        return [.. rows.Select(row => (row.Entry, row.Item))];
    }

    public async Task<IReadOnlyList<SupplierItem>> CatalogEntriesAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Set<SupplierItem>().AsNoTracking().OrderBy(s => s.SupplierId).ThenBy(s => s.ItemId).ToListAsync(cancellationToken);
    }

    public async Task UpdateNameAndCategoryAsync(int id, string name, int? categoryId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var now = dbContext.LocalNow();
        await dbContext.Items.Where(i => i.Id == id).ExecuteUpdateAsync(
            set => set.SetProperty(i => i.Name, name).SetProperty(i => i.CategoryId, categoryId).SetProperty(i => i.UpdatedAt, now),
            cancellationToken);
    }

    public async Task<IReadOnlyList<ItemUnitChange>> UnitChangesAfterAsync(int itemId, DateTime after, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.ItemUnitChanges.AsNoTracking().Where(c => c.ItemId == itemId && c.ChangedAt > after)
            .OrderBy(c => c.ChangedAt).ThenBy(c => c.Id).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<(int ItemId, int UnitId)>> FormerStandardUnitsAsync(IEnumerable<int> itemIds, CancellationToken cancellationToken)
    {
        var ids = itemIds.Distinct().ToList();
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var former = await dbContext.ItemUnitChanges.AsNoTracking().Where(c => ids.Contains(c.ItemId))
            .Select(c => new { c.ItemId, c.FromUnitId }).ToListAsync(cancellationToken);
        return former.Select(c => (c.ItemId, c.FromUnitId)).ToHashSet();
    }

    public async Task LockAsync(IEnumerable<int> itemIds, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await LockAsync(dbContext, [.. itemIds.Distinct()], cancellationToken);
    }

    // NO KEY: two orders of an item both hold its key already, by their lines, and would wait for each other.
    private static Task<int> LockAsync(TinapayanMMSDbContext dbContext, int[] ids, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlAsync($"SELECT id FROM items WHERE id = ANY({ids}) ORDER BY id FOR NO KEY UPDATE", cancellationToken);

    public async Task PriceFromDeliveriesAsync(int supplierId, IEnumerable<int> itemIds, CancellationToken cancellationToken)
    {
        int[] ids = [.. itemIds.Distinct().Order()];
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);

        // Before their units are read, so an item's save giving it another purchasing unit rescales the price or is waited for.
        await LockAsync(dbContext, ids, cancellationToken);
        foreach (var itemId in ids)
        {
            await PriceFromDeliveriesAsync(dbContext, supplierId, itemId, cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private static async Task PriceFromDeliveriesAsync(TinapayanMMSDbContext dbContext, int supplierId, int itemId, CancellationToken cancellationToken)
    {
        var deliveries = DeliveriesOf(dbContext, supplierId, itemId);
        if (await deliveries.AnyAsync(cancellationToken))
        {
            await AddToCatalogAsync(dbContext, itemId, supplierId, cancellationToken);
        }
        else
        {
            await dbContext.Set<SupplierItem>()
                .Where(s => s.ItemId == itemId && s.SupplierId == supplierId && s.ImportedPrice == null && s.ImportedOn == null)
                .ExecuteDeleteAsync(cancellationToken);
        }

        if (await dbContext.Set<SupplierItem>().SingleOrDefaultAsync(s => s.ItemId == itemId && s.SupplierId == supplierId, cancellationToken) is not { } entry)
        {
            return;
        }

        if (await LatestPricedAsync(deliveries, cancellationToken) is not { } latest || await IsImportLaterAsync(entry, deliveries, latest, cancellationToken))
        {
            (entry.LastPrice, entry.PricedOn) = (entry.ImportedPrice, entry.ImportedPricedOn);
            return;
        }

        // A price of the unit the item is purchased in stays the price of one, whatever it holds now, as an item's save has it.
        var item = await dbContext.Items.AsNoTracking().SingleAsync(i => i.Id == itemId, cancellationToken);
        var price = latest.Line.UnitId == (item.PurchasingUnitId ?? item.StandardUnitId) ? latest.Line.UnitPrice
            : UnitConversionRules.Rescale(latest.Line.UnitPrice, latest.Line.UomFactor, item.PurchasingFactor ?? 1m);
        var vat = new LastOrderedLine(latest.Line, latest.TaxRate, latest.PricesIncludeTax).VatType;
        (entry.LastPrice, entry.PricedOn) = (VatRules.Paid(price, vat, latest.TaxRate), latest.ReceivedOn);
    }

    // What came of an item from a supplier, with the order line and the tax it was ordered at. Its properties are set, not passed
    // to a constructor, which a query can't look into.
    private sealed record Delivery
    {
        public required DateOnly ReceivedOn { get; init; }

        public required int Id { get; init; }

        public required PurchaseOrderLine Line { get; init; }

        public required decimal TaxRate { get; init; }

        public required bool PricesIncludeTax { get; init; }
    }

    private static IQueryable<Delivery> DeliveriesOf(TinapayanMMSDbContext dbContext, int supplierId, int itemId) =>
        from came in dbContext.ReceivedLines
        where came.ItemId == itemId
        join line in dbContext.Set<PurchaseOrderLine>() on came.PurchaseOrderLineId equals line.Id
        join order in dbContext.PurchaseOrders on came.PurchaseOrderId equals order.Id
        where order.SupplierId == supplierId
        select new Delivery { ReceivedOn = came.ReceivedOn, Id = came.Id, Line = line, TaxRate = order.TaxRate, PricesIncludeTax = order.PricesIncludeTax };

    // Those that weren't free.
    private static IQueryable<Delivery> Priced(IQueryable<Delivery> deliveries) =>
        deliveries.Where(d => d.Line.UomFactor > 0m && d.Line.UnitPrice > 0m
            && (d.Line.IsDiscountPercent ? d.Line.Discount < 100m : d.Line.Discount < d.Line.UnitPrice));

    private static Task<Delivery?> LatestPricedAsync(IQueryable<Delivery> deliveries, CancellationToken cancellationToken) =>
        Priced(deliveries)
            .OrderByDescending(d => d.ReceivedOn).ThenByDescending(d => d.Id)
            .AsNoTracking().FirstOrDefaultAsync(cancellationToken);

    // An import says the price, or that there is none, over the deliveries before it; one that only listed the supplier says neither. One that only repeated a delivery's says nothing of its own while that
    // delivery is there and has a price, whatever day it's moved to.
    private static async Task<bool> IsImportLaterAsync(SupplierItem entry, IQueryable<Delivery> deliveries, Delivery latest, CancellationToken cancellationToken) =>
        entry is { ImportedOn: { } on } && (entry.ImportedPrice is not null || entry.ImportedAfterLineId is not null)
        && (on > latest.ReceivedOn || (on == latest.ReceivedOn && entry.ImportedAfterLineId >= latest.Id))
        && !(entry.ImportedRepeatsLineId is { } repeated && await Priced(deliveries).AnyAsync(d => d.Id == repeated, cancellationToken));

    public async Task ImportCatalogEntryAsync(SupplierItem entry, bool isPriceSaid, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        await AddToCatalogAsync(dbContext, entry.ItemId, entry.SupplierId, cancellationToken);
        var kept = await dbContext.Set<SupplierItem>().SingleAsync(s => s.ItemId == entry.ItemId && s.SupplierId == entry.SupplierId, cancellationToken);
        var today = DateOnly.FromDateTime(dbContext.LocalNow());
        // A blank clears the price there is; said again, it's cleared as of now. With none yet, it only lists the supplier.
        var clearedAgain = entry.LastPrice is null && kept is { LastPrice: null, ImportedPrice: null, ImportedAfterLineId: not null };
        if (isPriceSaid && (entry.LastPrice is not null || kept.LastPrice is not null || clearedAgain))
        {
            // The price a delivery left, said by the file too, is as of that delivery, which still puts it right: one that came since
            // says otherwise, and the import is what's left without it.
            var deliveries = DeliveriesOf(dbContext, entry.SupplierId, entry.ItemId);
            var repeated = entry.LastPrice is not null && kept.LastPrice == entry.LastPrice
                && await LatestPricedAsync(deliveries, cancellationToken) is { } latest && !await IsImportLaterAsync(kept, deliveries, latest, cancellationToken)
                    ? latest : null;
            DateOnly? pricedOn = entry.LastPrice is null ? null : today;
            // Given again, it keeps its day, unless another delivery said the price since the last import.
            if ((repeated is not null && repeated.Id != kept.ImportedRepeatsLineId) || kept.LastPrice != entry.LastPrice || kept.ImportedPrice != entry.LastPrice)
            {
                kept.ImportedPricedOn = pricedOn;
            }

            if (kept.LastPrice != entry.LastPrice)
            {
                (kept.LastPrice, kept.PricedOn) = (entry.LastPrice, pricedOn);
            }

            (kept.ImportedPrice, kept.ImportedOn, kept.ImportedRepeatsLineId) = (entry.LastPrice, repeated?.ReceivedOn ?? today, repeated?.Id);
            kept.ImportedAfterLineId = repeated?.Id ?? await dbContext.ReceivedLines.Where(l => l.ItemId == entry.ItemId).MaxAsync(l => (int?)l.Id, cancellationToken) ?? 0;
        }
        else
        {
            // Said to sell it, at no price yet: theirs whatever comes, or is taken back.
            kept.ImportedOn ??= today;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RescaleLastPricesAsync(int itemId, decimal fromFactor, decimal toFactor, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        foreach (var entry in await dbContext.Set<SupplierItem>().Where(s => s.ItemId == itemId).ToListAsync(cancellationToken))
        {
            entry.LastPrice = Rescaled(entry.LastPrice);
            entry.ImportedPrice = Rescaled(entry.ImportedPrice);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        decimal? Rescaled(decimal? price) => price is { } one ? UnitConversionRules.Rescale(one, fromFactor, toFactor) : null;
    }

    // In one statement, not a look and then an insert: two orders saved at once can add the same item to one supplier, and
    // the second waits for the first and finds its entry there, where its own would be refused and its order with it.
    private static Task<int> AddToCatalogAsync(TinapayanMMSDbContext dbContext, int itemId, int supplierId, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlAsync(
            $"INSERT INTO supplier_items (item_id, supplier_id) VALUES ({itemId}, {supplierId}) ON CONFLICT (supplier_id, item_id) DO NOTHING", cancellationToken);

    public async Task<int> SaveAsync(Item item, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        item.UpdatedAt = dbContext.LocalNow();

        // The deliveries' to write (docs/adr/0052), never an item's save.
        item.Suppliers = [];
        if (item.Id == 0)
        {
            dbContext.Items.Add(item);
        }
        else
        {
            dbContext.Items.Update(item);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return item.Id;
    }
}
