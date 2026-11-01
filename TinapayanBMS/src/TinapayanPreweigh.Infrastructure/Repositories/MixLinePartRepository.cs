using Microsoft.EntityFrameworkCore;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rules;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Infrastructure.Configurations;

namespace TinapayanPreweigh.Infrastructure.Repositories;

public sealed class MixLinePartRepository(IDbContextFactory<TinapayanPreweighDbContext> dbContextFactory) : IMixLinePartRepository
{
    public async Task<IReadOnlyList<MixLinePart>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.MixLineParts.AsNoTracking().OrderBy(p => p.Id).ToListAsync(cancellationToken);
    }

    public async Task SetAsync(int subAssemblyId, int ingredientId, IReadOnlyList<LinePart> parts, string cachedName, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var groupIds = parts.Select(p => p.GroupId).Distinct().ToList();
        if (await dbContext.ComponentGroups.CountAsync(g => groupIds.Contains(g.Id), cancellationToken) != groupIds.Count)
        {
            throw new BusinessRuleException("That group is no longer there. It may have been deleted on another PC.");
        }

        // The old parts go and the new come in one SaveChanges, so the line is never half divided.
        dbContext.MixLineParts.RemoveRange(await dbContext.MixLineParts
            .Where(p => p.RmsSubAssemblyId == subAssemblyId && p.RmsIngredientId == ingredientId)
            .ToListAsync(cancellationToken));

        var name = cachedName.Trim();
        name = name.Length <= MixLinePartConfiguration.CachedNameMaxLength ? name : name[..MixLinePartConfiguration.CachedNameMaxLength];
        dbContext.MixLineParts.AddRange(parts.Select(p => new MixLinePart
        {
            RmsSubAssemblyId = subAssemblyId,
            RmsIngredientId = ingredientId,
            GroupId = p.GroupId,
            Grams = p.Grams,
            CachedName = name,
        }));
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}
