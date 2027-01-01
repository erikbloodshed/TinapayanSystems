using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <summary>The Daily Check Log.</summary>
public sealed class DailyCheckRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : IDailyCheckRepository
{
    /// <summary>Every role: anyone on the staff may take a reading.</summary>
    private const StaffRoles AnyRole = (StaffRoles)int.MaxValue;

    public async Task<DailyCheckDay> GetDayAsync(DateOnly day, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var checks = await dbContext.DailyChecks.AsNoTracking().Where(c => c.Day == day).OrderBy(c => c.At).ThenBy(c => c.Id).ToListAsync(cancellationToken);
        var review = await dbContext.DailyCheckReviews.AsNoTracking().SingleOrDefaultAsync(r => r.Day == day, cancellationToken);
        return new DailyCheckDay(day, checks, review);
    }

    public async Task AddAsync(DailyCheck check, CancellationToken cancellationToken)
    {
        DailyCheckRules.EnsureValid(check);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        DailyCheckRules.EnsureOpen(await dbContext.DailyCheckReviews.AsNoTracking().SingleOrDefaultAsync(r => r.Day == check.Day, cancellationToken));
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), check.CheckedBy, AnyRole, "checked it", "member of staff");
        check.CheckedBy = check.CheckedBy.Trim();
        dbContext.DailyChecks.Add(check);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var check = await dbContext.DailyChecks.SingleOrDefaultAsync(c => c.Id == id, cancellationToken);
        if (check is null)
        {
            return;
        }

        DailyCheckRules.EnsureOpen(await dbContext.DailyCheckReviews.AsNoTracking().SingleOrDefaultAsync(r => r.Day == check.Day, cancellationToken));
        dbContext.DailyChecks.Remove(check);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task ReviewAsync(DateOnly day, string reviewedBy, DateTime at, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        DailyCheckRules.EnsureOpen(await dbContext.DailyCheckReviews.AsNoTracking().SingleOrDefaultAsync(r => r.Day == day, cancellationToken));
        StaffRules.EnsureSigns(await dbContext.Staff.AsNoTracking().ToListAsync(cancellationToken), reviewedBy, StaffRoles.QualityAssurance, "reviews the day");
        if (!await dbContext.DailyChecks.AnyAsync(c => c.Day == day, cancellationToken))
        {
            throw new BusinessRuleException("There are no checks that day to review.");
        }

        dbContext.DailyCheckReviews.Add(new DailyCheckReview { Day = day, ReviewedBy = reviewedBy.Trim(), ReviewedAt = at });
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex)
        {
            throw new BusinessRuleException("The day was reviewed on another computer just now.", ex);
        }
    }
}
