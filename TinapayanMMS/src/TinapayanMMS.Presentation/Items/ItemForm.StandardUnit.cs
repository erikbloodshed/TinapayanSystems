using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Items;

/// <summary>What one of an item's figures is, as a change of standard unit converts it.</summary>
public enum ConvertedKind
{
    /// <summary>A quantity in standard units: multiplied, and refused unless it keeps at most 4 decimals.</summary>
    Quantity,

    /// <summary>How many standard units one of another unit is: multiplied, and refused unless it's still a factor as it's kept.</summary>
    Factor,

    /// <summary>A price per standard unit: divided, and rounded to 4 decimals, as every price rescaled is.</summary>
    Price,
}

/// <summary>
/// What a change of a saved item's standard unit asks (docs/adr/0044): how many of the new unit one of its saved
/// one is, with what the item's figures would become, so a pick of kg for g isn't taken as 1 = 1.
/// </summary>
/// <param name="Suggested">The answer the item's own units give, when the new unit is one of them; null otherwise.</param>
/// <param name="NetWeight">What one of the saved unit weighs (a weight unit, one of itself); null when it isn't known.</param>
/// <param name="ClearsDimensions">Whether the item has a length, width or height, which are of one of the saved unit.</param>
public sealed record StandardUnitQuestion(
    string ItemName, UnitOfMeasureDetail From, UnitOfMeasureDetail To, decimal? Suggested, IReadOnlyList<ConversionPreview> Rows,
    (decimal Value, WeightUnit Unit)? NetWeight = null, bool ClearsDimensions = false)
{
    public bool FromIsWeight => ItemForm.WeightUnitOf(From) is not null;

    public bool ToIsWeight => ItemForm.WeightUnitOf(To) is not null;

    /// <summary>What one of the new unit weighs: null when it's a weight itself, kept by it, or none is known.</summary>
    public (decimal Value, WeightUnit Unit)? NetWeightAfter(decimal perOld) => ToIsWeight ? null : MeasurementRules.NetWeightAfter(NetWeight, perOld);

    /// <summary>
    /// Why <paramref name="perOld"/> can't be taken: itself, kept as a factor is, or the first figure it wouldn't convert
    /// exactly; null when it can.
    /// </summary>
    public string? ProblemWith(decimal perOld) =>
        ConversionPreview.ProblemOfConversion(perOld, From, To)
        ?? (Rows.FirstOrDefault(r => !r.Fits(perOld)) is { } row ? ConversionPreview.Problem(row.Label, row.After(perOld), row.Kind, To.Abbreviation) : null);
}

/// <summary>One of the item's figures in its saved standard unit, as the question shows it with what it would be in the new.</summary>
public sealed record ConversionPreview(string Label, decimal Before, ConvertedKind Kind = ConvertedKind.Quantity)
{
    /// <summary>The figure in the new unit, one of the saved being <paramref name="perOld"/> of it.</summary>
    public decimal After(decimal perOld) => Kind == ConvertedKind.Price
        ? Math.Round(Before / perOld, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero)
        : Before * perOld;

    /// <summary>Whether it converts exactly: a price always does, rounded as every price rescaled is.</summary>
    public bool Fits(decimal perOld) => Fits(After(perOld), Kind);

    internal static bool Fits(decimal value, ConvertedKind kind) => kind switch
    {
        ConvertedKind.Factor => UnitConversionRules.FitsFactor(value),
        ConvertedKind.Quantity => UnitConversionRules.FitsQuantity(value),
        _ => true,
    };

    /// <summary>Why a conversion itself can't be kept, as the save would refuse it (UnitConversionRules.StoredConversion); null when it can.</summary>
    internal static string? ProblemOfConversion(decimal perOld, UnitOfMeasureDetail from, UnitOfMeasureDetail to) =>
        UnitConversionRules.FitsFactor(perOld) ? null
            : $"How many {to.Abbreviation} one {from.Abbreviation} is must be above 0, at most a million, with at most 6 decimals.";

    internal static string Problem(string label, decimal value, ConvertedKind kind, string unit) =>
        $"{label} would be {Shown(value)} {unit}: more than {(kind == ConvertedKind.Factor ? 6 : UnitConversionRules.Decimals)} decimals, "
        + "or more than is kept. Pick a unit it converts to exactly.";

    /// <summary>A figure with every decimal it has and none it hasn't: 0.01255, 25,000.</summary>
    public static string Shown(decimal value) =>
        (value / 1.000000000000000000000000000000000m).ToString("#,0.############", CultureInfo.CurrentCulture);
}

/// <summary>The Standard Unit picker on a saved item: the conversion asked, and the form's figures converted with it.</summary>
public sealed partial class ItemForm
{
    /// <summary>How many of a saved item's new standard unit one of its saved one is: null for Cancel.</summary>
    public Interaction<StandardUnitQuestion, decimal?> AskStandardUnitConversion { get; } = new();

    private decimal? _standardUnitConversion;

    /// <summary>
    /// How many of the unit picked one of the saved standard unit is, as asked: null while it's the saved one, or the item is
    /// new. Kept while the box is rubbed out, as the form's figures are still in the unit picked last.
    /// </summary>
    public decimal? StandardUnitConversion { get => _standardUnitConversion; private set => RaiseAndSetIfChanged(ref _standardUnitConversion, value); }

    /// <summary>What the save says of the change of standard unit: the saved unit it's from, and the conversion asked.</summary>
    private UnitConversionAnswer? ConversionToSend =>
        StandardUnitConversion is { } perOld && _saved is { } saved ? new UnitConversionAnswer(saved.StandardUnitId, perOld) : null;

    /// <summary>
    /// The user picks a standard unit. On a saved item, any unit but the saved one asks how many of it one of the saved unit
    /// is; the saved one again asks nothing. The pick is then taken, the factors, the reorder figures, the packs, the
    /// prices per standard unit and the net weight converted with it, its dimensions cleared (the saved unit's own back for
    /// the saved unit), as one undo step, unless one of the figures wouldn't convert exactly. Cancel
    /// leaves the unit as it was, and so does the item being read again while the question is open. A new item takes the
    /// pick as it is, as does the box rubbed out.
    /// </summary>
    public Task PickStandardUnitAsync(UnitOfMeasureDetail? unit) => RunSafelyAsync(async () =>
    {
        if (unit?.Id == StandardUnit?.Id)
        {
            return;
        }

        var savedItem = _saved is { } item && item.Id == EditingId && EditingId != 0 ? item : null;
        if (unit is null || savedItem is null || UnitOf(savedItem.StandardUnitId) is not { } saved)
        {
            AsUndoStep(() => StandardUnit = unit);
            return;
        }

        var was = StandardUnitConversion ?? 1m;
        var now = 1m;
        if (unit.Id != saved.Id)
        {
            var version = FormVersion;
            var answer = await AskStandardUnitConversion.Handle(QuestionFor(savedItem, saved, unit, was));
            if (!ReferenceEquals(_saved, savedItem) || FormVersion != version)
            {
                // Read again under the question (a save on another PC): the answer was to figures the form no longer shows.
                RaisePropertyChanged(nameof(StandardUnit));
                ErrorMessage = $"{savedItem.Name} was read again while the question was open, as it was saved since. Pick its standard unit again.";
                return;
            }

            if (answer is not { } typed)
            {
                RaisePropertyChanged(nameof(StandardUnit));
                return;
            }

            now = typed;
        }

        if (((unit.Id == saved.Id ? null : ConversionPreview.ProblemOfConversion(now, saved, unit)) ?? ProblemConverting(was, now, unit)) is { } problem)
        {
            RaisePropertyChanged(nameof(StandardUnit));
            ErrorMessage = problem;
            return;
        }

        // What one of the unit weighs goes with it (the measurements are of one standard unit), its dimensions don't; the
        // saved unit again has its own back.
        var measured = unit.Id == saved.Id ? savedItem.Measurements ?? ItemMeasurements.None
            : new StandardUnitQuestion(string.Empty, saved, unit, null, [], OneSavedWeighs(saved, was)).NetWeightAfter(now) is { } weight
                ? new ItemMeasurements { NetWeight = weight.Value, NetWeightUnit = weight.Unit }
                : ItemMeasurements.None;
        AsUndoStep(() =>
        {
            StandardUnit = unit;
            Measurements = measured;
            ConvertFigures(savedItem, was, now);
            StandardUnitConversion = unit.Id == saved.Id ? null : now;
        });
    });

    // Why the form's figures wouldn't all convert exactly, from one conversion of the saved unit to another; null when they would.
    private string? ProblemConverting(decimal was, decimal now, UnitOfMeasureDetail unit)
    {
        foreach (var (label, value, kind) in Figures())
        {
            if (!ConversionPreview.Fits(value * now / was, kind))
            {
                return ConversionPreview.Problem(label, value * now / was, kind, unit.Abbreviation);
            }
        }

        return null;
    }

    // The question, each figure as it is in the saved unit: what the form shows, less the conversion picked before.
    private StandardUnitQuestion QuestionFor(ItemDetail savedItem, UnitOfMeasureDetail saved, UnitOfMeasureDetail to, decimal was)
    {
        var rows = new List<ConversionPreview>();
        if (ItemStock.Total != 0m)
        {
            rows.Add(new("On hand", ItemStock.Total));
        }

        rows.AddRange(Figures().Select(f => new ConversionPreview(f.Label, f.Kind == ConvertedKind.Price ? f.Value : f.Value / was, f.Kind)));
        foreach (var row in Suppliers.Where(r => PricedPerStandardUnit(savedItem, r)))
        {
            rows.Add(new($"{SupplierName(row)}'s last price, per {saved.Abbreviation}", PriceInSavedUnit(savedItem, row, was), ConvertedKind.Price));
        }

        return new(UnsavedChangesName, saved, to, SuggestedFor(to, was), rows, OneSavedWeighs(saved, was), Measurements is { Length: not null } or { Width: not null } or { Height: not null });
    }

    /// <summary>The weight a unit is, when it's one (g, kg), by its abbreviation or its name.</summary>
    internal static WeightUnit? WeightUnitOf(UnitOfMeasureDetail unit) => MeasurementRules.WeightUnitOf(unit.Abbreviation) ?? MeasurementRules.WeightUnitOf(unit.Name);

    // What one of the saved unit weighs, from what one of the unit the form shows does (one of the saved being `was` of
    // it): one of itself for a weight, else the net weight typed for it; null when neither.
    private (decimal Value, WeightUnit Unit)? OneSavedWeighs(UnitOfMeasureDetail saved, decimal was) =>
        WeightUnitOf(saved) is { } savedWeight ? (1m, savedWeight)
        : StandardUnit is { } shown && WeightUnitOf(shown) is { } shownWeight ? (was, shownWeight)
        : Measurements.NetWeight is { } net ? (net * was, Measurements.NetWeightUnit)
        : null;

    // The figures the form keeps in the standard unit, as it shows them: each unit's factor, the reorder figures, each pack.
    private IEnumerable<(string Label, decimal Value, ConvertedKind Kind)> Figures()
    {
        if (PurchasingUnit is { } bought && PurchasingFactor is { } boughtFactor)
        {
            yield return ($"One {bought.Name} (bought in)", boughtFactor, ConvertedKind.Factor);
        }

        if (IssuingUnit is { } issued && IssuingFactor is { } issuedFactor)
        {
            yield return ($"One {issued.Name} (issued in)", issuedFactor, ConvertedKind.Factor);
        }

        if (ReorderPoint is { } point)
        {
            yield return ("Reorder point", point, ConvertedKind.Quantity);
        }

        if (ReorderQuantity is { } quantity)
        {
            yield return ("Reorder quantity", quantity, ConvertedKind.Quantity);
        }

        foreach (var row in Suppliers.Where(r => r.PackUnit is not null && r.PackFactor is not null))
        {
            yield return ($"One {row.PackUnit!.Name} from {SupplierName(row)}", row.PackFactor!.Value, ConvertedKind.Factor);
        }
    }

    private static string SupplierName(CatalogRow row) => row.Supplier?.Name ?? "a supplier";

    // A supplier's last price is per their pack, else per the unit the item's bought in, else per its standard unit
    // (ItemRepository.SetLastPriceAsync): only the last changes with the standard unit. As it was saved, as the save converts
    // it (StandardUnitConversion): a purchasing unit picked since doesn't make a price saved per kg one per sack.
    private static bool PricedPerStandardUnit(ItemDetail savedItem, CatalogRow row) =>
        row is { PackUnit: null, LastPrice: not null } && savedItem.PurchasingUnitId is null;

    // A price per the unit the form shows, per the saved unit: the saved price itself while the form still shows it as it
    // was converted, so going back to the saved unit gives back what was saved, not that rounded twice.
    private static decimal PriceInSavedUnit(ItemDetail savedItem, CatalogRow row, decimal was) =>
        savedItem.Suppliers.FirstOrDefault(s => s.SupplierId == row.Supplier?.Id && s.PackUnitId is null)?.LastPrice is { } savedPrice
        && Math.Round(savedPrice / was, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero) == row.LastPrice
            ? savedPrice
            : row.LastPrice!.Value * was;

    // One of the saved unit in the new, when the new is one of the item's units and says so exactly: 0.04 for a sack of 25 kg.
    private decimal? SuggestedFor(UnitOfMeasureDetail to, decimal was)
    {
        var factor = to.Id == PurchasingUnit?.Id ? PurchasingFactor
            : to.Id == IssuingUnit?.Id ? IssuingFactor
            : Suppliers.FirstOrDefault(r => r.PackUnit?.Id == to.Id)?.PackFactor;
        return factor is > 0m && was / factor.Value is var suggested && decimal.Round(suggested, 6, MidpointRounding.AwayFromZero) == suggested ? suggested : null;
    }

    // The figures kept in the standard unit, from one conversion of the saved unit to another: each exact, as the pick
    // checked, but the prices per standard unit, rounded as every price rescaled is.
    private void ConvertFigures(ItemDetail savedItem, decimal was, decimal now)
    {
        foreach (var row in Suppliers.Where(r => PricedPerStandardUnit(savedItem, r)))
        {
            row.LastPrice = Math.Round(PriceInSavedUnit(savedItem, row, was) / now, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
        }

        PurchasingFactor = Converted(PurchasingFactor, was, now, 6);
        IssuingFactor = Converted(IssuingFactor, was, now, 6);
        ReorderPoint = Converted(ReorderPoint, was, now, UnitConversionRules.Decimals);
        ReorderQuantity = Converted(ReorderQuantity, was, now, UnitConversionRules.Decimals);
        foreach (var row in Suppliers)
        {
            row.PackFactor = Converted(row.PackFactor, was, now, 6);
        }
    }

    private static decimal? Converted(decimal? value, decimal was, decimal now, int decimals) =>
        value is { } v ? Math.Round(v * now / was, decimals, MidpointRounding.AwayFromZero) : null;
}
