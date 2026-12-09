using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Interfaces;

/// <summary>How printouts are laid out (PrintSettings, Settings → Printing).</summary>
public interface IPrintSettingsRepository
{
    /// <summary>The one row, or A4, portrait and normal margins while there's none.</summary>
    Task<PrintSettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>Saves the settings, tidied and checked (PrintRules.EnsureValid).</summary>
    Task SetAsync(PrintSettings settings, CancellationToken cancellationToken);
}
