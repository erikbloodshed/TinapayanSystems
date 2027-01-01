using Tinapayan.Shared.Presentation.Settings;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Presentation.Printing;
using TinapayanRMS.UseCases.Settings;
using ILogger = Serilog.ILogger;

namespace TinapayanRMS.Presentation.Settings;

/// <summary>
/// Settings' Printing page: the paper printouts are laid out for, which way up and the margins; the note at each page's
/// foot; the type's size; and the columns and parts left out. The heading's name, address and logo are the Company page's.
/// Kept in the database (PrintSettings), for every computer the business prints from; Save puts them in use at once (PrintPage).
/// </summary>
public sealed class PrintingState : SettingsFormState
{
    private readonly IPrintSettingsEditor _editor;
    private readonly PrintPage _page;

    /// <summary>What the last Save kept, its note tidied: what the printouts use, and what the field shows then.</summary>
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

    private bool _printsUnitCosts = true;
    /// <summary>Each recipe line's Cost/g and each packaging line's Unit Cost.</summary>
    public bool PrintsUnitCosts
    {
        get => _printsUnitCosts;
        set => RaiseAndSetIfChanged(ref _printsUnitCosts, value);
    }

    private bool _printsPercentages = true;
    /// <summary>The recipe's Baker's % or Absolute % column.</summary>
    public bool PrintsPercentages
    {
        get => _printsPercentages;
        set => RaiseAndSetIfChanged(ref _printsPercentages, value);
    }

    private bool _printsFigures = true;
    /// <summary>The figure tiles under each product's title.</summary>
    public bool PrintsFigures
    {
        get => _printsFigures;
        set => RaiseAndSetIfChanged(ref _printsFigures, value);
    }

    private bool _printsPriceComparison = true;
    /// <summary>The suggested price beside the current one, under the costing.</summary>
    public bool PrintsPriceComparison
    {
        get => _printsPriceComparison;
        set => RaiseAndSetIfChanged(ref _printsPriceComparison, value);
    }

    public PrintingState(IPrintSettingsEditor editor, PrintPage page, ILogger logger)
        : base(logger)
    {
        _editor = editor;
        _page = page;
    }

    protected override object Fields =>
        (EditingPaperSize, EditingOrientation, EditingMargins, Typed(EditingFooterNote), EditingTypeSize, PrintsUnitCosts, PrintsPercentages, PrintsFigures, PrintsPriceComparison);

    protected override async Task ReadAsync()
    {
        var settings = await _editor.GetAsync(CancellationToken.None);
        EditingPaperSize = settings.PaperSize;
        EditingOrientation = settings.Orientation;
        EditingMargins = settings.Margins;
        EditingFooterNote = settings.FooterNote;
        EditingTypeSize = settings.TypeSize;
        PrintsUnitCosts = !settings.OmitUnitCosts;
        PrintsPercentages = !settings.OmitPercentages;
        PrintsFigures = !settings.OmitFigures;
        PrintsPriceComparison = !settings.OmitPriceComparison;
    }

    protected override async Task WriteAsync()
    {
        var page = Editing;

        // The company's page has these, and may have saved them since this one was read.
        var company = await _editor.GetAsync(CancellationToken.None);
        (page.BusinessName, page.BusinessAddress, page.Logo, page.LogoContentType) =
            (company.BusinessName, company.BusinessAddress, company.Logo, company.LogoContentType);
        _kept = await _editor.SaveAsync(page, CancellationToken.None);
        _page.Use(_kept);
        SuccessMessage = "Printing saved.";
    }

    protected override void ShowAsKept() => EditingFooterNote = _kept!.FooterNote;

    // A box typed in and emptied again holds an empty text where nothing is kept.
    private static string Typed(string? text) => text ?? string.Empty;

    /// <summary>What the page holds: the company's name, address and logo aren't on it.</summary>
    private PrintSettings Editing => new()
    {
        PaperSize = EditingPaperSize,
        Orientation = EditingOrientation,
        Margins = EditingMargins,
        FooterNote = EditingFooterNote,
        TypeSize = EditingTypeSize,
        OmitUnitCosts = !PrintsUnitCosts,
        OmitPercentages = !PrintsPercentages,
        OmitFigures = !PrintsFigures,
        OmitPriceComparison = !PrintsPriceComparison,
    };
}
