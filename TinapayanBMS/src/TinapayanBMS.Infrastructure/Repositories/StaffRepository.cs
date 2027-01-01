using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <summary>The staff. A save over a version saved since is refused by PostgreSQL itself, as a store's is.</summary>
public sealed class StaffRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IStaffRepository
{
    public async Task<IReadOnlyList<StaffMember>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Staff.AsNoTracking().OrderBy(s => s.Name).ToListAsync(cancellationToken);
    }

    public async Task<int> SaveAsync(StaffMember member, CancellationToken cancellationToken)
    {
        StaffRules.EnsureValid(member);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var storedName = member.Name;
        StaffMember saving;
        if (member.Id == 0)
        {
            saving = new StaffMember();
            dbContext.Staff.Add(saving);
        }
        else
        {
            saving = await dbContext.Staff.SingleOrDefaultAsync(s => s.Id == member.Id, cancellationToken)
                ?? throw new BusinessRuleException("That member of staff no longer exists. They may have been deleted on another computer.");
            dbContext.Entry(saving).Property(s => s.Version).OriginalValue = member.Version;
            storedName = saving.Name;
        }

        saving.Name = member.Name;
        saving.Roles = member.Roles;
        saving.IsActive = member.IsActive;
        if (member.Id != 0)
        {
            // An unchanged row's Save still writes it, so its version moves on and every save is one the others see.
            dbContext.Entry(saving).Property(s => s.Name).IsModified = true;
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
            throw new BusinessRuleException($"There is a member of staff called {member.Name} already.", ex);
        }

        return saving.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.Staff.Where(s => s.Id == id).ExecuteDeleteAsync(cancellationToken);
    }
}
