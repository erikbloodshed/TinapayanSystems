using Tinapayan.Shared.Core.Rules;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>Who may decide on a form (docs/adr/0024): someone with the area's Approve right who didn't raise it.</summary>
public static class ApprovalRules
{
    public static void EnsureNotRaiser(int userId, int raiserId, string what)
    {
        if (userId == raiserId)
        {
            throw new BusinessRuleException($"You raised {what}, so someone else approves it.");
        }
    }
}
