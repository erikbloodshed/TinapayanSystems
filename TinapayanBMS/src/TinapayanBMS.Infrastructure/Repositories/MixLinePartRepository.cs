using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Infrastructure.Configurations;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <summary>
/// The mixes' divisions: their parts, and for each mix whose division was saved, its row (DividedMix), whose xmin is the
/// version a Mixes form opens. A Save writes the row with the version it opened as the row's original, so PostgreSQL
/// refuses it over a newer one; a first Save adds the row, refused if another got there first.
/// </summary>
public sealed class MixLinePartRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IMixLinePartRepository
{
    private const string GroupGoneText = "That group no longer exists. It may have been deleted on another computer.";

    public async Task<IReadOnlyList<MixLinePart>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.MixLineParts.AsNoTracking().OrderBy(p => p.Id).ToListAsync(cancellationToken);
    }

    // One snapshot (RepeatableRead), so a group deleted or a mix divided between the two reads doesn't leave parts in a
    // group the worksheet wasn't given.
    public async Task<DivisionData> GetDivisionAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, cancellationToken);
        var groups = await dbContext.ComponentGroups.AsNoTracking().OrderBy(g => g.SortOrder).ThenBy(g => g.Name).ToListAsync(cancellationToken);
        var parts = await dbContext.MixLineParts.AsNoTracking().OrderBy(p => p.Id).ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new DivisionData(groups, parts);
    }

    public async Task<SavedMixDivision> GetMixAsync(int subAssemblyId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        // The version before the parts: a Save landing between the two then pairs the parts it wrote with the version
        // before it, so the form's own Save is refused, rather than older parts with the newer version, which would let the
        // form write over a division it never showed.
        var version = await dbContext.DividedMixes.Where(m => m.RmsSubAssemblyId == subAssemblyId)
            .Select(m => (uint?)m.Version)
            .SingleOrDefaultAsync(cancellationToken);
        var parts = await dbContext.MixLineParts.AsNoTracking()
            .Where(p => p.RmsSubAssemblyId == subAssemblyId)
            .OrderBy(p => p.Id)
            .ToListAsync(cancellationToken);
        return new SavedMixDivision(parts, version);
    }

    public async Task<IReadOnlyDictionary<int, uint>> GetVersionsAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.DividedMixes.AsNoTracking().ToDictionaryAsync(m => m.RmsSubAssemblyId, m => m.Version, cancellationToken);
    }

    public async Task SaveMixAsync(
        int subAssemblyId, string mixName, IReadOnlyList<LineDivision> lines, uint? openedVersion, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var groupIds = lines.SelectMany(l => l.Parts).Select(p => p.GroupId).Distinct().ToList();
        if (await dbContext.ComponentGroups.CountAsync(g => groupIds.Contains(g.Id), cancellationToken) != groupIds.Count)
        {
            throw new BusinessRuleException(GroupGoneText);
        }

        var name = mixName.Trim();
        var stored = await dbContext.DividedMixes.SingleOrDefaultAsync(m => m.RmsSubAssemblyId == subAssemblyId, cancellationToken);
        if (openedVersion is not { } opened)
        {
            // The form opened a mix with no division saved: one saved since is there now, and refuses this one.
            if (stored is not null)
            {
                throw new SavedSinceException(SavedVersionRules.SavedSinceText(name));
            }

            dbContext.DividedMixes.Add(new DividedMix { RmsSubAssemblyId = subAssemblyId, CachedName = Shortened(name) });
        }
        else
        {
            // The row the form opened, written whether or not its name changed, so its xmin moves on and the next Save
            // opened before this one is refused.
            stored ??= dbContext.DividedMixes.Attach(new DividedMix { RmsSubAssemblyId = subAssemblyId }).Entity;
            dbContext.Entry(stored).Property(m => m.Version).OriginalValue = opened;
            stored.CachedName = Shortened(name);
            dbContext.Entry(stored).Property(m => m.CachedName).IsModified = true;
        }

        // The lines' old parts go and their new ones come in the same SaveChanges as the row, so the mix is never half
        // divided, and a refused Save changes nothing.
        var ingredientIds = lines.Select(l => l.IngredientId).ToList();
        dbContext.MixLineParts.RemoveRange(await dbContext.MixLineParts
            .Where(p => p.RmsSubAssemblyId == subAssemblyId && ingredientIds.Contains(p.RmsIngredientId))
            .ToListAsync(cancellationToken));
        dbContext.MixLineParts.AddRange(lines.SelectMany(line => line.Parts.Select(p => new MixLinePart
        {
            RmsSubAssemblyId = subAssemblyId,
            RmsIngredientId = line.IngredientId,
            GroupId = p.GroupId,
            Grams = p.Grams,
            CachedName = Shortened($"{name}: {line.Ingredient.Trim()}"),
        })));

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(name, ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "pk_divided_mixes" })
        {
            // Two first Saves of the same mix at once: the other added the row first.
            throw SavedVersionRules.SavedSince(name, ex);
        }
    }

    private static string Shortened(string name) =>
        name.Length <= MixLinePartConfiguration.CachedNameMaxLength ? name : name[..MixLinePartConfiguration.CachedNameMaxLength];
}
