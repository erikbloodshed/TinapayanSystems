using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.Domain.Entities;

/// <summary>
/// How the warehouse's printouts are laid out, set in Settings → Printing (TinapayanRMS's, without its costing's choices):
/// the paper, which way up and the margins; the business's heading (name, address, logo) at the top of each printout and a
/// note at the foot of each page; and the type's size. One row at most (Id 1); no row means A4, portrait, normal margins,
/// normal type, the business's name alone as the heading and no note.
/// </summary>
public sealed class PrintSettings
{
    /// <summary>The one row's id.</summary>
    public const int SingletonId = 1;

    public int Id { get; set; } = SingletonId;

    public PaperSize PaperSize { get; set; } = PaperSize.A4;

    public PaperOrientation Orientation { get; set; } = PaperOrientation.Portrait;

    public PageMargins Margins { get; set; } = PageMargins.Normal;

    /// <summary>The business's name, at the top of each printout; null for the one there is until one is saved (MainWindowState.DefaultCompanyName).</summary>
    public string? BusinessName { get; set; }

    /// <summary>A line under the name: an address, a phone number; null for none.</summary>
    public string? BusinessAddress { get; set; }

    /// <summary>The logo beside the heading, a PNG or JPEG picture of at most PrintRules.MaxLogoBytes; null for none.</summary>
    public byte[]? Logo { get; set; }

    /// <summary>The logo's media type, "image/png" or "image/jpeg", with it or null without it.</summary>
    public string? LogoContentType { get; set; }

    /// <summary>A note at the foot of every page, opposite its number: "For internal use only"; null for none.</summary>
    public string? FooterNote { get; set; }

    public PrintTypeSize TypeSize { get; set; } = PrintTypeSize.Normal;
}
