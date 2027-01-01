using Microsoft.EntityFrameworkCore;
using Npgsql;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Infrastructure.Repositories;

/// <summary>
/// The saved batches. A save over a version saved since is refused by PostgreSQL itself, as a standing order's is; a name
/// taken, or a product another saved batch of the mix holds, by the unique indexes, so two PCs can't both get one in.
/// </summary>
public sealed class SavedBatchRepository(IDbContextFactory<TinapayanBMSDbContext> dbContextFactory) : ISavedBatchRepository
{
    private const string GoneText = "That batch no longer exists. It may have been deleted on another computer.";

    public async Task<IReadOnlyList<SavedBatch>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.SavedBatches.AsNoTracking()
            .Include(b => b.Members.OrderBy(m => m.ProductName))
            .OrderBy(b => b.Name)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> SaveAsync(SavedBatch batch, CancellationToken cancellationToken)
    {
        SavedBatchRules.EnsureValid(batch);
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        SavedBatch saved;
        var storedName = batch.Name.Trim();
        if (batch.Id == 0)
        {
            saved = new SavedBatch { RmsSubAssemblyId = batch.RmsSubAssemblyId };
            dbContext.SavedBatches.Add(saved);
        }
        else
        {
            saved = await dbContext.SavedBatches.Include(b => b.Members).SingleOrDefaultAsync(b => b.Id == batch.Id, cancellationToken)
                ?? throw new BusinessRuleException(GoneText);
            dbContext.Entry(saved).Property(b => b.Version).OriginalValue = batch.Version;
            storedName = saved.Name;
            dbContext.SavedBatchMembers.RemoveRange(saved.Members);
            saved.Members.Clear();
        }

        saved.Name = batch.Name.Trim();
        saved.MixName = batch.MixName.Trim();
        saved.Multiplier = batch.Multiplier;
        // Written whether or not it changed, so its xmin moves on and a Save opened before this one is refused.
        dbContext.Entry(saved).Property(b => b.Name).IsModified = true;
        foreach (var member in batch.Members)
        {
            saved.Members.Add(new SavedBatchMember { RmsSubAssemblyId = saved.RmsSubAssemblyId, RmsProductId = member.RmsProductId, ProductName = member.ProductName });
        }

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw SavedVersionRules.SavedSince(storedName, ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } unique)
        {
            throw unique.ConstraintName == "ix_saved_batches_name"
                ? new BusinessRuleException($"There is a batch called {saved.Name} already.", ex)
                : new BusinessRuleException($"A selected product is in another saved batch of {saved.MixName} already. Read the batches again to see which.", ex);
        }

        return saved.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await dbContext.SavedBatches.Where(b => b.Id == id).ExecuteDeleteAsync(cancellationToken);
    }
}
