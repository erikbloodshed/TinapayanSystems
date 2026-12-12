using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Infrastructure.Repositories;

public sealed class MaterialRequirementRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IMaterialRequirementRepository
{
    /// <summary>The Material Requirements' series: MRQ-YYYY-####.</summary>
    internal const string Series = "MRQ";

    public async Task<IReadOnlyList<MaterialRequirement>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var requirements = await dbContext.MaterialRequirements.AsNoTracking().Include(r => r.Lines)
            .OrderByDescending(r => r.ComputedAt).ThenByDescending(r => r.Id)
            .AsSplitQuery()
            .ToListAsync(cancellationToken);
        foreach (var requirement in requirements)
        {
            requirement.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        }

        return requirements;
    }

    public async Task<MaterialRequirement> CreateAsync(
        int savedPlanId, IReadOnlyList<RequirementDraft> drafts, string computedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var plan = await dbContext.SavedPlans.AsNoTracking().SingleOrDefaultAsync(p => p.Id == savedPlanId, cancellationToken)
            ?? throw new BusinessRuleException("That plan is no longer there. It may have been deleted on another PC.");
        MaterialRequirementRules.EnsureCanWorkOut(plan);
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), computedBy, StaffRoles.ProductionPlanner, "worked it out");
        if (drafts.Count == 0)
        {
            throw new BusinessRuleException($"{plan.ScheduleNumber} needs no raw ingredients: add its products first.");
        }

        if (await dbContext.MaterialRequirements.AsNoTracking()
                .FirstOrDefaultAsync(r => r.SavedPlanId == plan.Id && r.ScheduleRevision == plan.Revision, cancellationToken) is { } existing)
        {
            throw new BusinessRuleException($"{existing.Number} is {plan.ScheduleNumber}'s requirement for this revision already.");
        }

        var kits = await KitsAsync(dbContext, [.. drafts.Select(d => d.MaterialId)], cancellationToken);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var requirement = new MaterialRequirement
        {
            Number = await SavedPlanRepository.TakeNumberAsync(dbContext, Series, at.Year, cancellationToken),
            SavedPlanId = plan.Id, ScheduleNumber = plan.ScheduleNumber!, ScheduleRevision = plan.Revision, ProductionDay = plan.MakeOn!.Value,
            ComputedBy = computedBy.Trim(), ComputedAt = at,
            Lines = [.. drafts.Select((d, i) => new MaterialRequirementLine
            {
                SortOrder = i, RmsMaterialId = d.MaterialId, MaterialName = d.Name, RequiredGrams = d.Grams, Kits = kits.GetValueOrDefault(d.MaterialId, string.Empty),
            })],
        };
        dbContext.MaterialRequirements.Add(requirement);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return requirement;
    }

    public async Task<MaterialRequirement> RecordCountAsync(
        int id, uint version, StockStore store, IReadOnlyDictionary<int, decimal?> counts, string countedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var requirement = await dbContext.MaterialRequirements.Include(r => r.Lines).SingleOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new BusinessRuleException("That Material Requirement is no longer there.");
        dbContext.Entry(requirement).Property(r => r.Version).OriginalValue = version;
        MaterialRequirementRules.EnsureCounted(requirement, counts);
        StaffRules.EnsureSigns(
            await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), countedBy, StockRules.CustodianOf(store), "counted it", StockRules.CustodianName(store));

        var cards = await UsableBalancesAsync(dbContext, store, requirement.ProductionDay, [.. requirement.Lines.Select(l => l.RmsMaterialId)], cancellationToken);
        foreach (var line in requirement.Lines)
        {
            var card = cards.GetValueOrDefault(line.RmsMaterialId);
            if (store == StockStore.PreWeigh)
            {
                (line.PreWeighCounted, line.PreWeighCard) = (counts[line.Id], card);
            }
            else
            {
                (line.PrimaryCounted, line.PrimaryCard) = (counts[line.Id], card);
            }
        }

        if (store == StockStore.PreWeigh)
        {
            (requirement.PreWeighCountedBy, requirement.PreWeighCountedAt) = (countedBy.Trim(), at);
        }
        else
        {
            (requirement.PrimaryCountedBy, requirement.PrimaryCountedAt) = (countedBy.Trim(), at);
        }

        // The requirement's own row is written with every count, even when only its lines change (the same person counting
        // again), so a count over another PC's is always refused by its version.
        dbContext.Entry(requirement).Property(r => r.ComputedAt).IsModified = true;
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(requirement.Number, ex);
        }

        requirement.Lines.Sort((a, b) => a.SortOrder.CompareTo(b.SortOrder));
        return requirement;
    }

    /// <summary>
    /// The groups each material is weighed in, by their order: those its divided mixes' parts put it in, or the first group
    /// for a material no mix divides.
    /// </summary>
    private static async Task<IReadOnlyDictionary<int, string>> KitsAsync(TinapayanBMSDbContext dbContext, IReadOnlyList<int> materialIds, CancellationToken cancellationToken)
    {
        var groups = await dbContext.ComponentGroups.AsNoTracking().OrderBy(g => g.SortOrder).ToListAsync(cancellationToken);
        if (groups.Count == 0)
        {
            return new Dictionary<int, string>();
        }

        var parts = await dbContext.MixLineParts.AsNoTracking()
            .Where(p => materialIds.Contains(p.RmsIngredientId))
            .Select(p => new { p.RmsIngredientId, p.GroupId })
            .Distinct()
            .ToListAsync(cancellationToken);
        var byMaterial = parts.ToLookup(p => p.RmsIngredientId, p => p.GroupId);
        return materialIds.Distinct().ToDictionary(
            id => id,
            id => byMaterial[id].Any()
                ? string.Join(", ", groups.Where(g => byMaterial[id].Contains(g.Id)).Select(g => g.Name))
                : groups[0].Name);
    }

    /// <summary>Each material's balance in a store, of the lots in date on <paramref name="day"/>, every location of the store together.</summary>
    internal static async Task<IReadOnlyDictionary<int, decimal>> UsableBalancesAsync(
        TinapayanBMSDbContext dbContext, StockStore store, DateOnly day, IReadOnlyList<int> materialIds, CancellationToken cancellationToken)
    {
        var locationIds = await dbContext.StockLocations.AsNoTracking().Where(l => l.Store == store).Select(l => l.Id).ToListAsync(cancellationToken);
        var lots = await dbContext.StockMovements.AsNoTracking()
            .Where(m => locationIds.Contains(m.LocationId) && materialIds.Contains(m.RmsMaterialId) && m.Expiry >= day)
            .GroupBy(m => new { m.RmsMaterialId, m.LocationId, m.Lot, m.Expiry })
            .Select(g => new { g.Key.RmsMaterialId, Grams = g.Sum(m => m.Quantity) })
            .ToListAsync(cancellationToken);
        return lots.Where(l => l.Grams > 0m).GroupBy(l => l.RmsMaterialId).ToDictionary(g => g.Key, g => g.Sum(l => l.Grams));
    }
}
