using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Infrastructure.Queries;

namespace TinapayanRMS.Infrastructure.Repositories;

public sealed class MonthlyCostRepository(IDbContextFactory<TinapayanRMSDbContext> dbContextFactory) : IMonthlyCostRepository
{
    public Task<IReadOnlyList<MonthlyCost>> GetAllAsync(CancellationToken cancellationToken) =>
        dbContextFactory.QueryAsync<MonthlyCost>($"SELECT {Columns.Of<MonthlyCost>("m")} FROM monthly_costs m ORDER BY m.month DESC", null, cancellationToken);

    public async Task AddAsync(MonthlyCost cost, CancellationToken cancellationToken)
    {
        MonthlyCostRules.EnsureValid(cost);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        dbContext.MonthlyCosts.Add(cost);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(MonthlyCost cost, CancellationToken cancellationToken)
    {
        MonthlyCostRules.EnsureValid(cost);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);

        var existing = await dbContext.MonthlyCosts.FirstOrDefaultAsync(c => c.Id == cost.Id, cancellationToken)
            ?? throw new BusinessRuleException($"The costs of {MonthlyCostRules.NameOf(cost.Month)} were deleted. Nothing was saved.");

        existing.Month = cost.Month;
        existing.IsIncluded = cost.IsIncluded;
        existing.IngredientsUsed = cost.IngredientsUsed;
        existing.LaborCost = cost.LaborCost;
        existing.OverheadCost = cost.OverheadCost;
        existing.AdministrativeCost = cost.AdministrativeCost;

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task SetAsideAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken)
    {
        // A thousand years back, where no month is: the months stay apart, and each still a month's first day.
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.MonthlyCosts.Where(c => ids.Contains(c.Id))
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.Month, c => c.Month.AddYears(-1000)), cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.MonthlyCosts.Where(c => c.Id == id).ExecuteDeleteAsync(cancellationToken);
    }
}
