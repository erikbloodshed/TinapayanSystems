using Tinapayan.Shared.Core.Rules;
using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.ApplicationCore.Rules;

/// <summary>What Settings → Sales and Dates can hold.</summary>
public static class SalesSettingsRules
{
    public static void EnsureValid(SalesSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (settings.VatPercent is < 0m or > 100m)
        {
            throw new BusinessRuleException("The VAT rate must be from 0 to 100%.");
        }

        if (settings.ScPwdDiscountPercent is < 0m or > 100m)
        {
            throw new BusinessRuleException("The Senior Citizen or PWD discount must be from 0 to 100%.");
        }

        DateStyles.EnsureValid(settings.DateStyle);
    }
}
