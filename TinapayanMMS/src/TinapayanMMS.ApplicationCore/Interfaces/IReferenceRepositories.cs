using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>A list Settings keeps (units, categories, locations, departments): read whole, and each row added, changed or deleted.</summary>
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

/// <summary>The departments that ask for stock (docs/adr/0026).</summary>
public interface IDepartmentRepository : IListRepository<Department>
{
    /// <summary>Whether a requisition, a release, a return or a movement names the department.</summary>
    Task<bool> IsUsedAsync(int id, CancellationToken cancellationToken);
}

/// <summary>The taxing schemes a purchase order is taxed at (docs/adr/0042).</summary>
public interface ITaxingSchemeRepository : IListRepository<TaxingScheme>
{
    /// <summary>Whether a supplier or a purchase order names the scheme.</summary>
    Task<bool> IsUsedAsync(int id, CancellationToken cancellationToken);
}

/// <summary>The locations, each with its sublocations (written whole with it).</summary>
public interface ILocationRepository : IListRepository<Location>
{
    /// <summary>
    /// Whether anything that keeps it refers to the location: an item, a form's line, stock or its history. Its
    /// sublocations and a user's default location don't: they go, or are cleared, with it.
    /// </summary>
    Task<bool> IsUsedAsync(int id, CancellationToken cancellationToken);
}

/// <summary>Settings → Stock and Purchasing: one row, its defaults when there's none.</summary>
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
