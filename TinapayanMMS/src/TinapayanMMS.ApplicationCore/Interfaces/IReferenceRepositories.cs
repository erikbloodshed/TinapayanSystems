using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>A list Settings keeps (units, categories, locations): read whole, and each row added, changed or deleted.</summary>
public interface IListRepository<T>
    where T : class
{
    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken cancellationToken);

    Task AddAsync(T item, CancellationToken cancellationToken);

    Task UpdateAsync(T item, CancellationToken cancellationToken);

    /// <summary>Deletes the row; one something refers to is refused by its foreign key (Failure: in use).</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

public interface IUnitOfMeasureRepository : IListRepository<UnitOfMeasure>;

public interface ICategoryRepository : IListRepository<ItemCategory>;

/// <summary>The locations, each with its sublocations (written whole with it).</summary>
public interface ILocationRepository : IListRepository<Location>;

/// <summary>Settings → Stores: one row, its defaults when there's none.</summary>
public interface IStoresSettingsRepository
{
    Task<StoresSettings> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(StoresSettings settings, CancellationToken cancellationToken);
}

public interface ISupplierRepository
{
    /// <summary>Every supplier, active or not, by name.</summary>
    Task<IReadOnlyList<Supplier>> ListAsync(CancellationToken cancellationToken);

    Task<Supplier?> FindAsync(int id, CancellationToken cancellationToken);

    Task<Supplier?> FindByNameAsync(string name, CancellationToken cancellationToken);

    /// <summary>Adds the supplier, or writes over the saved one with its id; its id.</summary>
    Task<int> SaveAsync(Supplier supplier, CancellationToken cancellationToken);
}
