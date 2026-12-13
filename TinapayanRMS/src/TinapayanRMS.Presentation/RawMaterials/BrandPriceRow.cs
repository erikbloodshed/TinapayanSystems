using Tinapayan.Shared.Presentation.Screens;
using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;
using TinapayanRMS.Domain.Enums;

namespace TinapayanRMS.Presentation.RawMaterials;

/// <summary>
/// A unit the Purchase Cost Setup grid's Pack and Contents cells offer, and the Buffered Cost's Per: the material's base
/// unit (<see cref="Key"/> 0), or a unit of measure by its id.
/// </summary>
public sealed record PurchaseUnitChoice(int Key, string Name, string Abbreviation)
{
    /// <summary>The base unit's key: it has no unit of measure row of its own for an ingredient (the gram).</summary>
    public const int BaseUnitKey = 0;
}

/// <summary>
/// One row of the Purchase Cost Setup grid, which is typed into directly: who it's bought from, the pack it's bought in
/// (<see cref="PackKey"/>), what one pack holds (<see cref="ContentsQuantity"/> of <see cref="ContentsUnitKey"/>: 20 kg),
/// and its price. The size is the row's own, so two rows can buy the same material in cases of 20 and of 25 kg. A pack of
/// the base unit holds one base unit, and a pack that's a standard unit of the base unit's kind (a kilogram of an
/// ingredient) holds one of itself: their contents can't be typed. A row can be half filled in; Save checks them all first.
/// </summary>
public sealed class BrandPriceRow : ObservableRow
{
    private readonly IBrandPriceRowHost _host;

    /// <summary>A row that follows the screen's units and buffer, even while it's still the grid's add row.</summary>
    public BrandPriceRow(IBrandPriceRowHost host)
    {
        _host = host;
    }

    /// <summary>
    /// A row as saved or as an undo step kept it, its fields set as they were, without the picks' defaults. A pack that
    /// holds one of itself (the base unit, a kilogram) keeps no contents of its own, as a new row's doesn't: that 1 was
    /// never typed, and kept, a per-gram price turned into a sack would be a sack of 1 g that Save took.
    /// </summary>
    public BrandPriceRow(IBrandPriceRowHost host, BrandPriceSnapshot saved)
        : this(host)
    {
        _supplierId = saved.SupplierId;
        _brand = saved.Brand;
        _packKey = saved.PackKey;
        var holdsOneOfItself = saved.PackKey is { } pack && (pack == PurchaseUnitChoice.BaseUnitKey || saved.ContentsUnitKey == pack);
        if (!holdsOneOfItself)
        {
            _contentsQuantity = saved.ContentsQuantity;
            _contentsUnitKey = saved.ContentsUnitKey;
        }

        _price = saved.Price;
        _mms = saved.Mms;
    }

    /// <summary>The row as an undo step keeps it.</summary>
    public BrandPriceSnapshot Snapshot() => new(SupplierId, Brand, PackKey, ContentsQuantity, ContentsUnitKey, Price, Mms);

    /// <summary>Whether nothing has been typed into it, so Save leaves it out.</summary>
    public bool IsBlank => SupplierId is null && string.IsNullOrWhiteSpace(Brand) && PackKey is null && Price is null && Mms is null;

    /// <summary>The row as Save sends it, once its pack, contents and price are checked.</summary>
    public BrandPriceEntry ToEntry() => new(
        SupplierId,
        RawMaterialRules.NormalizeBrand(Brand),
        PackKey == PurchaseUnitChoice.BaseUnitKey ? null : PackKey,
        ContentsQuantity!.Value,
        ContentsUnitKey is PurchaseUnitChoice.BaseUnitKey or null ? null : ContentsUnitKey,
        Price!.Value,
        Mms);

    /// <summary>
    /// The new material's base unit was changed from <paramref name="before"/>: a match's size is in the new one when it converts, and
    /// the match goes when it doesn't, as what it was is of the old.
    /// </summary>
    public void RebaseMatch(UnitOfMeasure? before, RawMaterialType type, UnitOfMeasure? baseUnit)
    {
        if (Mms is { } match)
        {
            Mms = MmsPriceRules.Rebased(match, before, type, baseUnit) is { } size ? match with { UnitSize = size } : null;
        }
    }

    private MmsMatch? _mms;
    /// <summary>The item of TinapayanMMS's it's matched to (MmsMatchState); null for none.</summary>
    public MmsMatch? Mms
    {
        get => _mms;
        set => RaiseAndSetIfChanged(ref _mms, value);
    }

    private int? _supplierId;
    /// <summary>Optional: who it's bought from, one of Settings → Suppliers (a Supplier's id).</summary>
    public int? SupplierId
    {
        get => _supplierId;
        set => RaiseAndSetIfChanged(ref _supplierId, value);
    }

    /// <summary>What the row's Supplier cell picks with, and names its supplier by: its form's.</summary>
    public BrandPriceSupplierPicker SupplierPicker => _host.SupplierPicker;

    private string? _brand;
    /// <summary>Optional: a material bought in one brand needn't name it.</summary>
    public string? Brand
    {
        get => _brand;
        set => RaiseAndSetIfChanged(ref _brand, value);
    }

    private int? _packKey;
    /// <summary>
    /// The pack picked (a <see cref="PurchaseUnitChoice.Key"/>); null until one is. Picking one whose contents are typed
    /// starts them in the largest unit they can be (kg for an ingredient) when none was picked yet. Contents typed for
    /// one pack come back when it's picked again after a fixed one.
    /// </summary>
    public int? PackKey
    {
        get => _packKey;
        set
        {
            if (value == _packKey)
            {
                return;
            }

            _packKey = value;
            if (value is not null && _contentsUnitKey is null)
            {
                _contentsUnitKey = _host.DefaultContentsUnitKey;
            }

            RaisePropertyChanged();
            Refresh();
        }
    }

    private decimal? _contentsQuantity;
    /// <summary>How many of <see cref="ContentsUnitKey"/>'s unit one pack holds: 1 for a pack whose contents are fixed.</summary>
    public decimal? ContentsQuantity
    {
        get => IsContentsFixed ? 1m : _contentsQuantity;
        set
        {
            if (IsContentsFixed || value == _contentsQuantity)
            {
                return;
            }

            _contentsQuantity = value;
            RaisePropertyChanged();
            RaisePrices();
        }
    }

    private int? _contentsUnitKey;
    /// <summary>
    /// The unit the contents are in (a <see cref="PurchaseUnitChoice.Key"/>): the base unit, or a standard unit of its kind.
    /// The pack itself for a standard pack, and the base unit for a pack of the base unit.
    /// </summary>
    public int? ContentsUnitKey
    {
        get => PackKey switch
        {
            PurchaseUnitChoice.BaseUnitKey => PurchaseUnitChoice.BaseUnitKey,
            { } key when _host.BaseUnitsOf(key) is not null => key,
            _ => _contentsUnitKey,
        };
        set
        {
            if (IsContentsFixed || value == _contentsUnitKey)
            {
                return;
            }

            _contentsUnitKey = value;
            RaisePropertyChanged();
            RaisePrices();
        }
    }

    /// <summary>Whether the contents follow the pack rather than being typed: a pack of the base unit, or a standard unit's.</summary>
    public bool IsContentsFixed =>
        PackKey is PurchaseUnitChoice.BaseUnitKey || (PackKey is { } key && _host.BaseUnitsOf(key) is not null);

    private decimal? _price;
    /// <summary>The price of one pack: one sack, one case.</summary>
    public decimal? Price
    {
        get => _price;
        set
        {
            RaiseAndSetIfChanged(ref _price, value);
            RaisePrices();
        }
    }

    /// <summary>
    /// How many base units one pack holds, worked out from its contents: 20,000 for a 20 kg case of an ingredient. Empty
    /// until there's a pack and contents above 0 in a unit that converts to the base unit.
    /// </summary>
    public decimal? Quantity =>
        PackKey is null || ContentsQuantity is not > 0 || ContentsUnitKey is not { } unitKey
            ? null
            : unitKey == PurchaseUnitChoice.BaseUnitKey ? ContentsQuantity
            : _host.BaseUnitsOf(unitKey) is { } size ? ContentsQuantity * size
            : null;

    /// <summary>
    /// How far the material's buffered cost is over this brand's price, in percent: the buffered cost for one pack, less the
    /// price, over the price. ₱976.50 a sack over ₱930 is 5%; a cheaper brand's is higher. Empty until the material has a
    /// buffered cost (or a price for Save to work one out from), and until the row has a price and a size.
    /// </summary>
    public decimal? BufferPercent =>
        _host.BufferedCostPerBaseUnit is { } buffered && Quantity is > 0 && Price is > 0
            ? RawMaterialRules.CostBufferPercentOf(Price.Value, buffered * Quantity.Value)
            : null;

    /// <summary>
    /// What the price comes to per base unit, once there's a price and a size: the grid's Unit Price, so packs of different
    /// sizes can be compared. ₱900 a case of 600 is ₱1.50 a piece.
    /// </summary>
    public decimal? CostPerBaseUnit =>
        Price is > 0 && Quantity is > 0 ? UnitConversionRules.CostPerBaseUnit(Price.Value, Quantity) : null;

    /// <summary>Shows the screen's current units and buffered cost: after the type or base unit changes, or the buffered cost.</summary>
    public void Refresh()
    {
        RaisePropertyChanged(nameof(ContentsQuantity));
        RaisePropertyChanged(nameof(ContentsUnitKey));
        RaisePropertyChanged(nameof(IsContentsFixed));
        RaisePrices();
    }

    /// <summary>Shows the screen's current buffered cost, which moves with the prices while Save is still to work it out.</summary>
    public void RefreshBufferPercent() => RaisePropertyChanged(nameof(BufferPercent));

    private void RaisePrices()
    {
        RaisePropertyChanged(nameof(Quantity));
        RaisePropertyChanged(nameof(CostPerBaseUnit));
        RaisePropertyChanged(nameof(BufferPercent));
    }
}

/// <summary>What a <see cref="BrandPriceRow"/> needs from the screen it's on.</summary>
public interface IBrandPriceRowHost
{
    /// <summary>
    /// How many base units one of the unit of measure <paramref name="unitOfMeasureId"/> holds when it's a standard unit of
    /// the base unit's kind (StandardUnitRules: 1,000 for a kilogram of an ingredient); null for any other.
    /// </summary>
    decimal? BaseUnitsOf(int unitOfMeasureId);

    /// <summary>The contents unit a new pack starts in: the largest standard unit of the base unit's kind, else the base unit.</summary>
    int DefaultContentsUnitKey { get; }

    /// <summary>
    /// The form's fixed buffered cost per base unit, or while it has none, what Save will work out from the dearest
    /// brand and the buffer percent; null while there's neither.
    /// </summary>
    decimal? BufferedCostPerBaseUnit { get; }

    /// <summary>The Supplier cells' picking: the suppliers, and what a name typed into a cell does.</summary>
    BrandPriceSupplierPicker SupplierPicker { get; }
}
