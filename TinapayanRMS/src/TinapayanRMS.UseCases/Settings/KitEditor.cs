using FluentValidation;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.UseCases.Settings;

/// <summary>
/// Settings' Kits table (<see cref="ILookupTableEditor{TItem}"/>): the kits a batch's lines are weighed out into, in their
/// order, whose Save writes every changed row and the order at once. A kit something still goes in can't be deleted. A
/// refusal is a <see cref="BusinessRuleException"/>, in words for the shop's staff.
/// </summary>
public interface IKitEditor : ILookupTableEditor<Kit>;

/// <inheritdoc cref="IKitEditor"/>
public sealed class KitEditor(IKitRepository kitRepository, IValidator<Kit> validator, IUnitOfWork unitOfWork)
    : LookupTableEditor<Kit>(unitOfWork, "kit"), IKitEditor
{
    public override Task<IReadOnlyList<Kit>> GetAllAsync(CancellationToken cancellationToken) => kitRepository.GetAllAsync(cancellationToken);

    protected override int IdOf(Kit item) => item.Id;

    protected override string NameOf(Kit item) => item.Name;

    protected override void Ensure(Kit item)
    {
        var validation = validator.Validate(item);
        if (!validation.IsValid)
        {
            throw new BusinessRuleException(validation.ToString(" "));
        }
    }

    protected override Task AddOneAsync(Kit item, CancellationToken cancellationToken) => kitRepository.AddAsync(item, cancellationToken);

    protected override Task UpdateOneAsync(Kit item, CancellationToken cancellationToken) => kitRepository.UpdateAsync(item, cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => kitRepository.DeleteAsync(id, cancellationToken);

    protected override Task ReorderAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken) => kitRepository.ReorderAsync(ids, cancellationToken);
}
