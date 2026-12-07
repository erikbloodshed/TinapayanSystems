using TinapayanSMS.Domain.Entities;

namespace TinapayanSMS.ApplicationCore.Interfaces;

/// <summary>Settings → Sales: the rates a new order starts with.</summary>
public interface ISalesSettingsRepository
{
    /// <summary>The one row, or the law's rates while there's none.</summary>
    Task<SalesSettings> GetAsync(CancellationToken cancellationToken);

    Task SetAsync(SalesSettings settings, CancellationToken cancellationToken);
}
