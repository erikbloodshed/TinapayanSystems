using Microsoft.EntityFrameworkCore;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Infrastructure.Configurations;

namespace TinapayanPreweigh.Infrastructure.Repositories;

public sealed class GroupAssignmentRepository(IDbContextFactory<TinapayanPreweighDbContext> dbContextFactory) : IGroupAssignmentRepository
{
    public async Task<IReadOnlyList<GroupAssignment>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.GroupAssignments.AsNoTracking().OrderBy(a => a.Id).ToListAsync(cancellationToken);
    }

    public async Task SetAsync(AssignmentKey key, int? groupId, string cachedName, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var saved = await dbContext.GroupAssignments.SingleOrDefaultAsync(
            a => a.Scope == key.Scope
                && a.RmsCategoryId == key.RmsCategoryId
                && a.RmsIngredientId == key.RmsIngredientId
                && a.RmsSubAssemblyId == key.RmsSubAssemblyId,
            cancellationToken);

        if (groupId is not { } id)
        {
            if (saved is not null)
            {
                dbContext.GroupAssignments.Remove(saved);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return;
        }

        if (!await dbContext.ComponentGroups.AnyAsync(g => g.Id == id, cancellationToken))
        {
            throw new BusinessRuleException("That group is no longer there. It may have been deleted on another PC.");
        }

        var name = cachedName.Trim();
        name = name.Length <= GroupAssignmentConfiguration.CachedNameMaxLength ? name : name[..GroupAssignmentConfiguration.CachedNameMaxLength];
        if (saved is null)
        {
            dbContext.GroupAssignments.Add(new GroupAssignment
            {
                Scope = key.Scope,
                RmsCategoryId = key.RmsCategoryId,
                RmsIngredientId = key.RmsIngredientId,
                RmsSubAssemblyId = key.RmsSubAssemblyId,
                GroupId = id,
                CachedName = name,
            });
        }
        else
        {
            saved.GroupId = id;
            saved.CachedName = name;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
