using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>Settings → Server's session hours and auto-lock: one row, its defaults when there's none.</summary>
public interface ISecuritySettingsRepository
{
    Task<SecuritySettings> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(SecuritySettings settings, CancellationToken cancellationToken);
}
