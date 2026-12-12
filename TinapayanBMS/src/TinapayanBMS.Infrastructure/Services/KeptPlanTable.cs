using Tinapayan.Shared.Core.Interfaces;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Planning;

namespace TinapayanBMS.Infrastructure.Services;

/// <summary>The WPF app's Plan table, as ViewStateSeed copied it into the view state, taken once.</summary>
public sealed class KeptPlanTable(IViewStateStore viewState) : IKeptPlanTable
{
    public PlanDraft? Take()
    {
        var table = ViewStateSeed.KeptPlanTable(viewState);
        if (table is not null)
        {
            ViewStateSeed.ForgetKeptPlanTable(viewState);
        }

        return table;
    }
}
