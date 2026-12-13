using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.Presentation.BatchSheets;

/// <summary>A Batch Sheet on the list: its number, mix and batch, its day and schedule, and where it is.</summary>
public sealed record SheetRow(SheetWork Work, SheetStep Step)
{
    public int Id => Work.Sheet.Id;

    public string Number => Work.Sheet.Number;

    /// <summary>"Pandesal Dough · batch 2 of 5".</summary>
    public string MixText => $"{Work.Sheet.MixName} · {SheetText.BatchOf(Work.Sheet)}";

    /// <summary>"Mon 30 Nov": the production day.</summary>
    public string DayText => Work.Sheet.MakeOn?.ToString("ddd d MMM", CultureInfo.CurrentCulture) ?? string.Empty;

    public string StepText => SheetStepRules.Describe(Step);
}

/// <summary>How a Batch Sheet names what it weighs.</summary>
public static class SheetText
{
    /// <summary>"batch 2 of 5" for a mix's batch; "made ingredient" for a sheet of one.</summary>
    public static string BatchOf(BatchSheet sheet) =>
        sheet.IsMadeIngredient ? "made ingredient" : $"batch {sheet.BatchNumber} of {sheet.BatchCount}";
}

/// <summary>Which sheets the list shows.</summary>
public sealed record SheetShowOption(string Label, Func<SheetStep, bool> Shows);

/// <summary>An ingredient of a kit as the Storekeeper records it: the target, then what was actually weighed, from which lot.</summary>
public sealed class KitLineRow(PackLine line) : ObservableState
{
    public int Id => line.Id;

    public string Ingredient => line.IngredientName;

    /// <summary>The target grams, from the standard recipe.</summary>
    public decimal Target => line.Grams;

    private decimal? _actual = line.ActualGrams;

    public decimal? Actual
    {
        get => _actual;
        set => RaiseAndSetIfChanged(ref _actual, value);
    }

    private string _lot = line.Lot ?? string.Empty;

    public string Lot
    {
        get => _lot;
        set => RaiseAndSetIfChanged(ref _lot, value ?? string.Empty);
    }

    private DateOnly? _expiry = line.Expiry;

    public DateOnly? Expiry
    {
        get => _expiry;
        set => RaiseAndSetIfChanged(ref _expiry, value);
    }

    /// <summary>"+12 g" or "-3 g" off the target; blank until weighed.</summary>
    public string DifferenceText => Actual is { } actual && actual != Target
        ? (actual - Target).ToString("+#,0.#;-#,0.#", CultureInfo.CurrentCulture) + " g"
        : string.Empty;

    /// <summary>"±2%", its check-weigh tolerance in RMS; blank with none.</summary>
    public string ToleranceText => line.TolerancePercent is { } tolerance
        ? string.Create(CultureInfo.CurrentCulture, $"±{tolerance:0.##}%")
        : string.Empty;

    /// <summary>An actual weight typed that's outside the tolerance: QA can't pass the sheet while one is.</summary>
    public bool IsOutsideTolerance =>
        Actual is { } actual && line.TolerancePercent is { } tolerance && Math.Abs(actual - Target) > Target * tolerance / 100m;

    public WeighedLine ToWeighed() => new(Id, Actual, Lot, Expiry);
}

/// <summary>A kit of a Batch Sheet: a component group's pack of the batch, its lines, and the Storekeeper who weighed it.</summary>
public sealed class KitSection(Pack pack) : ObservableState
{
    public Pack Pack { get; } = pack;

    /// <summary>"Dry kit · #42 · 1,885 g".</summary>
    public string Title => string.Create(CultureInfo.CurrentCulture, $"{Pack.GroupName} kit · #{Pack.Id} · {Pack.TotalGrams:#,0.#} g");

    public IReadOnlyList<KitLineRow> Lines { get; } = [.. pack.Lines.OrderBy(l => l.SortOrder).Select(l => new KitLineRow(l))];

    private string? _weighedBy = pack.WeighedBy;

    /// <summary>The Storekeeper who weighed it, picked.</summary>
    public string? WeighedBy
    {
        get => _weighedBy;
        set => RaiseAndSetIfChanged(ref _weighedBy, value);
    }
}
