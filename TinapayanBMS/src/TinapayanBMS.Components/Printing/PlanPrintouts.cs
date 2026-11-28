using TinapayanBMS.Presentation.Plan;
using TinapayanBMS.Presentation.Prepare;

namespace TinapayanBMS.Components.Printing;

/// <summary>What a plan prints: the plan, its mixing sheet, purchase requisition and notes, as one printout.</summary>
public static class PlanPrintouts
{
    public static PrintChoice For(PlanPrintout plan) => new(
        "Plan",
        $"{plan.Name ?? "Production Plan"} {plan.PrintedAt:yyyy-MM-dd}",
        builder =>
        {
            builder.OpenComponent<PlanSheetPrintout>(0);
            builder.AddComponentParameter(1, nameof(PlanSheetPrintout.Plan), plan);
            builder.CloseComponent();
        });
}

/// <summary>A Production Schedule, as the Print dialog's one choice.</summary>
public static class SchedulePrintouts
{
    public static PrintChoice For(SchedulePrintout schedule) => new(
        "Production Schedule",
        $"{schedule.Number} {schedule.PrintedAt:yyyy-MM-dd}",
        builder =>
        {
            builder.OpenComponent<ScheduleSheetPrintout>(0);
            builder.AddComponentParameter(1, nameof(ScheduleSheetPrintout.Schedule), schedule);
            builder.CloseComponent();
        });
}

/// <summary>The Batch Sheets Prepare weighs, as the Print dialog's one choice.</summary>
public static class BatchSheetPrintouts
{
    public static PrintChoice For(IReadOnlyList<BatchSheetPrint> sheets) => new(
        "Batch Sheets",
        sheets.Count == 1 ? $"{sheets[0].Number} {sheets[0].PrintedAt:yyyy-MM-dd}" : $"{sheets[0].Number} to {sheets[^1].Number} {sheets[0].PrintedAt:yyyy-MM-dd}",
        builder =>
        {
            builder.OpenComponent<BatchSheetPrintout>(0);
            builder.AddComponentParameter(1, nameof(BatchSheetPrintout.Sheets), sheets);
            builder.CloseComponent();
        });
}
