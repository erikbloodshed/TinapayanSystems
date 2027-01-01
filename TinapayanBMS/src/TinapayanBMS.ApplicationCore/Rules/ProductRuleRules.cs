using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>What a product's rule may hold: hours and amounts that are none or sensible, and text that fits.</summary>
public static class ProductRuleRules
{
    /// <summary>A year: anything longer was surely typed by mistake.</summary>
    public const int MaxHours = 24 * 366;

    /// <summary>Trims its text and refuses what isn't allowed.</summary>
    public static void EnsureValid(ProductRule rule)
    {
        rule.ChillerSpace = Trimmed(rule.ChillerSpace);
        rule.HoldingTemperature = Trimmed(rule.HoldingTemperature);
        rule.TransportNeeds = Trimmed(rule.TransportNeeds);
        rule.StorageInstructions = Trimmed(rule.StorageInstructions);

        if (rule.MinimumNoticeHours is < 0 or > MaxHours)
        {
            throw new BusinessRuleException($"The minimum notice runs from 0 to {MaxHours} hours, or leave it empty for none.");
        }

        if (rule.MaxHoursToCustomer is < 1 or > MaxHours)
        {
            throw new BusinessRuleException($"The hours from production to the customer run from 1 to {MaxHours}, or leave it empty.");
        }

        if (rule.DailyCapacity is <= 0m)
        {
            throw new BusinessRuleException("What the business can make in a day must be more than 0, or leave it empty for no limit.");
        }

        if (rule.MaxPerDay is <= 0m)
        {
            throw new BusinessRuleException("QA's daily maximum must be more than 0, or leave it empty.");
        }

        foreach (var (text, what) in new[]
        {
            (rule.ChillerSpace, "the chiller space"),
            (rule.HoldingTemperature, "the holding temperature"),
            (rule.TransportNeeds, "the transport needs"),
            (rule.StorageInstructions, "the storage instructions"),
        })
        {
            if (text?.Length > ProductRule.TextMaxLength)
            {
                throw new BusinessRuleException($"Keep {what} to {ProductRule.TextMaxLength} characters.");
            }
        }
    }

    private static string? Trimmed(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
