using System.Globalization;
using ReactiveUI;
using TinapayanPreweigh.ApplicationCore.Planning;

namespace TinapayanPreweigh.UI.ViewModels;

/// <summary>
/// A line of the Plan screen's table (RMS's PlanLineRow): a product and how many of its sellable units to make, which can be
/// typed over; what it sells for and earns; and once it's baked, what was made and left over.
/// </summary>
/// <param name="piecesPerUnit">Pieces in one sellable unit; 0 for a composite, which is one of itself, so shows none.</param>
public sealed class PlanLineRow(int productId, string productName, decimal units, int piecesPerUnit, Action changed) : ReactiveObject
{
    public int ProductId { get; } = productId;

    public string ProductName { get; } = productName;

    /// <summary>"160 pcs" for 20 boxes of 8; blank for a composite, or with no units.</summary>
    public string PiecesText => piecesPerUnit > 0 && Units > 0m
        ? string.Create(CultureInfo.CurrentCulture, $"{Units * piecesPerUnit:#,0.##} pcs")
        : string.Empty;

    private decimal _units = units;
    /// <summary>Sellable units to make: pieces, or boxes for a product sold by the box. An edit works the plan out again.</summary>
    public decimal Units
    {
        get => _units;
        set
        {
            if (_units != value)
            {
                this.RaiseAndSetIfChanged(ref _units, value);
                this.RaisePropertyChanged(nameof(PiecesText));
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
            if (_madeUnits != value)
            {
                this.RaiseAndSetIfChanged(ref _madeUnits, value);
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
            if (_leftoverUnits != value)
            {
                this.RaiseAndSetIfChanged(ref _leftoverUnits, value);
                changed();
            }
        }
    }

    private PlanSales? _salesFigures;
    /// <summary>What the units sell for and earn, worked out with the plan (PlanSheetBuilder.MoneyOf); null with no costing.</summary>
    public PlanSales? SalesFigures
    {
        get => _salesFigures;
        set
        {
            this.RaiseAndSetIfChanged(ref _salesFigures, value);
            this.RaisePropertyChanged(nameof(Sales));
            this.RaisePropertyChanged(nameof(Profit));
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

/// <summary>What Weigh this plan hands the Prepare screen: the plan worked out, what it's called, and its day.</summary>
public sealed record PlanToWeigh(PlanSheet Sheet, string Description, DateOnly? MakeOn)
{
    /// <summary>"Ube Roll × 40, Pandesal × 300": a plan by its products, for one that isn't saved.</summary>
    public static string DescriptionOf(IEnumerable<PlanLineRow> lines) =>
        string.Join(", ", lines.Select(l => string.Create(CultureInfo.CurrentCulture, $"{l.ProductName} × {l.Units:#,0.##}")));
}
