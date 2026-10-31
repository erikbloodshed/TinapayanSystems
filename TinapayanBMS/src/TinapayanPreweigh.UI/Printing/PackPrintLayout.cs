using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Printing;

/// <summary>What a recorded session prints: the weighing sheet, or a label for each pack.</summary>
public enum PackPrintKind
{
    /// <summary>Each mix's groups, with the grams of every ingredient in a pack and the numbers of the packs they make.</summary>
    Sheet,

    /// <summary>One label per pack, 21 to a page as A4 label sheets come (3 across, 7 down).</summary>
    Labels,
}

/// <summary>
/// A recorded session's printout laid out for a page's printable area: its pages, each built anew on request, as
/// Syncfusion's print pane asks for them (LayoutPrintManager). The sheet is broken into pages by PrintPagination: a mix's
/// heading stays with its first table, and a table continued on another page starts it with its heading and header row
/// again. The labels are a grid of equal cells, each cut along its dashed edge.
/// </summary>
public sealed class PackPrintLayout : IPrintLayout
{
    public const int LabelColumns = 3;

    public const int LabelRows = 7;

    public const int LabelsPerPage = LabelColumns * LabelRows;

    private const double FooterHeight = 24;

    private static readonly FontFamily Font = new("Segoe UI");
    private static readonly Brush Ink = Brushes.Black;
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x5C, 0x5F, 0x77));
    private static readonly Brush Rule = new SolidColorBrush(Color.FromRgb(0xBC, 0xC0, 0xCC));

    private readonly PrepSession _session;
    private readonly PackPrintKind _kind;
    private readonly Size _size;
    private readonly IReadOnlyList<Pack> _packs;

    // The sheet's blocks, each made anew whenever a page shows it (an element has one parent), and their pages.
    private readonly List<(PrintBlock Block, Func<FrameworkElement> Create)> _blocks = [];
    private readonly IReadOnlyList<IReadOnlyList<PlacedBlock>> _pages = [];

    public PackPrintLayout(PrepSession session, PackPrintKind kind, Size size)
    {
        _session = session;
        _kind = kind;
        _size = size;
        _packs = [.. session.Packs.OrderBy(p => p.Id)];

        if (kind == PackPrintKind.Sheet)
        {
            AddSheetBlocks();
            var heights = _blocks.Select(b => b.Block).ToList();
            _pages = PrintPagination.Paginate(heights, Math.Max(1, size.Height - FooterHeight));
        }
    }

    /// <summary>How many pages the printout takes: always at least one.</summary>
    public int PageCount => _kind == PackPrintKind.Sheet ? _pages.Count : Math.Max(1, (_packs.Count + LabelsPerPage - 1) / LabelsPerPage);

    /// <summary>The paper the pages are on: white, around the printable area as well as behind it.</summary>
    public Brush Paper { get; } = Brushes.White;

    /// <summary>The print job's name: "Saturday — Weighing Sheet", "Saturday — Labels".</summary>
    public string DocumentName => $"{_session.SourceDescription} — {(_kind == PackPrintKind.Sheet ? "Weighing Sheet" : "Labels")}";

    /// <summary>Page <paramref name="pageNumber"/> (from 1), newly built.</summary>
    public FrameworkElement BuildPage(int pageNumber)
    {
        var index = Math.Clamp(pageNumber, 1, PageCount) - 1;
        return _kind == PackPrintKind.Sheet ? SheetPage(index) : LabelPage(index);
    }

    private Grid SheetPage(int index)
    {
        var body = new StackPanel();
        foreach (var placed in _pages[index])
        {
            body.Children.Add(_blocks[placed.Index].Create());
        }

        var footer = new DockPanel { Height = FooterHeight, VerticalAlignment = VerticalAlignment.Bottom };
        var pageText = Text($"Page {index + 1} of {_pages.Count}", 10, Muted);
        DockPanel.SetDock(pageText, Dock.Right);
        footer.Children.Add(pageText);
        footer.Children.Add(Text(DocumentName, 10, Muted, trim: true));

        var page = new Grid { Width = _size.Width, Height = _size.Height, ClipToBounds = true };
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(FooterHeight) });
        page.Children.Add(body);
        Grid.SetRow(footer, 1);
        page.Children.Add(footer);
        return page;
    }

    private void AddSheetBlocks()
    {
        var weighed = _session.PreparedAt.ToString("ddd d MMM yyyy, h:mm tt", CultureInfo.CurrentCulture);
        var forDay = _session.ForDate is { } day ? $" · for {day.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture)}" : string.Empty;
        var numbers = _packs.Count == 0 ? string.Empty : $" · packs #{_packs[0].Id} to #{_packs[^1].Id}";
        Add(new PrintBlock(0), () => Stack(
            new Thickness(0, 0, 0, 12),
            Text($"Weighing sheet: {_session.SourceDescription}", 18, Ink, FontWeights.SemiBold, trim: true),
            Text($"Weighed {weighed}{forDay}{numbers}", 11, Muted)));

        var table = 0;
        foreach (var mix in _packs.GroupBy(p => (p.RmsSubAssemblyId, p.MixName)))
        {
            var mixPacks = mix.ToList();
            var batches = BatchText.Of(mixPacks.GroupBy(p => p.BatchNumber).Sum(b => b.First().BatchFraction));
            Add(new PrintBlock(0, KeepWithNext: true), () => Stack(
                new Thickness(0, 8, 0, 4),
                Text($"{mix.Key.MixName} · {mixPacks[0].RoleName} · {batches}", 14, Ink, FontWeights.SemiBold, trim: true)));

            foreach (var group in mixPacks.GroupBy(p => p.GroupName))
            {
                AddGroupTable(++table, group.ToList());
            }
        }
    }

    /// <summary>
    /// One group of one mix: its heading (the packs it makes and when they're used by), a header row, a row per ingredient
    /// with its grams in a whole batch's pack and a half batch's, and their total.
    /// </summary>
    private void AddGroupTable(int table, List<Pack> packs)
    {
        var whole = packs.Where(p => p.BatchFraction == 1m).ToList();
        var half = packs.Where(p => p.BatchFraction != 1m).ToList();
        var lines = (whole.FirstOrDefault() ?? half[0]).Lines.OrderBy(l => l.SortOrder).ToList();
        var halfLines = half.FirstOrDefault()?.Lines.OrderBy(l => l.SortOrder).ToList();
        var hasWhole = whole.Count > 0;
        var hasHalf = half.Count > 0;

        var packText = string.Join(" · ", new[]
        {
            hasWhole ? $"{(whole.Count == 1 ? "Pack" : "Packs")} {string.Join(", ", whole.Select(p => $"#{p.Id}"))}" : null,
            hasHalf ? $"½ batch #{half[0].Id}" : null,
        }.OfType<string>());
        var useBy = packs[0].UseBy is { } at ? $"use by {at.ToString("ddd d MMM, h:mm tt", CultureInfo.CurrentCulture)}" : "keeps";

        Add(new PrintBlock(0, KeepWithNext: true, Table: table, RepeatsOnContinuation: true), () =>
        {
            var heading = new DockPanel { Margin = new Thickness(0, 6, 0, 2) };
            var right = Text($"{packText} · {useBy}", 11, Muted);
            DockPanel.SetDock(right, Dock.Right);
            heading.Children.Add(right);
            heading.Children.Add(Text(packs[0].GroupName, 12.5, Ink, FontWeights.SemiBold, trim: true));
            return heading;
        });
        Add(new PrintBlock(0, KeepWithNext: true, Table: table, RepeatsOnContinuation: true), () =>
            Row(FontWeights.SemiBold, Muted, "Ingredient", hasWhole ? "A batch (g)" : null, hasHalf ? "½ batch (g)" : null));

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var halfGrams = halfLines is not null && i < halfLines.Count ? halfLines[i].Grams : (decimal?)null;
            Add(new PrintBlock(0, Table: table), () =>
                Row(FontWeights.Normal, Ink, line.IngredientName, hasWhole ? Grams(line.Grams) : null, hasHalf ? Grams(halfGrams) : null));
        }

        Add(new PrintBlock(0, Table: table), () => Row(
            FontWeights.SemiBold, Ink, "Total", hasWhole ? Grams(whole[0].TotalGrams) : null, hasHalf ? Grams(half[0].TotalGrams) : null));
    }

    private Grid LabelPage(int index)
    {
        var page = new Grid { Width = _size.Width, Height = _size.Height, ClipToBounds = true };
        for (var c = 0; c < LabelColumns; c++)
        {
            page.ColumnDefinitions.Add(new ColumnDefinition());
        }

        for (var r = 0; r < LabelRows; r++)
        {
            page.RowDefinitions.Add(new RowDefinition());
        }

        var batchesOf = _packs.GroupBy(p => (p.RmsSubAssemblyId, p.MixName)).ToDictionary(g => g.Key, g => g.Max(p => p.BatchNumber));
        var onPage = _packs.Skip(index * LabelsPerPage).Take(LabelsPerPage).ToList();
        for (var i = 0; i < onPage.Count; i++)
        {
            var label = Label(onPage[i], batchesOf[(onPage[i].RmsSubAssemblyId, onPage[i].MixName)]);
            Grid.SetColumn(label, i % LabelColumns);
            Grid.SetRow(label, i / LabelColumns);
            page.Children.Add(label);
        }

        return page;
    }

    /// <summary>A pack's label: its number, mix, batch and group, its grams, and when it was weighed and is used by.</summary>
    private static Border Label(Pack pack, int batches)
    {
        var batch = pack.BatchFraction == 1m ? $"Batch {pack.BatchNumber} of {batches}" : $"Batch {pack.BatchNumber} of {batches} (½)";
        var weighed = pack.PreparedAt.ToString("d MMM, h:mm tt", CultureInfo.CurrentCulture);
        var useBy = pack.UseBy is { } at ? $"Use by {at.ToString("ddd d MMM, h:mm tt", CultureInfo.CurrentCulture)}" : "Keeps";

        var number = new DockPanel();
        var grams = Text($"{Grams(pack.TotalGrams)} g", 13, Ink, FontWeights.SemiBold);
        DockPanel.SetDock(grams, Dock.Right);
        grams.VerticalAlignment = VerticalAlignment.Center;
        number.Children.Add(grams);
        number.Children.Add(Text($"#{pack.Id}", 20, Ink, FontWeights.Bold));

        return new Border
        {
            BorderBrush = Rule,
            BorderThickness = new Thickness(0.5),
            Padding = new Thickness(8, 4, 8, 4),
            ClipToBounds = true,
            Child = Stack(
                new Thickness(0),
                number,
                Text(pack.MixName, 12, Ink, FontWeights.SemiBold, trim: true),
                Text($"{batch} · {pack.GroupName}", 11, Ink, trim: true),
                Text($"Weighed {weighed}", 10, Muted, trim: true),
                Text(useBy, 10.5, Ink, FontWeights.SemiBold, trim: true)),
        };
    }

    /// <summary>A table row: the ingredient's name, then its grams in a whole batch's pack and a half batch's, those it has.</summary>
    private Border Row(FontWeight weight, Brush brush, string name, string? wholeGrams, string? halfGrams)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(Text(name, 11.5, brush, weight, trim: true));
        foreach (var cell in new[] { wholeGrams, halfGrams }.OfType<string>())
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });
            var text = Text(cell, 11.5, brush, weight);
            text.TextAlignment = TextAlignment.Right;
            Grid.SetColumn(text, row.ColumnDefinitions.Count - 1);
            row.Children.Add(text);
        }

        return new Border { BorderBrush = Rule, BorderThickness = new Thickness(0, 0, 0, 0.5), Width = _size.Width, Child = row };
    }

    private static string Grams(decimal? grams) =>
        grams is { } value ? value.ToString("#,0.#", CultureInfo.CurrentCulture) : string.Empty;

    private void Add(PrintBlock block, Func<FrameworkElement> create) => _blocks.Add((block with { Height = Measure(create()) }, create));

    private double Measure(FrameworkElement element)
    {
        element.Measure(new Size(_size.Width, double.PositiveInfinity));
        return element.DesiredSize.Height;
    }

    private static StackPanel Stack(Thickness margin, params UIElement[] children)
    {
        var stack = new StackPanel { Margin = margin };
        foreach (var child in children)
        {
            stack.Children.Add(child);
        }

        return stack;
    }

    private static TextBlock Text(string text, double size, Brush brush, FontWeight? weight = null, bool trim = false) => new()
    {
        Text = text,
        FontFamily = Font,
        FontSize = size,
        Foreground = brush,
        FontWeight = weight ?? FontWeights.Normal,
        TextTrimming = trim ? TextTrimming.CharacterEllipsis : TextTrimming.None,
        TextWrapping = TextWrapping.NoWrap,
    };
}
