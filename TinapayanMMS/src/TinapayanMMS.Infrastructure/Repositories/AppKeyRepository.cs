using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <inheritdoc cref="IAppKeyRepository"/>
public sealed class AppKeyRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IAppKeyRepository
{
    public async Task<AppKey?> FindAsync(byte[] keyHash, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.AppKeys.AsNoTracking()
            .Include(k => k.User!).ThenInclude(u => u.Rights)
            .SingleOrDefaultAsync(k => k.KeyHash == keyHash && (k.UserId == null || k.User!.IsActive), cancellationToken);
    }

    public async Task<IReadOnlyList<AppKey>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.AppKeys.AsNoTracking().Include(k => k.User).OrderBy(k => k.Name).ToListAsync(cancellationToken);
    }

    public async Task<int> AddAsync(AppKey key, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        dbContext.AppKeys.Add(key);
        await dbContext.SaveChangesAsync(cancellationToken);
        return key.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.AppKeys.Where(k => k.Id == id).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task TouchAsync(int id, DateTime now, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.AppKeys.Where(k => k.Id == id).ExecuteUpdateAsync(set => set.SetProperty(k => k.LastUsedAt, now), cancellationToken);
    }
}
