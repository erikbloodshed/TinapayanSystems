using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;
using TinapayanRMS.Presentation.Shared;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// One brand price, by what the user typed: who it's from, its pack and what the pack holds, and its price. The base units
/// the pack holds aren't carried: they're worked out from the contents.
/// </summary>
public readonly record struct BrandPriceSnapshot(
    int? SupplierId, string? Brand, int? PackKey, decimal? ContentsQuantity, int? ContentsUnitKey, decimal? Price, MmsMatch? Mms = null)
{
    /// <summary>A saved brand price, as its row shows it.</summary>
    public static BrandPriceSnapshot Of(RawMaterialBrandPrice saved) => new(
        saved.SupplierId, saved.Brand, saved.PackUnitId ?? PurchaseUnitChoice.BaseUnitKey, saved.ContentsQuantity, saved.ContentsUnitId ?? PurchaseUnitChoice.BaseUnitKey,
        saved.Price, MmsMatch.Of(saved));
}

/// <summary>
/// The Raw Materials screen's editable state at one instant: everything one undo step puts back.
///
/// Two things are deliberately absent. The **price history** is a log rather than part of the form, and its Delete
/// writes to the database on the spot — undoing that would mean putting a row back, not restoring unsaved state.
/// The **usage example** is a calculator whose result belongs to the inputs it was worked out from; nothing about
/// it is saved, so an undo has no business moving it.
/// </summary>
public sealed record RawMaterialFormSnapshot : IFormSnapshot<RawMaterialFormSnapshot>
{
    public required int EditingId { get; init; }
    public required string Name { get; init; }
    public required RawMaterialType Type { get; init; }
    public required int? CategoryId { get; init; }
    public required RawMaterialSource Source { get; init; }
    public required bool CanChangeTypeAndSource { get; init; }

    public required int? BaseUnitId { get; init; }
    public required decimal? WeightLossPercent { get; init; }
    public required int? SubRecipeId { get; init; }

    public required int? LinkedToId { get; init; }
    public required decimal? WeightSharePercent { get; init; }
    public required decimal? CostSharePercent { get; init; }

    public required decimal? CostBufferPercent { get; init; }
    public required decimal? TargetCostBufferPercent { get; init; }
    public required string? PreferredBrand { get; init; }
    public required int? PreferredSupplierId { get; init; }
    public required decimal? BufferedCost { get; init; }
    /// <summary>The unit the buffered cost is shown in (Per), compared by its key (unit of measure and size), so a rename isn't an edit.</summary>
    public required MeasureChoice? BufferedCostUnit { get; init; }

    public required IReadOnlyList<BrandPriceSnapshot> BrandPrices { get; init; }
    /// <summary>A made ingredient's add-ins. Its sub-recipe's lines aren't the form's: they follow <see cref="SubRecipeId"/>.</summary>
    public required IReadOnlyList<IngredientLineSnapshot> AddIns { get; init; }

    /// <summary>
    /// True when two snapshots would look the same to the user. Written out rather than left to the record's own
    /// equality, which compares the list members by reference.
    /// </summary>
    public bool ShowsSameAs(RawMaterialFormSnapshot other) =>
        EditingId == other.EditingId
        && Name == other.Name
        && Type == other.Type
        && CategoryId == other.CategoryId
        && Source == other.Source
        && CanChangeTypeAndSource == other.CanChangeTypeAndSource
        && BaseUnitId == other.BaseUnitId
        && WeightLossPercent == other.WeightLossPercent
        && SubRecipeId == other.SubRecipeId
        && LinkedToId == other.LinkedToId
        && WeightSharePercent == other.WeightSharePercent
        && CostSharePercent == other.CostSharePercent
        && CostBufferPercent == other.CostBufferPercent
        && TargetCostBufferPercent == other.TargetCostBufferPercent
        && PreferredBrand == other.PreferredBrand
        && PreferredSupplierId == other.PreferredSupplierId
        && BufferedCost == other.BufferedCost
        && BufferedCostUnit?.Key == other.BufferedCostUnit?.Key
        && BrandPrices.SequenceEqual(other.BrandPrices)
        && AddIns.SequenceEqual(other.AddIns);

    /// <summary>
    /// True when two snapshots would be saved the same, which is what the Save button is enabled by. It's
    /// <see cref="ShowsSameAs"/> bar the unit the buffered cost is shown in (the Purchase Cost Setup's Per), which no
    /// Save writes: the buffered cost is kept per base unit whatever unit it's shown in. A unit picked there is still an
    /// undo step.
    /// </summary>
    public bool SavesSameAs(RawMaterialFormSnapshot other) =>
        (this with { BufferedCostUnit = other.BufferedCostUnit }).ShowsSameAs(other);
}
