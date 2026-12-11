using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Interfaces;

/// <summary>Settings → Orders: the cut-off time.</summary>
public interface IOrderSettingsRepository
{
    /// <summary>The settings; a new, empty one before any is saved.</summary>
    Task<OrderSettings> GetAsync(CancellationToken cancellationToken);

    Task SetAsync(OrderSettings settings, CancellationToken cancellationToken);
}
