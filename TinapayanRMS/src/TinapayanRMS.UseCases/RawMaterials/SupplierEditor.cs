using FluentValidation;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Settings;

namespace TinapayanRMS.UseCases.RawMaterials;

/// <summary>
/// Settings' Suppliers table (<see cref="ILookupTableEditor{TItem}"/>), whose Save writes every changed row at once, and a
/// supplier typed into a price's Supplier cell on Raw Materials, added at once (<see cref="AddAsync"/>). A supplier a
/// price, a price history entry or a Basis names can't be deleted. A refusal is a <see cref="BusinessRuleException"/>, in
/// words for the shop's staff.
/// </summary>
public interface ISupplierEditor : ILookupTableEditor<Supplier>
{
    /// <summary>Adds a supplier named <paramref name="name"/>, refused when one has the name in any case; the supplier as saved, with its id.</summary>
    Task<Supplier> AddAsync(string name, CancellationToken cancellationToken);
}

/// <inheritdoc cref="ISupplierEditor"/>
public sealed class SupplierEditor(ISupplierRepository supplierRepository, IValidator<Supplier> validator, IUnitOfWork unitOfWork)
    : LookupTableEditor<Supplier>(unitOfWork, "supplier"), ISupplierEditor
{
    public override Task<IReadOnlyList<Supplier>> GetAllAsync(CancellationToken cancellationToken) => supplierRepository.GetAllAsync(cancellationToken);

    public async Task<Supplier> AddAsync(string name, CancellationToken cancellationToken)
    {
        var added = new Supplier { Name = name.Trim() };
        Ensure(added);
        await EnsureNameFreeAsync(added.Name, 0, cancellationToken);

        // AddAsync fills in the saved id.
        await supplierRepository.AddAsync(added, cancellationToken);
        return added;
    }

    protected override int IdOf(Supplier item) => item.Id;

    protected override string NameOf(Supplier item) => item.Name;

    protected override void Ensure(Supplier item)
    {
        var validation = validator.Validate(item);
        if (!validation.IsValid)
        {
            throw new BusinessRuleException(validation.ToString(" "));
        }
    }

    protected override Task AddOneAsync(Supplier item, CancellationToken cancellationToken) => supplierRepository.AddAsync(item, cancellationToken);

    protected override Task UpdateOneAsync(Supplier item, CancellationToken cancellationToken) => supplierRepository.UpdateAsync(item, cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => supplierRepository.DeleteAsync(id, cancellationToken);
}
