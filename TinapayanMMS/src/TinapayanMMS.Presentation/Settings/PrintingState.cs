using System.Reactive;
using Tinapayan.Shared.Presentation.Screens;
using Tinapayan.Shared.Presentation.Settings;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Printing;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>
/// Settings' Printing page (TinapayanRMS's): the paper printouts are laid out for, which way up and the margins; the shop's
/// heading (name, address line, logo) and the note at each page's foot; and the type's size. Kept by MMS Server for every
/// PC; Save puts them in use at once (PrintPage). Saving needs Settings' Edit right.
/// </summary>
public sealed class PrintingState : SettingsFormState
{
    private readonly IPrintSettingsEditor _editor;
    private readonly PrintPage _page;

    /// <summary>What the last Save kept, its names tidied: what the printouts use, and what the fields show then.</summary>
    private PrintSettingsDetail? _kept;

    public PrintingState(IPrintSettingsEditor editor, PrintPage page, ILogger logger)
        : base(logger)
    {
        _editor = editor;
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

    public ScreenCommand ChooseLogoCommand { get; }

    public ScreenCommand RemoveLogoCommand { get; }

    /// <summary>Output: the picture file picked, or null when the user cancelled. The page asks Windows' Open dialog.</summary>
    public Interaction<Unit, string?> ChooseLogoFile { get; } = new();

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

    /// <summary>"Each page prints on 182 × 267 mm of the paper."</summary>
    public string PrintedAreaText
    {
        get
        {
            var area = PrintRules.PrintedAreaOf(new PrintSettings { PaperSize = EditingPaperSize, Orientation = EditingOrientation, Margins = EditingMargins });
            return FormattableString.CurrentCulture($"Each page prints on {area.Width:0.#} × {area.Height:0.#} mm of the paper.");
        }
    }

    private string? _editingShopName;

    public string? EditingShopName
    {
        get => _editingShopName;
        set => RaiseAndSetIfChanged(ref _editingShopName, value);
    }

    private string? _editingShopAddress;

    public string? EditingShopAddress
    {
        get => _editingShopAddress;
        set => RaiseAndSetIfChanged(ref _editingShopAddress, value);
    }

    private string? _editingFooterNote;

    public string? EditingFooterNote
    {
        get => _editingFooterNote;
        set => RaiseAndSetIfChanged(ref _editingFooterNote, value);
    }

    private (byte[] Picture, string ContentType)? _editingLogo;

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

    /// <summary>The logo as a picture's address the page shows; null with none.</summary>
    public string? LogoSource => EditingLogo is { } logo ? $"data:{logo.ContentType};base64,{Convert.ToBase64String(logo.Picture)}" : null;

    private PrintTypeSize _editingTypeSize;

    public PrintTypeSize EditingTypeSize
    {
        get => _editingTypeSize;
        set => RaiseAndSetIfChanged(ref _editingTypeSize, value);
    }

    protected override object Fields =>
        (EditingPaperSize, EditingOrientation, EditingMargins, Typed(EditingShopName), Typed(EditingShopAddress), Typed(EditingFooterNote), EditingLogo,
            EditingTypeSize);

    protected override async Task ReadAsync() => Show(await _editor.GetAsync(CancellationToken.None));

    protected override async Task WriteAsync()
    {
        await _editor.SaveAsync(Editing, CancellationToken.None);
        _kept = await _editor.GetAsync(CancellationToken.None);
        _page.Use(_kept);
        SuccessMessage = "Printing saved. Every printout uses it from now on, on every PC.";
    }

    protected override void ShowAsKept() => Show(_kept!);

    // A box typed in and emptied again holds an empty text where nothing is kept.
    private static string Typed(string? text) => text ?? string.Empty;

    private PrintSettingsDetail Editing => new(
        EditingPaperSize, EditingOrientation, EditingMargins, EditingShopName, EditingShopAddress, EditingLogo?.Picture, EditingLogo?.ContentType,
        EditingFooterNote, EditingTypeSize);

    private void Show(PrintSettingsDetail settings)
    {
        EditingPaperSize = settings.PaperSize;
        EditingOrientation = settings.Orientation;
        EditingMargins = settings.Margins;
        EditingShopName = settings.ShopName;
        EditingShopAddress = settings.ShopAddress;
        EditingFooterNote = settings.FooterNote;
        EditingLogo = settings.Logo is { } logo ? (logo, settings.LogoContentType!) : null;
        EditingTypeSize = settings.TypeSize;
    }
}
