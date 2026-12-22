using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Items;

/// <summary>A row of an item's Suppliers table: who sells it, their code, their own pack and their last price.</summary>
public sealed class CatalogRow : ObservableRow
{
    private Choice? _supplier;

    public Choice? Supplier
    {
        get => _supplier;
        set => RaiseAndSetIfChanged(ref _supplier, value);
    }

    private string _supplierCode = string.Empty;

    public string SupplierCode
    {
        get => _supplierCode;
        set => RaiseAndSetIfChanged(ref _supplierCode, value ?? string.Empty);
    }

    private UnitOfMeasureDetail? _packUnit;

    /// <summary>The supplier's own pack; none for the item's purchasing unit.</summary>
    public UnitOfMeasureDetail? PackUnit
    {
        get => _packUnit;
        set => RaiseAndSetIfChanged(ref _packUnit, value);
    }

    private decimal? _packFactor;

    public decimal? PackFactor
    {
        get => _packFactor;
        set => RaiseAndSetIfChanged(ref _packFactor, value);
    }

    private decimal? _lastPrice;

    public decimal? LastPrice
    {
        get => _lastPrice;
        set => RaiseAndSetIfChanged(ref _lastPrice, value);
    }

    private VatChoice? _vat;

    /// <summary>How the price stands to VAT (docs/adr/0051); none follows the supplier's taxing scheme.</summary>
    public VatChoice? Vat
    {
        get => _vat;
        set => RaiseAndSetIfChanged(ref _vat, value);
    }

    private decimal? _leadTimeDays;

    public decimal? LeadTimeDays
    {
        get => _leadTimeDays;
        set => RaiseAndSetIfChanged(ref _leadTimeDays, value);
    }

    /// <summary>Nothing picked or typed: a row left so is no entry.</summary>
    public bool IsBlank => Supplier is null && SupplierCode.Length == 0 && PackUnit is null && PackFactor is null && LastPrice is null && Vat is null && LeadTimeDays is null;

    public CatalogEntry ToEntry() => new(
        Supplier?.Id ?? 0, string.IsNullOrWhiteSpace(SupplierCode) ? null : SupplierCode.Trim(), PackUnit?.Id, PackUnit is null ? null : PackFactor, LastPrice,
        LeadTimeDays is { } days ? Whole(days) : null, Vat?.Type);

    internal static int Whole(decimal value) => value == decimal.Truncate(value) && value is >= int.MinValue and <= int.MaxValue ? (int)value : -1;
}
