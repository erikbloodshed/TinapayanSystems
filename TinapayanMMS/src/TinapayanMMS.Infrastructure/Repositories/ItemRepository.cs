using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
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

    public async Task<Item?> FindClashAsync(int id, string code, string name, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        // The columns' collation ignores case, so = matches "FLOUR" to "Flour".
        return await dbContext.Items.AsNoTracking().FirstOrDefaultAsync(i => i.Id != id && (i.Code == code || i.Name == name), cancellationToken);
    }

    public async Task<IReadOnlyList<string>> CodesInAsync(int categoryId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Items.Where(i => i.CategoryId == categoryId).Select(i => i.Code).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlySet<int>> LinkedRmsIdsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return (await dbContext.Items.Where(i => i.RmsMaterialId != null).Select(i => i.RmsMaterialId!.Value).ToListAsync(cancellationToken)).ToHashSet();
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

    public async Task SetLastPriceAsync(int itemId, int supplierId, decimal unitPrice, decimal unitFactor, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        var item = await dbContext.Items.AsNoTracking().SingleAsync(i => i.Id == itemId, cancellationToken);
        var entry = await dbContext.Set<SupplierItem>().SingleOrDefaultAsync(s => s.ItemId == itemId && s.SupplierId == supplierId, cancellationToken);
        if (entry is null)
        {
            entry = new SupplierItem { ItemId = itemId, SupplierId = supplierId };
            dbContext.Add(entry);
        }

        var packFactor = entry.PackFactor ?? item.PurchasingFactor ?? 1m;
        entry.LastPrice = ApplicationCore.Rules.UnitConversionRules.Rescale(unitPrice, unitFactor, packFactor);
        entry.PricedOn = DateOnly.FromDateTime(dbContext.LocalNow());
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<int> SaveAsync(Item item, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        item.UpdatedAt = dbContext.LocalNow();
        var suppliers = item.Suppliers;
        item.Suppliers = [];
        var before = item.Id == 0 ? [] : await dbContext.Set<SupplierItem>().AsNoTracking().Where(s => s.ItemId == item.Id).ToDictionaryAsync(s => s.SupplierId, cancellationToken);
        var today = DateOnly.FromDateTime(item.UpdatedAt.Value);
        if (item.Id == 0)
        {
            dbContext.Items.Add(item);
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        else
        {
            dbContext.Items.Update(item);
            await dbContext.Set<SupplierItem>().Where(s => s.ItemId == item.Id).ExecuteDeleteAsync(cancellationToken);
        }

        foreach (var entry in suppliers)
        {
            dbContext.Add(new SupplierItem
            {
                ItemId = item.Id,
                SupplierId = entry.SupplierId,
                SupplierCode = entry.SupplierCode,
                PackUnitId = entry.PackUnitId,
                PackFactor = entry.PackFactor,
                LastPrice = entry.LastPrice,
                PricedOn = entry.LastPrice is null ? null
                    : before.TryGetValue(entry.SupplierId, out var was) && was.LastPrice == entry.LastPrice && was.PackFactor == entry.PackFactor ? was.PricedOn
                    : today,
                LeadTimeDays = entry.LeadTimeDays,
            });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        item.Suppliers = suppliers;
        return item.Id;
    }
}

public sealed class RmsSettingsRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IRmsSettingsRepository
{
    public async Task<RmsSettings> GetAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.RmsSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? new RmsSettings();
    }

    public async Task SaveAsync(RmsSettings settings, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        settings.Id = RmsSettings.SingletonId;
        if (await dbContext.RmsSettings.AnyAsync(cancellationToken))
        {
            dbContext.RmsSettings.Update(settings);
        }
        else
        {
            dbContext.RmsSettings.Add(settings);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
