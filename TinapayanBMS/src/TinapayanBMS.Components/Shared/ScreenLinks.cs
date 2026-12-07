using System.Reactive.Linq;
using Microsoft.AspNetCore.Components;
using TinapayanBMS.Components.Printing;
using TinapayanBMS.Presentation.Batches;
using TinapayanBMS.Presentation.Orders;
using TinapayanBMS.Presentation.Plan;
using TinapayanBMS.Presentation.Prepare;

namespace TinapayanBMS.Components.Shared;

/// <summary>
/// One screen's request answered by the window, whatever screen shows by the time it comes: Record Packs, and Prepare's
/// Print, open the Print dialog on the session's weighing sheet and labels; Plan's Print opens it on the plan, and the
/// Batches screen's Print Kit Sheet on a kit sheet; and Weigh this Plan puts the plan on Prepare's worksheet and shows
/// Prepare. One per page the window loads, started by the layout.
/// As TinapayanRMS's.
/// </summary>
public sealed class ScreenLinks : IDisposable
{
    private readonly List<IDisposable> _subscriptions = [];

    public ScreenLinks(NavigationManager navigation, PrepareState prepare, PlanState plan, OrdersState orders, BatchesState batches, SavedBatchesState saved, PrintPreviews previews)
    {
        _subscriptions.Add(prepare.PrintRequests.Subscribe(session => previews.Show(SessionPrintouts.For(session))));
        _subscriptions.Add(plan.PrintRequests.Subscribe(printout => previews.Show([PlanPrintouts.For(printout)])));
        _subscriptions.Add(orders.PrintRequests.Subscribe(printout => previews.Show([OrderPrintouts.For(printout)])));
        _subscriptions.Add(plan.ScheduleRequests.Subscribe(schedule => previews.Show([SchedulePrintouts.For(schedule)])));
        _subscriptions.Add(prepare.SheetRequests.Where(sheets => sheets.Count > 0).Subscribe(sheets => previews.Show([BatchSheetPrintouts.For(sheets)])));
        _subscriptions.Add(batches.PrintRequests.Subscribe(sheet => previews.Show([KitSheetPrintouts.For(sheet)])));
        _subscriptions.Add(saved.PrintRequests.Subscribe(sheet => previews.Show([KitSheetPrintouts.For(sheet)])));
        // Prepare reads the batch weights it needs itself, so it takes the plan before its screen has loaded.
        _subscriptions.Add(plan.WeighRequests
            .Select(weigh => Observable.FromAsync(async () =>
            {
                await prepare.TakePlanAsync(weigh.Sheet, weigh.Description, weigh.MakeOn);
                navigation.NavigateTo("prepare");
            }))
            .Concat()
            .Subscribe());
    }

    public void Dispose()
    {
        foreach (var subscription in _subscriptions)
        {
            subscription.Dispose();
        }
    }
}
