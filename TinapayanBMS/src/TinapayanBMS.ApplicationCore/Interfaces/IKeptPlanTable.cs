using TinapayanBMS.ApplicationCore.Planning;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>
/// The Plan table the WPF app left on this PC for this Windows user, which the Plan view opens once in a tab of its own,
/// so nothing typed there is lost in the move to the new window.
/// </summary>
public interface IKeptPlanTable
{
    /// <summary>The table, and it's forgotten: null when there was none, or it's been taken already.</summary>
    PlanDraft? Take();
}
