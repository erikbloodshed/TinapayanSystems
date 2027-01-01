using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <summary>The stores. A save over a version saved since is refused by PostgreSQL itself, as a group's is.</summary>
public sealed class StoreRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IStoreRepository
{
    private const string GoneText = "That store no longer exists. It may have been deleted on another computer.";

    public async Task<IReadOnlyList<Store>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Stores.AsNoTracking().OrderBy(s => s.Name).ToListAsync(cancellationToken);
    }

    public async Task<int> SaveAsync(Store store, CancellationToken cancellationToken)
    {
        StoreRules.EnsureValid(store);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var storedName = store.Name;
        var saving = store;
        if (store.Id == 0)
        {
            saving = new Store { Name = store.Name, IsActive = store.IsActive };
            dbContext.Stores.Add(saving);
        }
        else
        {
            saving = await dbContext.Stores.SingleOrDefaultAsync(s => s.Id == store.Id, cancellationToken)
                ?? throw new BusinessRuleException(GoneText);
            dbContext.Entry(saving).Property(s => s.Version).OriginalValue = store.Version;
            storedName = saving.Name;
            saving.Name = store.Name;
            saving.IsActive = store.IsActive;
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(storedName, ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new BusinessRuleException($"There is a store called {store.Name} already.", ex);
        }

        return saving.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var store = await dbContext.Stores.SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (store is null)
        {
            return;
        }

        if (await dbContext.ProductionOrders.AnyAsync(o => o.StoreId == id, cancellationToken)
            || await dbContext.StandingOrders.AnyAsync(s => s.StoreId == id, cancellationToken))
        {
            throw new BusinessRuleException($"{store.Name} has orders in the register, which keep it. Clear Active instead, and it is no longer offered.");
        }

        dbContext.Stores.Remove(store);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
