using Tinapayan.Shared.Setup;

namespace TinapayanMMS.Setup;

/// <summary>When PostgreSQL's port on this PC stops a plan (<see cref="PostgresPortRules"/>): where MMS Server is, or will be.</summary>
public static class ServerPortRules
{
    /// <summary>
    /// What stops this plan before it changes anything, or null: on a PC that is or becomes the server's, a PostgreSQL 19
    /// listening on another port, or 5432 taken where setup is to install it. A workstation, an uninstall and a server
    /// taken off the PC don't use it.
    /// </summary>
    public static string? ProblemFor(Machine machine, InstallPlan plan) =>
        plan.Role != PcRole.Server || plan.Action is SetupAction.Uninstall or SetupAction.RemoveServer ? null
        : machine.PostgresInstalled ? PostgresPortRules.PortProblem(machine.PostgresPort)
        : plan.Choices.PostgresPortTaken ? PostgresPortRules.PortTakenText
        : null;
}
