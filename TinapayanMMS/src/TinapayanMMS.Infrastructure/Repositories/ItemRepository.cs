using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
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

    public async Task SetLastPriceAsync(int itemId, int supplierId, decimal unitPrice, decimal unitFactor, VatType vatType, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);

        // Locked before its units are read, so an item's save giving it another purchasing unit rescales this price or is waited
        // for. NO KEY: two orders of the item both hold its key already, by their lines, and would wait for each other.
        await dbContext.Database.ExecuteSqlAsync($"SELECT id FROM items WHERE id = {itemId} FOR NO KEY UPDATE", cancellationToken);
        var item = await dbContext.Items.AsNoTracking().SingleAsync(i => i.Id == itemId, cancellationToken);
        await AddToCatalogAsync(dbContext, itemId, supplierId, cancellationToken);
        var entry = await dbContext.Set<SupplierItem>().SingleAsync(s => s.ItemId == itemId && s.SupplierId == supplierId, cancellationToken);
        entry.LastPrice = ApplicationCore.Rules.UnitConversionRules.Rescale(unitPrice, unitFactor, item.PurchasingFactor ?? 1m);
        entry.VatType = vatType;
        entry.PricedOn = DateOnly.FromDateTime(dbContext.LocalNow());
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task AddToCatalogAsync(int itemId, int supplierId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        await AddToCatalogAsync(dbContext, itemId, supplierId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task ImportCatalogEntryAsync(SupplierItem entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        await AddToCatalogAsync(dbContext, entry.ItemId, entry.SupplierId, cancellationToken);
        var kept = await dbContext.Set<SupplierItem>().SingleAsync(s => s.ItemId == entry.ItemId && s.SupplierId == entry.SupplierId, cancellationToken);
        if (kept.LastPrice != entry.LastPrice || kept.VatType != entry.VatType)
        {
            (kept.LastPrice, kept.VatType) = (entry.LastPrice, entry.VatType);
            kept.PricedOn = entry.LastPrice is null ? null : DateOnly.FromDateTime(dbContext.LocalNow());
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RescaleLastPricesAsync(int itemId, decimal fromFactor, decimal toFactor, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        foreach (var entry in await dbContext.Set<SupplierItem>().Where(s => s.ItemId == itemId && s.LastPrice != null).ToListAsync(cancellationToken))
        {
            entry.LastPrice = ApplicationCore.Rules.UnitConversionRules.Rescale(entry.LastPrice!.Value, fromFactor, toFactor);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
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

        // The orders' to write (docs/adr/0052), never an item's save.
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
