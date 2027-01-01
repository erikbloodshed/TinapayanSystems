using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;

namespace TinapayanSMS.ApplicationCore.Interfaces;

/// <summary>Settings → Sales and Dates: the rates a new order starts with, and how the business's dates are shown.</summary>
public interface ISalesSettingsRepository
{
    /// <summary>The one row, or the law's rates while there's none.</summary>
    Task<SalesSettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>Saves the rates; the date style is left as it is (<see cref="SetDateStyleAsync"/>).</summary>
    Task SetAsync(SalesSettings settings, CancellationToken cancellationToken);

    /// <summary>Saves how the business's dates are shown, and nothing else: Settings saves it as it's picked.</summary>
    Task SetDateStyleAsync(DateStyle style, CancellationToken cancellationToken);
}
