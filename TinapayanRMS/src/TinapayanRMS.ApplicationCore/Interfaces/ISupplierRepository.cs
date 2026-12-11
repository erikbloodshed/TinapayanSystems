using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Interfaces;

/// <summary>The suppliers purchased raw materials are bought from (<see cref="Supplier"/>), Settings → Suppliers' list.</summary>
public interface ISupplierRepository
{
    /// <summary>Every supplier, by name.</summary>
    Task<IReadOnlyList<Supplier>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>Adds <paramref name="supplier"/>, filling in its id.</summary>
    Task AddAsync(Supplier supplier, CancellationToken cancellationToken);

    Task UpdateAsync(Supplier supplier, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes the supplier, unless a brand price, a price history entry or a material's Basis still names it, which is
    /// refused naming what does: renaming it, or picking another there first, is the way out.
    /// </summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}
