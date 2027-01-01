using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Presentation.App;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Printing;

/// <summary>
/// How every printout is laid out (Settings → Printing, TinapayanRMS's): the paper, which way up and the margins, the
/// business's heading and the note at each page's foot, and the type's size. Read again as each printout opens, so a change
/// saved on another PC is used too, and set at once by Settings' own Save. A4, portrait, normal margins until read.
/// </summary>
public sealed class PrintPage(IPrintSettingsEditor settings, MainWindowState window)
{
    private PrintSettings _settings = new();

    /// <summary>The settings as last read. The window's title takes the company's name from them.</summary>
    public PrintSettings Settings
    {
        get => _settings;
        private set
        {
            _settings = value;
            window.CompanyName = value.BusinessName;
            LogoSource = value.Logo is { } logo ? $"data:{value.LogoContentType};base64,{Convert.ToBase64String(logo)}" : null;
        }
    }

    /// <summary>The paper as it's printed on, in millimetres: wider than tall for landscape.</summary>
    public PageArea Paper => PrintRules.PaperOf(Settings);

    public PageMarginWidths Margins => PrintRules.MarginsOf(Settings.Margins);

    /// <summary>What's printed on, in millimetres: the paper less its margins.</summary>
    public PageArea PrintedArea => PrintRules.PrintedAreaOf(Settings);

    /// <summary>The type's size as a share of the normal size.</summary>
    public decimal TypeScale => PrintRules.TypeScaleOf(Settings.TypeSize);

    /// <summary>The logo as a picture's address the page can show (a data: URL); null with none.</summary>
    public string? LogoSource { get; private set; }

    public async Task RefreshAsync(CancellationToken cancellationToken) => Use(await settings.GetAsync(cancellationToken));

    /// <summary>What Settings has just saved, or the server's as read.</summary>
    public void Use(PrintSettingsDetail detail)
    {
        ArgumentNullException.ThrowIfNull(detail);
        Settings = new PrintSettings
        {
            PaperSize = detail.PaperSize, Orientation = detail.Orientation, Margins = detail.Margins, BusinessName = detail.BusinessName,
            BusinessAddress = detail.BusinessAddress, Logo = detail.Logo, LogoContentType = detail.LogoContentType, FooterNote = detail.FooterNote,
            TypeSize = detail.TypeSize,
        };
    }
}
