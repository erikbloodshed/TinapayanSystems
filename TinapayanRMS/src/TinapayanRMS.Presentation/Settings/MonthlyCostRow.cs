using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// A row of Settings' Monthly Costs table: a month, whether it counts, and its amounts, each blank (null) while it isn't
/// known. Its name, which a question before a deletion gives, is the month's.
/// </summary>
public sealed class MonthlyCostRow : LookupTableRow<MonthlyCost>
{
    private DateOnly? _month;
    /// <summary>The month, as its first day; null until one is picked.</summary>
    public DateOnly? Month
    {
        get => _month;
        set
        {
            RaiseAndSetIfChanged(ref _month, value);
            Name = value is { } month ? MonthlyCostRules.NameOf(month) : string.Empty;
        }
    }

    private bool _isIncluded = true;
    /// <summary>Whether the month counts towards the measured percentages.</summary>
    public bool IsIncluded
    {
        get => _isIncluded;
        set => RaiseAndSetIfChanged(ref _isIncluded, value);
    }

    private decimal? _ingredientsUsed;
    public decimal? IngredientsUsed
    {
        get => _ingredientsUsed;
        set => RaiseAndSetIfChanged(ref _ingredientsUsed, value);
    }

    private decimal? _laborCost;
    public decimal? LaborCost
    {
        get => _laborCost;
        set => RaiseAndSetIfChanged(ref _laborCost, value);
    }

    private decimal? _overheadCost;
    public decimal? OverheadCost
    {
        get => _overheadCost;
        set => RaiseAndSetIfChanged(ref _overheadCost, value);
    }

    private decimal? _administrativeCost;
    public decimal? AdministrativeCost
    {
        get => _administrativeCost;
        set => RaiseAndSetIfChanged(ref _administrativeCost, value);
    }

    public override bool IsBlank =>
        Month is null && IngredientsUsed is null && LaborCost is null && OverheadCost is null && AdministrativeCost is null;

    /// <summary>The row as its item: one with no month yet has none, which a Save refuses.</summary>
    public override MonthlyCost ToItem() => new()
    {
        Id = Id,
        Month = Month ?? default,
        IsIncluded = IsIncluded,
        IngredientsUsed = IngredientsUsed,
        LaborCost = LaborCost,
        OverheadCost = OverheadCost,
        AdministrativeCost = AdministrativeCost,
    };

    protected override int IdOf(MonthlyCost item) => item.Id;

    protected override void Show(MonthlyCost stored)
    {
        Month = stored.Month;
        IsIncluded = stored.IsIncluded;
        IngredientsUsed = stored.IngredientsUsed;
        LaborCost = stored.LaborCost;
        OverheadCost = stored.OverheadCost;
        AdministrativeCost = stored.AdministrativeCost;
    }

    protected override bool DiffersFrom(MonthlyCost stored) =>
        Month != stored.Month || IsIncluded != stored.IsIncluded || IngredientsUsed != stored.IngredientsUsed
        || LaborCost != stored.LaborCost || OverheadCost != stored.OverheadCost || AdministrativeCost != stored.AdministrativeCost;
}
