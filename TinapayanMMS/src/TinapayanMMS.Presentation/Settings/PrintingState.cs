using Tinapayan.Shared.Presentation.Settings;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Printing;
using TinapayanMMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanMMS.Presentation.Settings;

/// <summary>
/// Settings' Printing page (TinapayanRMS's): the paper printouts are laid out for, which way up and the margins; the note at
/// each page's foot; and the type's size. The heading's name, address and logo are the Company page's. Kept by MMS Server for
/// every PC; Save puts them in use at once (PrintPage). Saving needs Settings' Edit right.
/// </summary>
public sealed class PrintingState : SettingsFormState
{
    private readonly IPrintSettingsEditor _editor;
    private readonly PrintPage _page;

    /// <summary>What the last Save kept, its note tidied: what the printouts use, and what the fields show then.</summary>
    private PrintSettingsDetail? _kept;

    public PrintingState(IPrintSettingsEditor editor, PrintPage page, ILogger logger)
        : base(logger)
    {
        _editor = editor;
        _page = page;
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

    /// <summary>"Printable area: 182 × 267 mm"</summary>
    public string PrintedAreaText
    {
        get
        {
            var area = PrintRules.PrintedAreaOf(new PrintSettings { PaperSize = EditingPaperSize, Orientation = EditingOrientation, Margins = EditingMargins });
            return FormattableString.CurrentCulture($"Printable area: {area.Width:0.#} × {area.Height:0.#} mm");
        }
    }

    private string? _editingFooterNote;

    public string? EditingFooterNote
    {
        get => _editingFooterNote;
        set => RaiseAndSetIfChanged(ref _editingFooterNote, value);
    }

    private PrintTypeSize _editingTypeSize;

    public PrintTypeSize EditingTypeSize
    {
        get => _editingTypeSize;
        set => RaiseAndSetIfChanged(ref _editingTypeSize, value);
    }

    protected override object Fields =>
        (EditingPaperSize, EditingOrientation, EditingMargins, Typed(EditingFooterNote), EditingTypeSize);

    protected override async Task ReadAsync() => Show(await _editor.GetAsync(CancellationToken.None));

    protected override async Task WriteAsync()
    {
        var page = Editing;

        // The company's page has these, and may have saved them since this one was read.
        var company = await _editor.GetAsync(CancellationToken.None);
        await _editor.SaveAsync(
            page with { BusinessName = company.BusinessName, BusinessAddress = company.BusinessAddress, Logo = company.Logo, LogoContentType = company.LogoContentType },
            CancellationToken.None);
        _kept = await _editor.GetAsync(CancellationToken.None);
        _page.Use(_kept);
        SuccessMessage = "Printing saved.";
    }

    protected override void ShowAsKept() => Show(_kept!);

    // A box typed in and emptied again holds an empty text where nothing is kept.
    private static string Typed(string? text) => text ?? string.Empty;

    /// <summary>What the page holds: the company's name, address and logo aren't on it.</summary>
    private PrintSettingsDetail Editing => new(
        EditingPaperSize, EditingOrientation, EditingMargins, BusinessName: null, BusinessAddress: null, Logo: null, LogoContentType: null,
        EditingFooterNote, EditingTypeSize);

    private void Show(PrintSettingsDetail settings)
    {
        EditingPaperSize = settings.PaperSize;
        EditingOrientation = settings.Orientation;
        EditingMargins = settings.Margins;
        EditingFooterNote = settings.FooterNote;
        EditingTypeSize = settings.TypeSize;
    }
}
