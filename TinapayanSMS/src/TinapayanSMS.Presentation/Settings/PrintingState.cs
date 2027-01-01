using System.Reactive;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Settings;
using TinapayanSMS.ApplicationCore.Interfaces;
using TinapayanSMS.ApplicationCore.Rules;
using TinapayanSMS.Domain.Entities;
using TinapayanSMS.Domain.Enums;
using TinapayanSMS.Presentation.Printing;
using ILogger = Serilog.ILogger;

namespace TinapayanSMS.Presentation.Settings;

/// <summary>
/// Settings' Printing page: the paper printouts are laid out for, which way up and the margins; the business's heading (name,
/// address line, logo) and the note at each page's foot; and the type's size. Kept in the
/// database (PrintSettings), for every computer the business prints from; Save puts them in use at once (PrintPage).
/// </summary>
public sealed class PrintingState : SettingsFormState
{
    private readonly IPrintSettingsRepository _settings;
    private readonly PrintPage _page;

    /// <summary>What the last Save kept, its names tidied: what the printouts use, and what the fields show then.</summary>
    private PrintSettings? _kept;

    /// <summary>What the Paper picker offers, each with its size.</summary>
    public IReadOnlyList<KeyValuePair<PaperSize, string>> PaperSizes { get; } =
    [
        KeyValuePair.Create(PaperSize.A4, "A4 (210 × 297 mm)"),
        KeyValuePair.Create(PaperSize.Letter, "Letter, short (8.5 × 11 in)"),
        KeyValuePair.Create(PaperSize.LongBond, "Long (8.5 × 13 in)"),
        KeyValuePair.Create(PaperSize.Legal, "Legal (8.5 × 14 in)"),
    ];

    public IReadOnlyList<KeyValuePair<PaperOrientation, string>> Orientations { get; } =
    [
        KeyValuePair.Create(PaperOrientation.Portrait, "Portrait"),
        KeyValuePair.Create(PaperOrientation.Landscape, "Landscape"),
    ];

    /// <summary>What the Margins picker offers, each with its width at the sides.</summary>
    public IReadOnlyList<KeyValuePair<PageMargins, string>> MarginChoices { get; } =
    [
        KeyValuePair.Create(PageMargins.Normal, "Normal (14 mm)"),
        KeyValuePair.Create(PageMargins.Narrow, "Narrow (8 mm)"),
        KeyValuePair.Create(PageMargins.Wide, "Wide (20 mm)"),
    ];

    public IReadOnlyList<KeyValuePair<PrintTypeSize, string>> TypeSizes { get; } =
    [
        KeyValuePair.Create(PrintTypeSize.Compact, "Compact"),
        KeyValuePair.Create(PrintTypeSize.Normal, "Normal"),
        KeyValuePair.Create(PrintTypeSize.Large, "Large"),
    ];

    private PaperSize _editingPaperSize;
    public PaperSize EditingPaperSize
    {
        get => _editingPaperSize;
        set
        {
            if (RaiseAndSetIfChanged(ref _editingPaperSize, value))
            {
                RaisePropertyChanged(nameof(PrintedAreaText));
            }
        }
    }

    private PaperOrientation _editingOrientation;
    public PaperOrientation EditingOrientation
    {
        get => _editingOrientation;
        set
        {
            if (RaiseAndSetIfChanged(ref _editingOrientation, value))
            {
                RaisePropertyChanged(nameof(PrintedAreaText));
            }
        }
    }

    private PageMargins _editingMargins;
    public PageMargins EditingMargins
    {
        get => _editingMargins;
        set
        {
            if (RaiseAndSetIfChanged(ref _editingMargins, value))
            {
                RaisePropertyChanged(nameof(PrintedAreaText));
            }
        }
    }

    /// <summary>"Printable area: 182 × 267 mm", for what's picked.</summary>
    public string PrintedAreaText
    {
        get
        {
            var area = PrintRules.PrintedAreaOf(Editing);
            return $"Printable area: {area.Width:0.#} × {area.Height:0.#} mm";
        }
    }

    private string? _editingBusinessName;
    public string? EditingBusinessName
    {
        get => _editingBusinessName;
        set => RaiseAndSetIfChanged(ref _editingBusinessName, value);
    }

    private string? _editingBusinessAddress;
    public string? EditingBusinessAddress
    {
        get => _editingBusinessAddress;
        set => RaiseAndSetIfChanged(ref _editingBusinessAddress, value);
    }

    private string? _editingFooterNote;
    public string? EditingFooterNote
    {
        get => _editingFooterNote;
        set => RaiseAndSetIfChanged(ref _editingFooterNote, value);
    }

    private (byte[] Picture, string ContentType)? _editingLogo;
    /// <summary>The logo picked, with its media type; null for none.</summary>
    public (byte[] Picture, string ContentType)? EditingLogo
    {
        get => _editingLogo;
        private set
        {
            if (RaiseAndSetIfChanged(ref _editingLogo, value))
            {
                RaisePropertyChanged(nameof(LogoSource));
            }
        }
    }

    /// <summary>The logo picked as a picture's address the page can show; null for none.</summary>
    public string? LogoSource => EditingLogo is { } logo ? $"data:{logo.ContentType};base64,{Convert.ToBase64String(logo.Picture)}" : null;

    private PrintTypeSize _editingTypeSize;
    public PrintTypeSize EditingTypeSize
    {
        get => _editingTypeSize;
        set => RaiseAndSetIfChanged(ref _editingTypeSize, value);
    }

    /// <summary>Choose Logo: a PNG or JPEG picture, through <see cref="ChooseLogoFile"/>, shown until Save keeps it.</summary>
    public ScreenCommand ChooseLogoCommand { get; }

    /// <summary>Remove Logo: none, once saved.</summary>
    public ScreenCommand RemoveLogoCommand { get; }

    /// <summary>Answered with the picture file chosen, or null when cancelled.</summary>
    public Interaction<Unit, string?> ChooseLogoFile { get; } = new();

    public PrintingState(IPrintSettingsRepository settings, PrintPage page, ILogger logger)
        : base(logger)
    {
        _settings = settings;
        _page = page;

        ChooseLogoCommand = new ScreenCommand(() => RunSafelyAsync(async () =>
        {
            if (await ChooseLogoFile.Handle(Unit.Default) is not { } path)
            {
                return;
            }

            PrintRules.EnsureLogoSize(new FileInfo(path).Length);
            var picture = await File.ReadAllBytesAsync(path);
            EditingLogo = (picture, PrintRules.LogoContentTypeOf(picture));
        }));

        RemoveLogoCommand = ScreenCommand.Of(() => EditingLogo = null, () => EditingLogo is not null);
    }

    protected override object Fields =>
        (EditingPaperSize, EditingOrientation, EditingMargins, Typed(EditingBusinessName), Typed(EditingBusinessAddress), Typed(EditingFooterNote), EditingLogo,
            EditingTypeSize);

    protected override async Task ReadAsync()
    {
        var settings = await _settings.GetAsync(CancellationToken.None);
        EditingPaperSize = settings.PaperSize;
        EditingOrientation = settings.Orientation;
        EditingMargins = settings.Margins;
        EditingBusinessName = settings.BusinessName;
        EditingBusinessAddress = settings.BusinessAddress;
        EditingFooterNote = settings.FooterNote;
        EditingLogo = settings.Logo is { } logo ? (logo, settings.LogoContentType!) : null;
        EditingTypeSize = settings.TypeSize;
    }

    protected override async Task WriteAsync()
    {
        await _settings.SetAsync(Editing, CancellationToken.None);
        _kept = await _settings.GetAsync(CancellationToken.None);
        _page.Use(_kept);
        SuccessMessage = "Printing saved.";
    }

    protected override void ShowAsKept() =>
        (EditingBusinessName, EditingBusinessAddress, EditingFooterNote) = (_kept!.BusinessName, _kept.BusinessAddress, _kept.FooterNote);

    // A box typed in and emptied again holds an empty text where nothing is kept.
    private static string Typed(string? text) => text ?? string.Empty;

    private PrintSettings Editing => new()
    {
        PaperSize = EditingPaperSize,
        Orientation = EditingOrientation,
        Margins = EditingMargins,
        BusinessName = EditingBusinessName,
        BusinessAddress = EditingBusinessAddress,
        FooterNote = EditingFooterNote,
        Logo = EditingLogo?.Picture,
        LogoContentType = EditingLogo?.ContentType,
        TypeSize = EditingTypeSize,
    };
}
