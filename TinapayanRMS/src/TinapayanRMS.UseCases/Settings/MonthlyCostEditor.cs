using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.UseCases.Settings;

/// <summary>
/// What Settings' Monthly Costs table does (<see cref="ILookupTableEditor{TItem}"/>): a row a month, no month twice. A
/// refusal is a <see cref="BusinessRuleException"/>, in words for the business's staff.
/// </summary>
public sealed class MonthlyCostEditor(IMonthlyCostRepository repository, IUnitOfWork unitOfWork) : LookupTableEditor<MonthlyCost>(unitOfWork, "month")
{
    public override Task<IReadOnlyList<MonthlyCost>> GetAllAsync(CancellationToken cancellationToken) => repository.GetAllAsync(cancellationToken);

    protected override int IdOf(MonthlyCost item) => item.Id;

    protected override string NameOf(MonthlyCost item) => MonthlyCostRules.NameOf(item.Month);

    protected override void Ensure(MonthlyCost item) => MonthlyCostRules.EnsureValid(item);

    /// <summary>Two rows of one month, said as that: "There are two rows for Nov 2026."</summary>
    protected override void EnsureApart(LookupTableChanges<MonthlyCost> changes, IReadOnlyList<MonthlyCost> stored)
    {
        var touched = changes.Updated.Select(IdOf).Concat(changes.Deleted).ToHashSet();
        var months = stored.Where(item => !touched.Contains(item.Id)).Select(item => item.Month).ToHashSet();
        foreach (var item in changes.Updated.Concat(changes.Added))
        {
            if (!months.Add(item.Month))
            {
                throw new BusinessRuleException($"There are two rows for {NameOf(item)}. Remove one.");
            }
        }
    }

    protected override Task AddOneAsync(MonthlyCost item, CancellationToken cancellationToken) => repository.AddAsync(item, cancellationToken);

    /// <summary>Off their months first, so months swapped, or each typed one late and moved back, don't meet on the way.</summary>
    protected override Task BeforeUpdatesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken) =>
        ids.Count > 1 ? repository.SetAsideAsync(ids, cancellationToken) : Task.CompletedTask;

    protected override Task UpdateOneAsync(MonthlyCost item, CancellationToken cancellationToken) => repository.UpdateAsync(item, cancellationToken);

    protected override Task DeleteOneAsync(int id, CancellationToken cancellationToken) => repository.DeleteAsync(id, cancellationToken);
}
