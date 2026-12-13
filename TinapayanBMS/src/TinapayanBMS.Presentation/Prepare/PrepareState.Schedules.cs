using System.Globalization;
using System.Reactive.Subjects;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Enums;
using TinapayanBMS.Presentation.BatchSheets;
using TinapayanBMS.Presentation.Shared;

namespace TinapayanBMS.Presentation.Prepare;

/// <summary>An approved Production Schedule with Batch Sheets standing, as Prepare offers it.</summary>
public sealed record ScheduleOption(int PlanId, string ScheduleNumber, DateOnly? MakeOn, IReadOnlyList<SheetToWeigh> Sheets)
{
    /// <summary>"PS-2026-0001 · Mon 30 Nov · 11 Batch Sheets, 3 weighed".</summary>
    public string Label =>
        ScheduleNumber
        + (MakeOn is { } day ? " · " + day.ToString("ddd d MMM", CultureInfo.CurrentCulture) : string.Empty)
        + $" · {Sheets.Count} Batch {(Sheets.Count == 1 ? "Sheet" : "Sheets")}"
        + (Sheets.Count(s => s.IsWeighed) is > 0 and var weighed ? $", {weighed} weighed" : string.Empty);
}

/// <summary>A kit of a Batch Sheet: a component group, and what one batch weighs into it.</summary>
/// <param name="Lines">Each ingredient, its target grams and its check-weigh tolerance in RMS (a percentage either way; null for none).</param>
public sealed record BatchSheetKit(string Group, IReadOnlyList<(string Ingredient, decimal Grams, decimal? Tolerance)> Lines);

/// <summary>
/// A Batch Sheet on paper (SOP-PRD-001, section 5): its number, the mix and the products and orders it serves, the batch,
/// the schedule and day; the ingredients in a table for each kit (the component groups: Dry, Wet, …) with their target
/// grams and blanks for the actual weight, lot, expiry and initials; and the signatures down to the line's receipt.
/// </summary>
public sealed record BatchSheetPrint(
    string Number,
    string ScheduleNumber,
    string MixName,
    int BatchNumber,
    int BatchCount,
    string ForText,
    string OrdersServed,
    DateOnly? MakeOn,
    IReadOnlyList<BatchSheetKit> Kits,
    DateTime? RecipesAsOf,
    DateTime PrintedAt,
    bool IsMadeIngredient = false,
    string Allergens = "",
    string RecipeVersion = "")
{
    /// <summary>"batch 2 of 5", or "made ingredient".</summary>
    public string BatchText => IsMadeIngredient ? "made ingredient" : $"batch {BatchNumber} of {BatchCount}";
}

/// <summary>
/// Prepare from a schedule's Batch Sheets (SOP-PRD-001, step 14): only an approved schedule's standing sheets are offered,
/// so nothing is weighed without one. The worksheet holds a batch for each sheet not weighed yet, its mix's lines as the
/// schedule's plan works them out now and divided into the groups; Record Packs stamps each pack with its sheet, and Print
/// Batch Sheets prints them with their kits.
/// </summary>
public sealed partial class PrepareState
{
    private readonly Subject<IReadOnlyList<BatchSheetPrint>> _sheetRequests = new();

    /// <summary>The worksheet's Batch Sheets, by the sheet's id: what Print Batch Sheets prints.</summary>
    private readonly Dictionary<int, SheetToWeigh> _worksheetSheets = [];

    private DateTime? _recipesAsOf;

    private IReadOnlyList<ScheduleOption> _schedules = [];

    /// <summary>The approved schedules with Batch Sheets standing, by day.</summary>
    public IReadOnlyList<ScheduleOption> Schedules
    {
        get => _schedules;
        private set => RaiseAndSetIfChanged(ref _schedules, value);
    }

    private ScheduleOption? _scheduleToUse;

    public ScheduleOption? ScheduleToUse
    {
        get => _scheduleToUse;
        set => RaiseAndSetIfChanged(ref _scheduleToUse, value);
    }

    /// <summary>Use: the picked schedule's Batch Sheets not weighed yet, a batch each, on the worksheet.</summary>
    public ScreenCommand UseScheduleCommand { get; private set; } = null!;

    /// <summary>Print Batch Sheets: the worksheet's sheets, each with its kits.</summary>
    public ScreenCommand PrintSheetsCommand { get; private set; } = null!;

    /// <summary>Batch Sheets to print: the window's links show them in the Print dialog.</summary>
    public IObservable<IReadOnlyList<BatchSheetPrint>> SheetRequests => _sheetRequests;

    private void StartSchedules()
    {
        UseScheduleCommand = new ScreenCommand(() => RunSafelyAsync(UseScheduleAsync), () => ScheduleToUse is not null);
        PrintSheetsCommand = new ScreenCommand(() => RunSafelyAsync(PrintSheets), () => _worksheetSheets.Count > 0);
    }

    /// <summary>The load's part: the approved schedules' standing sheets, and when the recipes were synced.</summary>
    private async Task LoadSchedulesAsync()
    {
        var sheets = await _savedPlans.GetSheetsToWeighAsync(CancellationToken.None);
        _recipesAsOf = (await _recipes.GetLastSyncAsync(CancellationToken.None))?.SyncedAt;
        var picked = ScheduleToUse?.PlanId;
        Schedules =
        [
            .. sheets.GroupBy(s => s.Sheet.SavedPlanId)
                .Select(g => new ScheduleOption(g.Key, g.First().ScheduleNumber, g.First().Sheet.MakeOn, [.. g])),
        ];
        ScheduleToUse = Schedules.FirstOrDefault(s => s.PlanId == picked);
    }

    private async Task UseScheduleAsync()
    {
        if (ScheduleToUse is not { } option)
        {
            return;
        }

        var plan = Plans.FirstOrDefault(p => p.Plan.Id == option.PlanId)?.Plan
            ?? throw new BusinessRuleException($"{option.ScheduleNumber} is no longer saved. It may have been deleted on another PC.");
        var sheet = PlanSheetBuilder.Build([.. plan.Lines.Select(l => (l.ProductId, l.Units))], _planning, halfBatches: false);
        StartWorksheet(PrepSource.Schedule, option.MakeOn);
        foreach (var toWeigh in option.Sheets.Where(s => !s.IsWeighed))
        {
            if (ToWeigh(toWeigh.Sheet, sheet) is { } mix)
            {
                _worksheet.Add(mix);
                _worksheetSheets[toWeigh.Sheet.Id] = toWeigh;
            }
        }

        _description = $"{option.ScheduleNumber} Batch Sheets";
        var left = option.Sheets.Count(s => !s.IsWeighed);
        IssuesNote = left > _worksheet.Count
            ? $"{left - _worksheet.Count} of the schedule's Batch Sheets are for mixes or made ingredients its plan no longer takes: revise the schedule."
            : null;
        await ReadDivisionAsync();
        ShowWorksheet();
        SuccessMessage = _worksheet.Count == 0
            ? $"Every Batch Sheet of {option.ScheduleNumber} has been weighed."
            : $"The worksheet is {option.ScheduleNumber}'s Batch Sheets not weighed yet: {_worksheet.Count}.";
    }

    /// <summary>
    /// What a Batch Sheet weighs, as the schedule's plan works it out now: a mix's batch, its lines per batch; or a made
    /// ingredient, its lines in all, as WorksheetRules.FromPlan has it. Null when the plan no longer takes it.
    /// </summary>
    private WorksheetMix? ToWeigh(Domain.Entities.BatchSheet batch, PlanSheet sheet)
    {
        if (batch.RmsIngredientId is { } ingredientId)
        {
            return sheet.Prepared.FirstOrDefault(p => p.IngredientId == ingredientId) is { } prepared
                ? WorksheetRules.FromPlan(sheet with { Mixes = [], Prepared = [prepared] }, _batchWeightOf)[0] with { BatchSheetId = batch.Id }
                : null;
        }

        var mix = sheet.Mixes.FirstOrDefault(m => m.SubAssemblyId == batch.RmsSubAssemblyId && m.Name == batch.MixName)
            ?? sheet.Mixes.FirstOrDefault(m => m.SubAssemblyId == batch.RmsSubAssemblyId);
        return mix is null ? null : new WorksheetMix(
            mix.SubAssemblyId,
            batch.MixName,
            mix.Role,
            1m,
            [.. mix.LinesPerBatch.Select(l => new WeighLine(l.IngredientId, l.Ingredient, l.Grams))],
            BatchSheetId: batch.Id,
            FirstBatch: batch.BatchNumber);
    }

    /// <summary>"Pandesal Dough · batch 2 of 7 · BS-2026-0004" for a sheet's batch; the mix and its batches otherwise.</summary>
    private string MixTitleOf(WorksheetMix mix) =>
        mix.BatchSheetId is { } id && _worksheetSheets.TryGetValue(id, out var sheet)
            ? $"{mix.Name} · {SheetText.BatchOf(sheet.Sheet)} · {sheet.Sheet.Number}"
            : $"{mix.Name} · {BatchText.Of(mix.Batches)}";

    private void PrintSheets()
    {
        var now = _clock.GetLocalNow().DateTime;
        _sheetRequests.OnNext(
        [
            .. _worksheet.Where(m => m.BatchSheetId is { } id && _worksheetSheets.ContainsKey(id)).Select(m =>
            {
                var sheet = _worksheetSheets[m.BatchSheetId!.Value];
                var division = _divider.Divide(m.SubAssemblyId, m.LinesPerBatch, m.PartScale, _groups);
                return new BatchSheetPrint(
                    sheet.Sheet.Number,
                    sheet.ScheduleNumber,
                    m.Name,
                    sheet.Sheet.BatchNumber,
                    sheet.Sheet.BatchCount,
                    sheet.Sheet.ForText,
                    sheet.Sheet.OrdersServed,
                    sheet.Sheet.MakeOn,
                    [.. division.Groups.Select(g => new BatchSheetKit(g.Group.Name, [.. g.Lines.Select(l => (l.Ingredient, l.Grams, _planning.Tolerances.TryGetValue(l.IngredientId, out var tolerance) ? tolerance : (decimal?)null))]))],
                    _recipesAsOf,
                    now,
                    sheet.Sheet.IsMadeIngredient,
                    sheet.Sheet.Allergens,
                    sheet.Sheet.RecipeVersion);
            }),
        ]);
    }
}
