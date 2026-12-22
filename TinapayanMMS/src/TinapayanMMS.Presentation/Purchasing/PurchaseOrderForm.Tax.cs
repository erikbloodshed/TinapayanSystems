using System.Globalization;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Purchasing;

// The order's taxing scheme and its money (docs/adr/0042): the scheme picked under the lines, the supplier's to start with,
// taxes every line; the order keeps the tax's name and rate it was saved at once goods have come or it's completed, until
// another is picked.
public sealed partial class PurchaseOrderForm
{
    private TaxingSchemeDetail? _taxingScheme;

    /// <summary>The taxing scheme it's taxed at: the supplier's to start with.</summary>
    public TaxingSchemeDetail? TaxingScheme
    {
        get => _taxingScheme;
        set
        {
            // The same one read again, at another rate, is no pick.
            var another = value?.Id != _taxingScheme?.Id;
            var before = (VatType, TaxRate);
            if (RaiseAndSetIfChanged(ref _taxingScheme, value))
            {
                if (another && !IsBusyApplying)
                {
                    _pricesIncludeTax = VatType != VatType.NoVat && (before.VatType != VatType.NoVat ? _pricesIncludeTax : IncludesTaxFrom(Supplier?.Id));
                    RefillPrices(before);
                }

                RaiseTaxChanged();
            }
        }
    }

    // Whether its prices have the tax in them, where there is any: its rate says whether there is, so the two can't disagree
    // when Settings gives its scheme another.
    private bool _pricesIncludeTax;

    /// <summary>
    /// How its prices stand to VAT (docs/adr/0051), one for the whole order. No VAT lets go of its scheme; either of the
    /// others picks one, the supplier's or else the first with a rate, when it's charged none. What's typed on the lines stays:
    /// this says what those prices are. One the form filled in is worked out again, so its VAT isn't charged twice.
    /// </summary>
    public VatType VatType
    {
        get => TaxRate <= 0m ? VatType.NoVat : _pricesIncludeTax ? VatType.Inclusive : VatType.Exclusive;
        set
        {
            if (value == VatType)
            {
                return;
            }

            if (value == VatType.NoVat)
            {
                TaxingScheme = null;
                return;
            }

            if (TaxRate <= 0m)
            {
                if (RatedScheme is not { } rated)
                {
                    // The box goes back to what it was: there's no rate to charge.
                    RaisePropertyChanged();
                    ErrorMessage = "No taxing scheme in use has a rate. Add one in Settings → Taxing Schemes first.";
                    return;
                }

                TaxingScheme = rated;
            }

            SetPricesIncludeTax(value == VatType.Inclusive);
        }
    }

    private void SetPricesIncludeTax(bool value)
    {
        var before = (VatType, TaxRate);
        _pricesIncludeTax = value;
        if (!IsBusyApplying)
        {
            RefillPrices(before);
        }

        RaiseTaxChanged();
    }

    // The scheme VAT comes on by: the supplier's, else the first with a rate; not the one it has, which charges it nothing.
    private TaxingSchemeDetail? RatedScheme =>
        (Supplier is { } supplier && Choices.SchemeOfSupplier(supplier.Id) is { Rate: > 0m } theirs && theirs.Id != TaxingScheme?.Id ? theirs : null)
        ?? Choices.TaxingSchemes.Where(t => t.IsActive && t.Rate > 0m && t.Id != TaxingScheme?.Id).MinBy(t => t.Id);

    // The prices the form filled in, worked out again when the order's VAT isn't what it was: what was typed stays.
    private void RefillPrices((VatType VatType, decimal TaxRate) before)
    {
        if ((VatType, TaxRate) == before)
        {
            return;
        }

        foreach (var line in Lines.Where(l => l is { Item: not null, IsFilled: true }).ToList())
        {
            line.Fill(PriceFor(line.Item!, line.Unit) ?? line.UnitPrice);
        }
    }

    // Another supplier puts the order on their scheme, its prices standing to VAT as their last did; one with none, on No VAT.
    private void TakeSupplierTax(int supplierId, TaxingSchemeDetail? scheme)
    {
        TaxingScheme = scheme;
        SetPricesIncludeTax(VatType != VatType.NoVat && IncludesTaxFrom(supplierId));
    }

    // How a supplier's prices stand to VAT where there is any: as their last were, on top to start with.
    private bool IncludesTaxFrom(int? supplierId) =>
        Choices.SupplierSchemes.FirstOrDefault(s => s.SupplierId == supplierId)?.VatType == VatType.Inclusive;

    /// <summary>The schemes it can be put on: those in use, and the one it has.</summary>
    public IEnumerable<TaxingSchemeDetail> TaxingSchemeChoices => Choices.TaxingSchemes.Where(t => t.IsActive || t.Id == TaxingScheme?.Id);

    /// <summary>The tax rate it's charged: its scheme's while its lines can change, then the one it kept.</summary>
    public decimal TaxRate => KeepsTax && _saved is { } saved ? saved.TaxRate : TaxingScheme?.Rate ?? 0m;

    /// <summary>What its tax is called: its scheme's while its lines can change, then the one it kept.</summary>
    public string TaxName => (KeepsTax && _saved is { } saved ? saved.TaxName : TaxingScheme?.TaxName) is { Length: > 0 } name ? name : "Tax";

    /// <summary>Its Subtotal, Discount, tax and Total as typed.</summary>
    public OrderTotals Totals => PurchaseOrderTotals.Of(Lines.Where(l => !l.IsBlank).Select(l => l.Priced), TaxRate, VatType == VatType.Inclusive);

    /// <summary>The order's total as typed, with its discounts and tax.</summary>
    public decimal Total => Totals.Total;

    /// <summary>The tax's label in the totals: "VAT 12%", "Includes VAT 12%" where it's in the prices, or "No VAT".</summary>
    public string TaxText => TaxRate <= 0m ? VatRules.Words(VatType.NoVat)
        : $"{(VatType == VatType.Inclusive ? "Includes " : null)}{TaxName} {TaxRate.ToString("0.##", CultureInfo.CurrentCulture)}%";

    // A saved order keeps the tax it was saved at once it's settled, until another scheme is picked (docs/adr/0043); a
    // cancelled one keeps it. An open one nothing has come against is taxed at its scheme's rate now.
    private bool KeepsTax => _saved is { } saved
        && (!PurchaseOrderRules.CanEdit(saved.Status) || (IsSettled && TaxingScheme?.Id == saved.TaxingSchemeId));

    // Settled, as MMS Server has it: a saved order goods have come against, or completed. It keeps its tax until another scheme
    // is picked, or comes with another supplier.
    private bool IsSettled => _saved is { } saved && (_savedStock is { Received.Count: > 0 } || saved.Status != PurchaseOrderStatus.Placed);

    private bool IsCompleted => _saved is { } saved && PurchaseOrderRules.IsCompleted(saved.Status);

    private void RaiseTaxChanged()
    {
        RaisePropertyChanged(nameof(TaxRate));
        RaisePropertyChanged(nameof(VatType));
        RaisePropertyChanged(nameof(TaxName));
        RaisePropertyChanged(nameof(TaxText));
        RaiseTotalsChanged();
    }

    private void RaiseTotalsChanged()
    {
        RaisePropertyChanged(nameof(Totals));
        RaisePropertyChanged(nameof(Total));
    }
}
