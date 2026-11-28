using TinapayanBMS.Presentation.Plan;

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
