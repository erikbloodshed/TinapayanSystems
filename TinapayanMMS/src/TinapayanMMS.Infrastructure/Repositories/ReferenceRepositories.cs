using Microsoft.EntityFrameworkCore;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Infrastructure.Services;

namespace TinapayanMMS.Infrastructure.Repositories;

/// <summary>A list Settings keeps, each write joining the use case's transaction.</summary>
public abstract class ListRepository<T>(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IListRepository<T>
    where T : class
{
    protected IDbContextFactory<TinapayanMMSDbContext> DbContextFactory => dbContextFactory;

    public virtual async Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await Query(dbContext.Set<T>().AsNoTracking()).ToListAsync(cancellationToken);
    }

    public async Task AddAsync(T item, CancellationToken cancellationToken) => await WriteAsync(db => db.Set<T>().Add(item), cancellationToken);

    public virtual async Task UpdateAsync(T item, CancellationToken cancellationToken) => await WriteAsync(db => db.Set<T>().Update(item), cancellationToken);

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        if (await dbContext.Set<T>().FindAsync([id], cancellationToken) is { } found)
        {
            dbContext.Set<T>().Remove(found);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    protected virtual IQueryable<T> Query(IQueryable<T> all) => all;

    /// <summary>
    /// Whether a row of a table with a foreign key to <typeparamref name="T"/> that keeps it from being deleted refers to
    /// <paramref name="id"/>, the tables found in the model so a table added later is checked too: not one whose rows go,
    /// or are cleared, with it.
    /// </summary>
    protected async Task<bool> IsReferencedAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var checks = dbContext.Model.FindEntityType(typeof(T))!.GetReferencingForeignKeys()
            .Where(key => key.DeleteBehavior is not (DeleteBehavior.Cascade or DeleteBehavior.SetNull))
            .Select(key => $"EXISTS (SELECT 1 FROM \"{key.DeclaringEntityType.GetTableName()}\" WHERE \"{key.Properties.Single().GetColumnName()}\" = @id)");
        var sql = $"SELECT ({string.Join(" OR ", checks)}) AS \"Value\"";
        return await dbContext.Database.SqlQueryRaw<bool>(sql, new Npgsql.NpgsqlParameter("id", id)).SingleAsync(cancellationToken);
    }

    protected async Task WriteAsync(Action<TinapayanMMSDbContext> write, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        write(dbContext);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}

public sealed class UnitOfMeasureRepository(IDbContextFactory<TinapayanMMSDbContext> factory) : ListRepository<UnitOfMeasure>(factory), IUnitOfMeasureRepository
{
    protected override IQueryable<UnitOfMeasure> Query(IQueryable<UnitOfMeasure> all) => all.OrderBy(u => u.Name);
}

public sealed class CategoryRepository(IDbContextFactory<TinapayanMMSDbContext> factory) : ListRepository<ItemCategory>(factory), ICategoryRepository
{
    protected override IQueryable<ItemCategory> Query(IQueryable<ItemCategory> all) => all.OrderBy(c => c.Name);
}

/// <summary>The departments, by name.</summary>
public sealed class DepartmentRepository(IDbContextFactory<TinapayanMMSDbContext> factory) : ListRepository<Department>(factory), IDepartmentRepository
{
    protected override IQueryable<Department> Query(IQueryable<Department> all) => all.OrderBy(d => d.Name);

    /// <summary>Whether a requisition, a release, a return or a movement names the department.</summary>
    public Task<bool> IsUsedAsync(int id, CancellationToken cancellationToken) => IsReferencedAsync(id, cancellationToken);
}

/// <summary>The taxing schemes, by name (docs/adr/0042).</summary>
public sealed class TaxingSchemeRepository(IDbContextFactory<TinapayanMMSDbContext> factory) : ListRepository<TaxingScheme>(factory), ITaxingSchemeRepository
{
    protected override IQueryable<TaxingScheme> Query(IQueryable<TaxingScheme> all) => all.OrderBy(t => t.Name);

    /// <summary>Whether a supplier or a purchase order names the scheme.</summary>
    public Task<bool> IsUsedAsync(int id, CancellationToken cancellationToken) => IsReferencedAsync(id, cancellationToken);
}

/// <summary>The locations with their sublocations; a location's write replaces its sublocations whole.</summary>
public sealed class LocationRepository(IDbContextFactory<TinapayanMMSDbContext> factory) : ListRepository<Location>(factory), ILocationRepository
{
    protected override IQueryable<Location> Query(IQueryable<Location> all) => all.Include(l => l.Sublocations).OrderBy(l => l.Name);

    /// <summary>
    /// Whether anything that keeps a location refers to it: not its sublocations, which go with it, nor a user's default
    /// location, which is cleared with it.
    /// </summary>
    public Task<bool> IsUsedAsync(int id, CancellationToken cancellationToken) => IsReferencedAsync(id, cancellationToken);

    public override async Task UpdateAsync(Location item, CancellationToken cancellationToken)
    {
        await using var dbContext = await DbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        await dbContext.Set<Sublocation>().Where(s => s.LocationId == item.Id).ExecuteDeleteAsync(cancellationToken);
        var sublocations = item.Sublocations;
        item.Sublocations = [];
        dbContext.Locations.Update(item);
        foreach (var sublocation in sublocations)
        {
            dbContext.Add(new Sublocation { LocationId = item.Id, Name = sublocation.Name });
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}

public sealed class StoresSettingsRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : IStoresSettingsRepository
{
    public async Task<StoresSettings> GetAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.StoresSettings.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? new StoresSettings();
    }

    public async Task SaveAsync(StoresSettings settings, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        settings.Id = StoresSettings.SingletonId;
        if (await dbContext.StoresSettings.AnyAsync(cancellationToken))
        {
            dbContext.StoresSettings.Update(settings);
        }
        else
        {
            dbContext.StoresSettings.Add(settings);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}

public sealed class SupplierRepository(IDbContextFactory<TinapayanMMSDbContext> dbContextFactory) : ISupplierRepository
{
    public async Task<IReadOnlyList<Supplier>> ListAsync(CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Suppliers.AsNoTracking().OrderBy(s => s.Name).ToListAsync(cancellationToken);
    }

    public async Task<Supplier?> FindAsync(int id, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        return await dbContext.Suppliers.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
    }

    public async Task<Supplier?> FindByNameAsync(string name, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var trimmed = name.Trim();
        return await dbContext.Suppliers.AsNoTracking().SingleOrDefaultAsync(s => s.Name == trimmed, cancellationToken);
    }

    public async Task<int> SaveAsync(Supplier supplier, CancellationToken cancellationToken)
    {
        await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await dbContext.Database.BeginOrJoinTransactionAsync(cancellationToken);
        supplier.UpdatedAt = dbContext.LocalNow();
        if (supplier.Id == 0)
        {
            dbContext.Suppliers.Add(supplier);
        }
        else
        {
            dbContext.Suppliers.Update(supplier);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return supplier.Id;
    }
}
