using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.Presentation.Shared;

namespace TinapayanBMS.Presentation.Plan;

/// <summary>
/// A line of a plan's table (RMS's PlanLineRow): a product and how many of its sellable units to make, which can be typed
/// over; what it sells for and earns; and once it's baked, what was made and left over. A typed change tells the form
/// (<paramref name="changed"/>), which works the plan out again: what follows the write.
/// </summary>
/// <param name="piecesPerUnit">Pieces in one sellable unit; 0 for a composite, which is one of itself, so shows none.</param>
public sealed class PlanLineRow(int productId, string productName, decimal units, int piecesPerUnit, Action changed) : ObservableState
{
    public int ProductId { get; } = productId;

    public string ProductName { get; } = productName;

    /// <summary>"160 pcs" for 20 boxes of 8; blank for a composite, or with no units.</summary>
    public string PiecesText => piecesPerUnit > 0 && Units > 0m
        ? string.Create(CultureInfo.CurrentCulture, $"{Units * piecesPerUnit:#,0.##} pcs")
        : string.Empty;

    private decimal _units = units;

    /// <summary>Sellable units to make: pieces, or boxes for a product sold by the box.</summary>
    public decimal Units
    {
        get => _units;
        set
        {
            if (RaiseAndSetIfChanged(ref _units, value))
            {
                RaisePropertyChanged(nameof(PiecesText));
                changed();
            }
        }
    }

    private decimal? _madeUnits;

    /// <summary>The sellable units actually made, typed once the plan's been baked; null until then.</summary>
    public decimal? MadeUnits
    {
        get => _madeUnits;
        set
        {
            if (RaiseAndSetIfChanged(ref _madeUnits, value))
            {
                changed();
            }
        }
    }

    private decimal? _leftoverUnits;

    /// <summary>Of <see cref="MadeUnits"/>, the units left over unsold; null when not recorded.</summary>
    public decimal? LeftoverUnits
    {
        get => _leftoverUnits;
        set
        {
            if (RaiseAndSetIfChanged(ref _leftoverUnits, value))
            {
                changed();
            }
        }
    }


    private string _shift = string.Empty;

    /// <summary>On a Production Schedule: the shift it's made in.</summary>
    public string Shift
    {
        get => _shift;
        set
        {
            if (RaiseAndSetIfChanged(ref _shift, value ?? string.Empty))
            {
                changed();
            }
        }
    }

    private string _lineOrOven = string.Empty;

    /// <summary>On a Production Schedule: the line or oven it's made on.</summary>
    public string LineOrOven
    {
        get => _lineOrOven;
        set
        {
            if (RaiseAndSetIfChanged(ref _lineOrOven, value ?? string.Empty))
            {
                changed();
            }
        }
    }

    /// <summary>Sets the shift and line or oven as read, telling no one: a plan put into the form.</summary>
    internal void TakeSchedule(string? shift, string? lineOrOven)
    {
        _shift = shift ?? string.Empty;
        _lineOrOven = lineOrOven ?? string.Empty;
    }
    /// <summary>Sets what was made and left over as read, telling no one: a plan put into the form.</summary>
    internal void TakeResults(decimal? made, decimal? leftover)
    {
        _madeUnits = made;
        _leftoverUnits = leftover;
    }

    private PlanSales? _salesFigures;

    /// <summary>What the units sell for and earn, worked out with the plan (PlanSheetBuilder.MoneyOf); null with no costing.</summary>
    public PlanSales? SalesFigures
    {
        get => _salesFigures;
        internal set
        {
            if (RaiseAndSetIfChanged(ref _salesFigures, value))
            {
                RaisePropertyChanged(nameof(Sales));
                RaisePropertyChanged(nameof(Profit));
            }
        }
    }

    /// <summary>What the units sell for, with VAT.</summary>
    public decimal? Sales => SalesFigures?.Sales;

    /// <summary>What they earn over their base cost, VAT out.</summary>
    public decimal? Profit => SalesFigures?.Profit;
}

/// <summary>
/// A row of the mixing sheet, as RMS's Mixing Sheet shows it: a mix to make in its batches and the products it's for; or a
/// made ingredient to prepare for them, with no batches.
/// </summary>
/// <param name="Batches">Batches to make; null for a made ingredient, prepared to the gram.</param>
/// <param name="Grams">What the batches weigh, or the made ingredient's grams.</param>
/// <param name="Ingredients">What goes into it, shown under the row when it's opened.</param>
public sealed record SheetRow(string Name, string For, decimal? Batches, decimal Grams, string Spare, IReadOnlyList<SheetIngredientRow> Ingredients)
{
    public const string MadeIngredientFor = "Made ingredient, for the mixes above";

    /// <summary>"2 batches", "1½ batches": as the kitchen says them; blank for a made ingredient.</summary>
    public string BatchesText => Batches is { } batches ? BatchText.Of(batches) : string.Empty;

    public static SheetRow Of(SheetMix mix) => new(
        mix.Name,
        mix.For,
        mix.Batches,
        mix.BatchWeight * mix.Batches,
        mix.Spare,
        [.. mix.LinesPerBatch.Select(l => new SheetIngredientRow(l.Ingredient, l.Grams, l.Grams * mix.Batches))]);

    public static SheetRow Of(SheetPrepared prepared) => new(
        prepared.Name,
        MadeIngredientFor,
        null,
        prepared.Grams,
        string.Empty,
        [.. prepared.Lines.Select(l => new SheetIngredientRow(l.Ingredient, null, l.Grams))]);
}

/// <summary>An ingredient of a mix, or of a made ingredient to prepare.</summary>
/// <param name="PerBatch">Its grams in one batch; null for a made ingredient's, which is prepared to the gram.</param>
/// <param name="Grams">Its grams in all the batches, or in the made ingredient to prepare.</param>
public sealed record SheetIngredientRow(string Name, decimal? PerBatch, decimal Grams);

/// <summary>What Weigh this Plan hands the Prepare screen: the plan worked out, what it's called, and its day.</summary>
public sealed record PlanToWeigh(PlanSheet Sheet, string Description, DateOnly? MakeOn)
{
    /// <summary>"Ube Roll × 40, Pandesal × 300": a plan by its products, for one that isn't saved as it is.</summary>
    public static string DescriptionOf(IEnumerable<PlanLineRow> lines) =>
        string.Join(", ", lines.Select(l => string.Create(CultureInfo.CurrentCulture, $"{l.ProductName} × {l.Units:#,0.##}")));
}

/// <summary>A product on the plan's printout: its units, pieces, and what it sells for and earns.</summary>
public sealed record PlanPrintLine(string Product, decimal Units, string Pieces, decimal? Sales, decimal? Profit);

/// <summary>
/// A plan on paper, as its tables show it when Print is pressed: what to make, the mixing sheet, the purchase requisition
/// and the notes.
/// </summary>
/// <param name="Name">The saved plan's name; null for one not saved.</param>
public sealed record PlanPrintout(
    string? Name,
    DateOnly? MakeOn,
    bool HalfBatches,
    IReadOnlyList<PlanPrintLine> Orders,
    IReadOnlyList<SheetRow> Mixes,
    PlanSheet Sheet,
    PlanMoney Money,
    DateTime PrintedAt)
{
    /// <summary>"Saturday · Sat 7 Nov 2026", "Production Plan" for a plan not saved.</summary>
    public string Title => (Name ?? "Production Plan")
        + (MakeOn is { } day ? " · " + day.ToString("ddd d MMM yyyy", CultureInfo.CurrentCulture) : string.Empty);
}

/// <summary>An accepted order a Production Schedule is made from, as its Orders table shows it.</summary>
/// <param name="Needed">"Sat 5 Dec 2026, 8:00 AM".</param>
public sealed record PlanOrderRow(int Id, string OrderNumber, string Store, string? Customer, string Needed, TimeOnly? NeededAt, decimal Units, string Products, IReadOnlyList<int> ProductIds);

/// <summary>A line of a Production Schedule on paper: a product, how many, for whom, when, and where it's made.</summary>
/// <param name="Orders">The orders it serves: "SO-12, R-4".</param>
/// <param name="ReadyBy">The earliest pickup or delivery time among them; blank with none.</param>
/// <param name="Recipe">Its recipe version in RMS: "v3, 28 Nov 2026"; blank before RMS has one.</param>
public sealed record SchedulePrintLine(string Product, decimal Units, string Orders, string ReadyBy, string Shift, string LineOrOven, string Recipe = "");

/// <summary>A mix on a Production Schedule on paper: its batches, the extra output rounding up gives, and its allergens.</summary>
/// <param name="Allergens">The allergens in it: "Milk, Wheat"; blank for none. The plain mixes come first, as their Batch Sheets do.</param>
public sealed record ScheduleMixLine(string Mix, decimal Batches, string For, string Extra, string Allergens = "");

/// <summary>
/// A Production Schedule on paper (SOP-PRD-001, section 5): its number, revision and date; the orders it covers; for each
/// product, the orders it serves, how many, when they're needed, the shift and the line or oven; the mixes and their whole
/// batches with the extra output; the recipes as of the last sync; and who prepared and approved it.
/// </summary>
public sealed record SchedulePrintout(
    string Number,
    int Revision,
    string Name,
    DateOnly? MakeOn,
    IReadOnlyList<PlanOrderRow> Orders,
    IReadOnlyList<SchedulePrintLine> Lines,
    IReadOnlyList<ScheduleMixLine> Mixes,
    DateTime? RecipesAsOf,
    string? PreparedBy,
    string? ApprovedBy,
    DateTime? ApprovedAt,
    DateTime PrintedAt);
