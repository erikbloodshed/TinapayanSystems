using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.Settings;

/// <summary>Settings → Printing, as it crosses the wire: the page, the business's heading and its logo, the note and the type.</summary>
public sealed record PrintSettingsDetail(
    PaperSize PaperSize, PaperOrientation Orientation, PageMargins Margins, string? BusinessName, string? BusinessAddress, byte[]? Logo,
    string? LogoContentType, string? FooterNote, PrintTypeSize TypeSize);

/// <summary>
/// How every printout is laid out (<see cref="PrintSettings"/>), kept by MMS Server for every PC: read by anyone signed in,
/// as each printout is prepared, and saved with Settings' Edit right.
/// </summary>
public interface IPrintSettingsEditor
{
    Task<PrintSettingsDetail> GetAsync(CancellationToken cancellationToken);

    /// <summary>Saves the settings; the server then reads them back to whoever asks, names tidied.</summary>
    Task SaveAsync(PrintSettingsDetail settings, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPrintSettingsEditor"/>
internal sealed class PrintSettingsEditor(IPrintSettingsRepository repository, ICurrentUser current, IChangeFeed changes) : IPrintSettingsEditor
{
    public async Task<PrintSettingsDetail> GetAsync(CancellationToken cancellationToken)
    {
        _ = current.User;
        var s = await repository.GetAsync(cancellationToken);
        return new(s.PaperSize, s.Orientation, s.Margins, s.BusinessName, s.BusinessAddress, s.Logo, s.LogoContentType, s.FooterNote, s.TypeSize);
    }

    public async Task SaveAsync(PrintSettingsDetail settings, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        AccessRules.EnsureCanEdit(current.User, AccessArea.Settings);
        await repository.SetAsync(
            new PrintSettings
            {
                PaperSize = settings.PaperSize, Orientation = settings.Orientation, Margins = settings.Margins, BusinessName = settings.BusinessName,
                BusinessAddress = settings.BusinessAddress, Logo = settings.Logo, LogoContentType = settings.LogoContentType, FooterNote = settings.FooterNote,
                TypeSize = settings.TypeSize,
            },
            cancellationToken);
        changes.Published(ChangeArea.PrintSettings, PrintSettings.SingletonId);
    }
}
