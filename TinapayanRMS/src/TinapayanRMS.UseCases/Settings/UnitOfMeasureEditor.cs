using FluentValidation;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.UseCases.Settings;

/// <summary>
/// Settings' Units of Measure table: each unit's name and abbreviation, through <see cref="ILookupTableEditor{TItem}"/>.
/// No two units share a name or an abbreviation, in any case; a name is saved in lowercase. The database refuses to
/// delete a unit anything is priced or used in.
/// </summary>
public sealed class UnitOfMeasureEditor(IUnitOfMeasureRepository repository, IValidator<UnitOfMeasure> validator, IUnitOfWork unitOfWork)
    : LookupTableEditor<UnitOfMeasure>(unitOfWork, "unit")
{
    public override Task<IReadOnlyList<UnitOfMeasure>> GetAllAsync(CancellationToken cancellationToken) => repository.GetAllAsync(cancellationToken);

    protected override int IdOf(UnitOfMeasure item) => item.Id;

    protected override string NameOf(UnitOfMeasure item) => item.Name;

    protected override void Ensure(UnitOfMeasure item)
    {
        var validation = validator.Validate(item);
        if (!validation.IsValid)
        {
            throw new BusinessRuleException(validation.ToString(" "));
        }
    }

    protected override void EnsureApart(LookupTableChanges<UnitOfMeasure> changes, IReadOnlyList<UnitOfMeasure> stored)
    {
        base.EnsureApart(changes, stored);
        EnsureApart(changes, stored, u => u.Abbreviation, "abbreviated", "an abbreviation");
    }

    protected override Task AddOneAsync(UnitOfMeasure item, CancellationToken cancellationToken) => repository.AddAsync(item, cancellationToken);

    protected override Task UpdateOneAsync(UnitOfMeasure item, CancellationToken cancellationToken) => repository.UpdateAsync(item, cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => repository.DeleteAsync(id, cancellationToken);
}
