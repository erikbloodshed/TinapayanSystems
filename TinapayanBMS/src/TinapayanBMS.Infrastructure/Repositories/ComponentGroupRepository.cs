using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <summary>
/// The component groups. A save or a rename over a version saved since the form opened it is refused by PostgreSQL itself:
/// the opened version is made the row's original xmin, so the write finds no row and EF Core throws, which is said as
/// SavedVersionRules says it.
/// </summary>
public sealed class ComponentGroupRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IComponentGroupRepository
{
    private const string GoneText = "That group no longer exists. It may have been deleted on another computer.";

    public async Task<IReadOnlyList<ComponentGroup>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.ComponentGroups.AsNoTracking().OrderBy(g => g.SortOrder).ThenBy(g => g.Name).ToListAsync(cancellationToken);
    }

    public async Task<int> SaveAsync(ComponentGroup group, CancellationToken cancellationToken)
    {
        ComponentGroupRules.EnsureValid(group);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        // A refusal names the group as it's saved now, as RMS's does: another PC may have renamed it.
        var storedName = group.Name;
        if (group.Id == 0)
        {
            dbContext.ComponentGroups.Add(group);
        }
        else
        {
            var saved = await dbContext.ComponentGroups.SingleOrDefaultAsync(g => g.Id == group.Id, cancellationToken)
                ?? throw new BusinessRuleException(GoneText);
            dbContext.Entry(saved).Property(g => g.Version).OriginalValue = group.Version;
            storedName = saved.Name;
            saved.Name = group.Name;
            saved.SortOrder = group.SortOrder;
            saved.UseByHours = group.UseByHours;
        }

        await SaveOrRefuseAsync(dbContext, storedName, cancellationToken);
        return group.Id;
    }

    public async Task RenameAsync(int id, string name, IReadOnlyCollection<SavedVersionCheck> checks, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var group = await dbContext.ComponentGroups.SingleOrDefaultAsync(g => g.Id == id, cancellationToken)
            ?? throw new BusinessRuleException(GoneText);
        if (checks.FirstOrDefault(c => c.RecordId == id) is { } check)
        {
            dbContext.Entry(group).Property(g => g.Version).OriginalValue = check.OpenedVersion;
        }

        var opened = group.Name;
        group.Name = name.Trim();
        ComponentGroupRules.EnsureValid(group);
        await SaveOrRefuseAsync(dbContext, opened, cancellationToken);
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

    private static async Task SaveOrRefuseAsync(TinapayanBMSDbContext dbContext, string name, CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(name, ex);
        }
    }
}
