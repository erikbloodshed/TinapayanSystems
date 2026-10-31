using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using TinapayanPreweigh.ApplicationCore.Planning;
using TinapayanPreweigh.UI.ViewModels;

namespace TinapayanPreweigh.UI.Printing;

/// <summary>The Plan screen's plan on paper: what it's called and for, its lines, its mixing sheet, requisition and money.</summary>
/// <param name="PlanName">The saved plan open in the table; null when the table's plan isn't saved.</param>
public sealed record PlanPrintout(
    string? PlanName,
    DateOnly? MakeOn,
    bool HalfBatches,
    IReadOnlyList<PlanPrintLine> Orders,
    IReadOnlyList<SheetRow> Mixes,
    PlanSheet Sheet,
    PlanMoney Money,
    DateTime PrintedAt);

/// <summary>A line of what to make, as the table shows it.</summary>
public sealed record PlanPrintLine(string ProductName, decimal Units, string PiecesText, decimal? Sales, decimal? Profit);

/// <summary>
/// The Plan screen's plan laid out for a page's printable area, as TinapayanRMS's Production Plan printed (its
/// ProductPrintLayout.AddPlan, 2026-10-03, moved here on 2026-10-31): what to make with its sales and profit, the mixing
/// sheet with what goes into each mix, the purchase requisition with its costs, and what the plan couldn't work out. Each
/// is a table broken into pages by PrintPagination, continued under its heading and header row on a page it runs on to.
/// </summary>
public sealed class PlanPrintLayout : IPrintLayout
{
    private const double FooterHeight = 24;

    private static readonly FontFamily Font = new("Segoe UI");
    private static readonly Brush Ink = Brushes.Black;
    private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0x5C, 0x5F, 0x77));
    private static readonly Brush Rule = new SolidColorBrush(Color.FromRgb(0xBC, 0xC0, 0xCC));

    private static readonly GridLength[] OrderColumns = [new(1, GridUnitType.Star), new(70), new(90), new(100), new(100)];
    private static readonly GridLength[] MixColumns = [new(1, GridUnitType.Star), new(90), new(90), new(100)];
    private static readonly GridLength[] RequisitionColumns = [new(1, GridUnitType.Star), new(100), new(110), new(86), new(86)];

    private readonly PlanPrintout _plan;
    private readonly Size _size;
    private readonly List<(PrintBlock Block, Func<FrameworkElement> Create)> _blocks = [];
    private readonly IReadOnlyList<IReadOnlyList<PlacedBlock>> _pages;

    public PlanPrintLayout(PlanPrintout plan, Size size)
    {
        _plan = plan;
        _size = size;
        AddBlocks();
        _pages = PrintPagination.Paginate([.. _blocks.Select(b => b.Block)], Math.Max(1, size.Height - FooterHeight));
    }

    public int PageCount => _pages.Count;

    public Brush Paper { get; } = Brushes.White;

    /// <summary>"Production Plan — Saturday", or "Production Plan" for one that isn't saved.</summary>
    public string DocumentName => _plan.PlanName is { } name ? $"Production Plan — {name}" : "Production Plan";

    public FrameworkElement BuildPage(int pageNumber)
    {
        var index = Math.Clamp(pageNumber, 1, PageCount) - 1;
        var body = new StackPanel();
        foreach (var placed in _pages[index])
        {
            body.Children.Add(_blocks[placed.Index].Create());
        }

        var footer = new DockPanel { Height = FooterHeight, VerticalAlignment = VerticalAlignment.Bottom };
        var pageText = Text($"Page {index + 1} of {_pages.Count}", 10, Muted);
        DockPanel.SetDock(pageText, Dock.Right);
        footer.Children.Add(pageText);
        footer.Children.Add(Text(DocumentName, 10, Muted));

        var page = new Grid { Width = _size.Width, Height = _size.Height, ClipToBounds = true };
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        page.RowDefinitions.Add(new RowDefinition { Height = new GridLength(FooterHeight) });
        page.Children.Add(body);
        Grid.SetRow(footer, 1);
        page.Children.Add(footer);
        return page;
    }

    private void AddBlocks()
    {
        var count = _plan.Orders.Count;
        var forDay = _plan.MakeOn is { } day ? $" · for {day.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture)}" : string.Empty;
        Add(new PrintBlock(0, KeepWithNext: true), () => Stack(
            new Thickness(0, 0, 0, 8),
            Text(DocumentName, 18, Ink, FontWeights.SemiBold),
            Text($"{count} {(count == 1 ? "product" : "products")}{forDay} · Printed {_plan.PrintedAt.ToString("ddd d MMM yyyy, h:mm tt", CultureInfo.CurrentCulture)} · Buffered costs", 11, Muted),
            Text($"Each mix is made in {(_plan.HalfBatches ? "half" : "whole")} batches, shared by the products it's for. A made ingredient is bought as what it's made of.", 10, Muted)));

        // What to make, with what it sells for and earns.
        Heading(1, "To Make");
        if (count == 0)
        {
            Add(new PrintBlock(0), () => Caption("Nothing in the plan yet."));
            return;
        }

        Add(new PrintBlock(0, KeepWithNext: true, Table: 1, RepeatsOnContinuation: true), () => HeaderRow(OrderColumns, "Product", "Units", "Pieces", "Sales", "Profit"));
        foreach (var line in _plan.Orders)
        {
            Add(new PrintBlock(0, Table: 1), () => Row(
                OrderColumns, FontWeights.Normal, Ink, [line.ProductName, Figure(line.Units), line.PiecesText, Money(line.Sales), Money(line.Profit)]));
        }

        Add(new PrintBlock(0, Table: 1), () => Row(OrderColumns, FontWeights.SemiBold, Ink, ["Total", string.Empty, string.Empty, Money(_plan.Money.Sales), Money(_plan.Money.Profit)]));
        Add(new PrintBlock(0), () => Caption($"Sales are with VAT. Profit is over each product's base cost, VAT out: a profit margin of {_plan.Money.MarginPercent:#,0.0}%."));
        if (_plan.Money.Note is { } note)
        {
            Add(new PrintBlock(0), () => Caption(note));
        }

        // The mixing sheet: each mix, then what goes into it, a batch's grams and all its batches'.
        Heading(2, "Mixing Sheet");
        Add(new PrintBlock(0, KeepWithNext: true, Table: 2, RepeatsOnContinuation: true), () => HeaderRow(MixColumns, "Mix", "Batches", "Per Batch", "Weight (g)"));
        foreach (var mix in _plan.Mixes)
        {
            Add(new PrintBlock(0, KeepWithNext: mix.Ingredients.Count > 0, Table: 2), () => MixRow(mix));
            for (var i = 0; i < mix.Ingredients.Count; i++)
            {
                var ingredient = mix.Ingredients[i];
                var isLast = i == mix.Ingredients.Count - 1;
                Add(new PrintBlock(0, Table: 2), () => Row(
                    MixColumns, FontWeights.Normal, Muted, [$"      {ingredient.Name}", string.Empty, Grams(ingredient.PerBatch), Grams(ingredient.Grams)], rule: isLast, size: 10.5));
            }
        }

        // The purchase requisition, with what it costs.
        Heading(3, "Purchase Requisition");
        Add(new PrintBlock(0, KeepWithNext: true, Table: 3, RepeatsOnContinuation: true), () => HeaderRow(RequisitionColumns, "Raw Material", "Needed", "Buy", "Cost", "Buy Cost"));
        foreach (var row in _plan.Sheet.Requisition)
        {
            Add(new PrintBlock(0, Table: 3), () => Row(
                RequisitionColumns, FontWeights.Normal, Ink, [row.Name, $"{Figure(row.Needed)} {row.Unit}", row.Buy is { } buy ? $"{buy.ToString("#,0", CultureInfo.CurrentCulture)} {row.BuyUnit}" : string.Empty, Money(row.Cost), Money(row.BuyCost)]));
        }

        Add(new PrintBlock(0, Table: 3), () => Row(RequisitionColumns, FontWeights.SemiBold, Ink, ["Total", string.Empty, string.Empty, Money(_plan.Sheet.TotalCost), Money(_plan.Sheet.TotalBuyCost)]));
        Add(new PrintBlock(0), () => Caption("Cost is what's needed, at buffered costs. Buy Cost is what the whole units to buy cost, at their brands' prices."));

        foreach (var planNote in _plan.Sheet.Notes)
        {
            Add(new PrintBlock(0), () => Caption(planNote));
        }
    }

    /// <summary>A part's heading, "Mixing Sheet", repeated as "Mixing Sheet (continued)" on a page its table runs on to.</summary>
    private void Heading(int table, string title) =>
        Add(new PrintBlock(0, KeepWithNext: true, Table: table, RepeatsOnContinuation: true), () => Stack(
            new Thickness(0, 12, 0, 4),
            Text(title, 14, Ink, FontWeights.SemiBold)));

    /// <summary>A mix's row: its name, then in small muted type the products it's for and what's spare, its batches and weight.</summary>
    private Border MixRow(SheetRow mix)
    {
        var name = Text(string.Empty, 11.5, Ink);
        name.Inlines.Add(new Run(mix.Name) { FontWeight = FontWeights.SemiBold });
        name.Inlines.Add(new Run($"   {mix.For}") { FontSize = 10, Foreground = Muted });
        if (mix.Spare.Length > 0)
        {
            name.Inlines.Add(new Run($" · Spare {mix.Spare}") { FontSize = 10, Foreground = Muted });
        }

        return Cells(MixColumns, [name, Right(mix.BatchesText, FontWeights.Normal, Ink, 11.5), Right(string.Empty, FontWeights.Normal, Ink, 11.5), Right(Grams(mix.Grams), FontWeights.Normal, Ink, 11.5)], rule: mix.Ingredients.Count == 0);
    }

    private Border HeaderRow(GridLength[] columns, params string[] cells) => Row(columns, FontWeights.SemiBold, Muted, cells);

    /// <summary>A table row: the first cell to the left, the figures after it to the right, ruled under unless <paramref name="rule"/> is false.</summary>
    private Border Row(GridLength[] columns, FontWeight weight, Brush brush, string[] cells, bool rule = true, double size = 11.5) =>
        Cells(columns, [Text(cells[0], size, brush, weight), .. cells.Skip(1).Select(c => Right(c, weight, brush, size))], rule);

    private Border Cells(GridLength[] columns, TextBlock[] cells, bool rule)
    {
        var row = new Grid { Margin = new Thickness(0, 2, 0, 2) };
        foreach (var width in columns)
        {
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        }

        for (var i = 0; i < cells.Length && i < columns.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            row.Children.Add(cells[i]);
        }

        return new Border { BorderBrush = Rule, BorderThickness = new Thickness(0, 0, 0, rule ? 0.5 : 0), Width = _size.Width, Child = row };
    }

    private static TextBlock Right(string text, FontWeight weight, Brush brush, double size)
    {
        var block = Text(text, size, brush, weight);
        block.TextAlignment = TextAlignment.Right;
        return block;
    }

    private static TextBlock Caption(string text)
    {
        var caption = Text(text, 10, Muted);
        caption.TextWrapping = TextWrapping.Wrap;
        caption.Margin = new Thickness(0, 4, 0, 0);
        return caption;
    }

    private static string Figure(decimal value) => value.ToString("#,0.##", CultureInfo.CurrentCulture);

    private static string Grams(decimal? grams) => grams is { } value ? value.ToString("#,0.#", CultureInfo.CurrentCulture) : string.Empty;

    private static string Money(decimal? amount) => amount is { } value ? value.ToString("#,0.00", CultureInfo.CurrentCulture) : string.Empty;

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

    private static TextBlock Text(string text, double size, Brush brush, FontWeight? weight = null) => new()
    {
        Text = text,
        FontFamily = Font,
        FontSize = size,
        Foreground = brush,
        FontWeight = weight ?? FontWeights.Normal,
        TextTrimming = TextTrimming.CharacterEllipsis,
        TextWrapping = TextWrapping.NoWrap,
    };
}
