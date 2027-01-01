using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// The Daily Check Log (SOP-PRD-001, section 6): a scale checked against its reference weight before the shift, a chiller's
/// temperature at the start and every few hours, each within its limit or not, with what was done when it wasn't. QA
/// reviews the day, after which it's kept as it is.
/// </summary>
public static class DailyCheckRules
{
    /// <summary>Trims its text and refuses what isn't allowed: no equipment, a scale with no reference weight, or something out of its limit with nothing done.</summary>
    public static void EnsureValid(DailyCheck check)
    {
        check.Equipment = check.Equipment.Trim();
        check.ActionTaken = string.IsNullOrWhiteSpace(check.ActionTaken) ? null : check.ActionTaken.Trim();
        if (check.Equipment.Length == 0)
        {
            throw new BusinessRuleException(check.Kind == DailyCheckKind.Scale ? "Specify which scale was checked." : "Specify which chiller was read.");
        }

        if (check.Equipment.Length > DailyCheck.TextMaxLength || check.ActionTaken?.Length > DailyCheck.TextMaxLength)
        {
            throw new BusinessRuleException($"Keep the equipment and the action to {DailyCheck.TextMaxLength} characters.");
        }

        if (check.Kind == DailyCheckKind.Scale && check.Expected is not > 0m)
        {
            throw new BusinessRuleException("Give the reference weight the scale was checked with.");
        }

        if (!check.IsWithin && check.ActionTaken is null)
        {
            throw new BusinessRuleException(check.Kind == DailyCheckKind.Scale
                ? "Specify what was done: the scale is not used, another checked one is, and QA is notified."
                : "Specify what was done: QA notified, and the material labelled HOLD.");
        }
    }

    /// <summary>Refuses a change to a day QA has reviewed.</summary>
    public static void EnsureOpen(DailyCheckReview? review)
    {
        if (review is not null)
        {
            throw new BusinessRuleException($"{review.ReviewedBy} reviewed the day's checks already, so they are kept as they are.");
        }
    }
}
