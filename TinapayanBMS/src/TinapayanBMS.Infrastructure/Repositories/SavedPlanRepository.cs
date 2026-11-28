using Microsoft.EntityFrameworkCore;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Repositories;

public sealed class SavedPlanRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : ISavedPlanRepository
{
    public const string GoneText = "That plan is no longer there. It may have been deleted on another PC.";

    public async Task<IReadOnlyList<SavedPlan>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.SavedPlans.AsNoTracking()
            .Include(p => p.Lines.OrderBy(l => l.SortOrder))
            .OrderByDescending(p => p.SavedAt)
            .ThenByDescending(p => p.Id)
            .ToListAsync(cancellationToken);
    }

    /// <summary>One SaveChanges, so the plan and its lines are saved together. Its lines are replaced, in the order given.</summary>
    public async Task<SavedPlan> SaveAsync(SavedPlan plan, CancellationToken cancellationToken)
    {
        SavedPlanRules.EnsureValid(plan.Name, plan.Lines);
        List<SavedPlanLine> lines =
        [
            .. plan.Lines.Select((l, i) => new SavedPlanLine
            {
                SortOrder = i,
                ProductId = l.ProductId,
                ProductName = l.ProductName.Length <= Pack.NameMaxLength ? l.ProductName : l.ProductName[..Pack.NameMaxLength],
                Units = l.Units,
                MadeUnits = l.MadeUnits,
                LeftoverUnits = l.LeftoverUnits,
            }),
        ];

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        SavedPlan saved;
        // A refusal names the plan as it's saved now, as a record view's does: another PC may have renamed it.
        var storedName = plan.Name.Trim();
        if (plan.Id == 0)
        {
            saved = new SavedPlan();
            dbContext.SavedPlans.Add(saved);
        }
        else
        {
            saved = await dbContext.SavedPlans.Include(p => p.Lines).SingleOrDefaultAsync(p => p.Id == plan.Id, cancellationToken)
                ?? throw new BusinessRuleException(GoneText);

            // The copy the user opened is the one the save is checked against, and the plan's row is always written (its
            // SavedAt at least), so the check happens even when only its lines changed.
            dbContext.Entry(saved).Property(p => p.Version).OriginalValue = plan.Version;
            storedName = saved.Name;
            dbContext.Entry(saved).Property(p => p.SavedAt).IsModified = true;
            dbContext.SavedPlanLines.RemoveRange(saved.Lines);
            saved.Lines.Clear();
        }

        saved.Name = plan.Name.Trim();
        saved.SavedAt = plan.SavedAt;
        saved.MakeOn = plan.MakeOn;
        saved.HalfBatches = plan.HalfBatches;
        saved.Lines.AddRange(lines);

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(storedName, ex);
        }

        return saved;
    }

    public async Task DeleteAsync(int id, uint version, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var saved = await dbContext.SavedPlans.SingleOrDefaultAsync(p => p.Id == id, cancellationToken);
        if (saved is null)
        {
            return;
        }

        dbContext.Entry(saved).Property(p => p.Version).OriginalValue = version;
        dbContext.SavedPlans.Remove(saved);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(saved.Name, ex);
        }
    }
}
