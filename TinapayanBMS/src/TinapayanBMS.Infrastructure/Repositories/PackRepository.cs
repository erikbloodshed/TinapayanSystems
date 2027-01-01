using Microsoft.EntityFrameworkCore;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <param name="clock">What a status change stamps its ClosedAt from: the system's clock, or a test's.</param>
public sealed class PackRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory, TimeProvider? clock = null) : IPackRepository
{
    public const string ChangedElsewhereText = "Another computer changed this pack since the list was read. The list shows it now: review it, then try again if it is still needed.";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;

    /// <summary>One SaveChanges, so the session, its packs and their lines go in one transaction, or none of them do.</summary>
    public async Task<int> RecordAsync(PrepSession session, CancellationToken cancellationToken)
    {
        if (session.Packs.Count == 0)
        {
            throw new BusinessRuleException("There is nothing to record: the worksheet has no packs.");
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        dbContext.PrepSessions.Add(session);
        await dbContext.SaveChangesAsync(cancellationToken);
        return session.Id;
    }

    public async Task<IReadOnlyList<Pack>> GetAsync(PackStatus? status, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await Ordered(dbContext.Packs.AsNoTracking().Where(p => status == null || p.Status == status)).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Pack>> GetShelfAsync(PackStatus? status, CancellationToken cancellationToken)
    {
        if (status is null)
        {
            return await GetAsync(null, cancellationToken);
        }

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var wanted = dbContext.Packs.Where(p => p.Status == PackStatus.OnHand || p.Status == status);
        return await Ordered(dbContext.Packs.AsNoTracking()
                .Where(p => wanted.Any(w => w.PrepSessionId == p.PrepSessionId && w.RmsSubAssemblyId == p.RmsSubAssemblyId && w.MixName == p.MixName)))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PackLine>> GetLinesAsync(int packId, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.PackLines.AsNoTracking().Where(l => l.PackId == packId).OrderBy(l => l.SortOrder).ToListAsync(cancellationToken);
    }

    /// <summary>By mix, then when weighed, then batch, then group.</summary>
    private static IQueryable<Pack> Ordered(IQueryable<Pack> packs) =>
        packs.Include(p => p.BatchSheet)
            .OrderBy(p => p.MixName)
            .ThenBy(p => p.PreparedAt)
            .ThenBy(p => p.BatchNumber)
            .ThenBy(p => p.Group == null ? int.MaxValue : p.Group.SortOrder)
            .ThenBy(p => p.GroupName);

    public async Task<uint> SetStatusAsync(int packId, uint version, PackStatus status, string? reason, CancellationToken cancellationToken)
    {
        var discardReason = status == PackStatus.Discarded ? PackRules.DiscardReason(reason) : null;

        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var pack = await dbContext.Packs.SingleOrDefaultAsync(p => p.Id == packId, cancellationToken)
            ?? throw new BusinessRuleException("That pack no longer exists. Refresh the list.");

        // The copy the user acted on is the one the update is checked against, not the one just read.
        dbContext.Entry(pack).Property(p => p.Version).OriginalValue = version;
        pack.Status = status;
        pack.ClosedAt = status == PackStatus.OnHand ? null : _clock.GetLocalNow().DateTime;
        pack.DiscardReason = discardReason;

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new BusinessRuleException(ChangedElsewhereText, ex);
        }

        return pack.Version;
    }
}
