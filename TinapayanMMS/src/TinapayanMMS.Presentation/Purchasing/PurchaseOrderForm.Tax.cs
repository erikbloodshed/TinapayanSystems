using System.Globalization;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Purchasing;

// The order's taxing scheme and its money (docs/adr/0042): the scheme picked under the lines, the supplier's to start with,
// taxes every line; the order keeps the tax's name and rate it was saved at once its lines no longer change.
public sealed partial class PurchaseOrderForm
{
    private TaxingSchemeDetail? _taxingScheme;

    /// <summary>The taxing scheme it's taxed at: the supplier's to start with.</summary>
    public TaxingSchemeDetail? TaxingScheme
    {
        get => _taxingScheme;
        set
        {
            if (RaiseAndSetIfChanged(ref _taxingScheme, value))
            {
                RaiseTaxChanged();
            }
        }
    }

    /// <summary>The schemes it can be put on: those in use, and the one it has.</summary>
    public IEnumerable<TaxingSchemeDetail> TaxingSchemeChoices => Choices.TaxingSchemes.Where(t => t.IsActive || t.Id == TaxingScheme?.Id);

    /// <summary>The tax rate it's charged: its scheme's while its lines can change, then the one it kept.</summary>
    public decimal TaxRate => KeepsTax && _saved is { } saved ? saved.TaxRate : TaxingScheme?.Rate ?? 0m;

    /// <summary>What its tax is called: its scheme's while its lines can change, then the one it kept.</summary>
    public string TaxName => (KeepsTax && _saved is { } saved ? saved.TaxName : TaxingScheme?.TaxName) is { Length: > 0 } name ? name : "Tax";

    /// <summary>Its Subtotal, Discount, tax and Total as typed.</summary>
    public OrderTotals Totals => PurchaseOrderTotals.Of(Lines.Where(l => !l.IsBlank).Select(l => l.Priced), TaxRate);

    /// <summary>The order's total as typed, with its discounts and tax.</summary>
    public decimal Total => Totals.Total;

    /// <summary>The tax's label in the totals: "VAT 12%".</summary>
    public string TaxText => $"{TaxName} {TaxRate.ToString("0.##", CultureInfo.CurrentCulture)}%";

    // A saved order a receipt has been posted against keeps the tax it was saved at.
    private bool KeepsTax => _saved is { } saved && !PurchaseOrderRules.CanEditLines(saved.Status, Received.Count > 0);

    private void RaiseTaxChanged()
    {
        RaisePropertyChanged(nameof(TaxRate));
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
