using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' Monthly Costs page: what each month cost the business, as a table typed straight into (LookupTableState), and
/// the labor, overhead and administrative percentages the included months come to (<see cref="Measured"/>), beside Costing
/// Defaults'. They follow what's typed, saved or not. Nothing takes them up: no product is priced with them.
/// </summary>
public sealed class MonthlyCostsState(ILookupTableEditor<MonthlyCost> editor, ICostingDefaultsEditor costingDefaults, TimeProvider clock, ILogger logger)
    : LookupTableState<MonthlyCostRow, MonthlyCost>(editor, logger)
{
    /// <summary>How many months the Month picker offers, this one and those before it.</summary>
    private const int MonthsOffered = 36;

    private CostingDefaults? _defaults;
    /// <summary>
    /// Costing Defaults as last read: the percentages the measured ones are shown beside, and the cost buffer and wastage
    /// they're worked out with; null until the first load.
    /// </summary>
    public CostingDefaults? Defaults
    {
        get => _defaults;
        private set => RaiseAndSetIfChanged(ref _defaults, value);
    }

    private IReadOnlyList<DateOnly?> _monthChoices = [];
    /// <summary>What the Month picker offers, the latest first: this month and the ones before it, and any older one stored.</summary>
    public IReadOnlyList<DateOnly?> MonthChoices
    {
        get => _monthChoices;
        private set => RaiseAndSetIfChanged(ref _monthChoices, value);
    }

    /// <summary>The included months whose costs are all typed: what <see cref="Measured"/> is worked out from.</summary>
    public IReadOnlyList<MonthlyCost> MeasuredMonths =>
        [.. Rows.Where(row => row is { IsIncluded: true, Month: not null }).Select(row => row.ToItem()).Where(MonthlyCostRules.IsComplete)];

    /// <summary>The percentages the included months come to, as typed; null with none to measure.</summary>
    public OperatingCostPercents? Measured => Measure(MeasuredMonths);

    protected override string SavedText => "Monthly costs saved.";

    /// <summary>The percentages <paramref name="row"/>'s month comes to by itself, included or not; null while an amount is missing.</summary>
    public OperatingCostPercents? PercentsOf(MonthlyCostRow row) =>
        row.ToItem() is var cost && MonthlyCostRules.IsComplete(cost) ? Measure([cost]) : null;

    protected override MonthlyCostRow CreateRow() => new();

    protected override async Task LoadMoreAsync()
    {
        Defaults = await costingDefaults.GetAsync(CancellationToken.None);

        var thisMonth = MonthlyCostRules.MonthOf(DateOnly.FromDateTime(clock.GetLocalNow().DateTime));
        var offered = Enumerable.Range(0, MonthsOffered).Select(back => thisMonth.AddMonths(-back));
        var stored = (await Editor.GetAllAsync(CancellationToken.None)).Select(cost => cost.Month);
        MonthChoices = [.. offered.Union(stored).OrderDescending().Select(month => (DateOnly?)month)];
    }

    /// <summary>The latest month first.</summary>
    protected override IEnumerable<MonthlyCostRow> InOrder(IEnumerable<MonthlyCostRow> rows) => rows.OrderByDescending(row => row.Month);

    protected override string DeleteQuestion(IReadOnlyList<string> names) => $"Delete the costs of {Listed(names)}? This cannot be undone.";

    private OperatingCostPercents? Measure(IReadOnlyList<MonthlyCost> months) =>
        Defaults is { } defaults ? MonthlyCostRules.Measure(months, defaults.CostBufferPercent, defaults.WastagePercent) : null;
}
