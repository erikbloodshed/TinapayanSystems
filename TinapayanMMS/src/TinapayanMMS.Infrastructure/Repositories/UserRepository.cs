using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Infrastructure.Services;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <inheritdoc cref="IUserRepository"/>
public sealed class UserRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IUserRepository
{
    public async Task<int> CountAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Users.CountAsync(cancellationToken);
    }

    public async Task<User?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Users.AsNoTracking().Include(u => u.Rights).SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
    }

    public async Task<User?> FindByUserNameAsync(string userName, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var trimmed = userName.Trim();
        return await dbContext.Users.AsNoTracking().Include(u => u.Rights)
            .SingleOrDefaultAsync(u => u.UserName == trimmed, cancellationToken);
    }

    public async Task<IReadOnlyList<User>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Users.AsNoTracking().Include(u => u.Rights).OrderBy(u => u.UserName).ToListAsync(cancellationToken);
    }

    public async Task<int> CountActiveAdministratorsAsync(int exceptUserId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Users.CountAsync(u => u.IsAdministrator && u.IsActive && u.Id != exceptUserId, cancellationToken);
    }

    public async Task LockUsersAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlRawAsync("LOCK TABLE users IN SHARE ROW EXCLUSIVE MODE", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SetDefaultLocationAsync(int userId, int? locationId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Users.Where(u => u.Id == userId)
            .ExecuteUpdateAsync(set => set.SetProperty(u => u.DefaultLocationId, locationId), cancellationToken);
    }

    public async Task<int> SaveAsync(User user, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        await dbContext.Database.ExecuteSqlRawAsync("LOCK TABLE users IN SHARE ROW EXCLUSIVE MODE", cancellationToken);
        user.UpdatedAt = dbContext.LocalNow();
        if (user.Id == 0)
        {
            dbContext.Users.Add(user);
        }
        else
        {
            await dbContext.UserAccessRights.Where(r => r.UserId == user.Id).ExecuteDeleteAsync(cancellationToken);
            var rights = user.Rights;
            user.Rights = [];
            dbContext.Users.Update(user);
            foreach (var right in rights)
            {
                right.Id = 0;
                right.UserId = user.Id;
                dbContext.UserAccessRights.Add(right);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return user.Id;
    }
}
