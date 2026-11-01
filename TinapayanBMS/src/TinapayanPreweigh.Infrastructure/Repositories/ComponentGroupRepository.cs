using Microsoft.EntityFrameworkCore;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;

namespace TinapayanPreweigh.Infrastructure.Repositories;

public sealed class ComponentGroupRepository(IDbContextFactory<TinapayanPreweighDbContext> dbContextFactory) : IComponentGroupRepository
{
    public async Task<IReadOnlyList<ComponentGroup>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.ComponentGroups.AsNoTracking().OrderBy(g => g.SortOrder).ThenBy(g => g.Name).ToListAsync(cancellationToken);
    }

    public async Task<int> SaveAsync(ComponentGroup group, CancellationToken cancellationToken)
    {
        ComponentGroupRules.EnsureValid(group);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (group.Id == 0)
        {
            dbContext.ComponentGroups.Add(group);
        }
        else
        {
            var saved = await dbContext.ComponentGroups.SingleOrDefaultAsync(g => g.Id == group.Id, cancellationToken)
                ?? throw new BusinessRuleException("That group is no longer there. It may have been deleted on another PC.");
            saved.Name = group.Name;
            saved.SortOrder = group.SortOrder;
            saved.UseByHours = group.UseByHours;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return group.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var group = await dbContext.ComponentGroups.SingleOrDefaultAsync(g => g.Id == id, cancellationToken);
        if (group is null)
        {
            return;
        }

        var mixes = await dbContext.MixLineParts.Where(p => p.GroupId == id).Select(p => p.RmsSubAssemblyId).Distinct().CountAsync(cancellationToken);
        if (mixes > 0)
        {
            throw new BusinessRuleException(
                $"{(mixes == 1 ? "1 mix weighs" : $"{mixes} mixes weigh")} part of a batch into {group.Name}. Move those parts to another group on the Mixes screen first.");
        }

        dbContext.ComponentGroups.Remove(group);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
