using System.Globalization;
using Tinapayan.Shared.Core.Rules;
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
                    TakeRateNow();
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

    // A settled order saved while its scheme charged nothing, put on VAT since at the rate the scheme has now (as MMS Server
    // takes it): it no longer keeps the 0 it was saved at.
    private bool _taxedAnew;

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

            var before = (VatType, TaxRate);
            if (TaxRate <= 0m)
            {
                if (RatedScheme is not { } rated)
                {
                    // The box goes back to what it was: there's no rate to charge.
                    RaisePropertyChanged();
                    ErrorMessage = "No taxing scheme in use has a rate. Add one in Settings → Taxing Schemes first.";
                    return;
                }

                HoldingPrices(() =>
                {
                    TaxingScheme = rated;
                    TakeRateNow();
                });
            }

            HoldingPrices(() => SetPricesIncludeTax(value == VatType.Inclusive));
            RefillPrices(before);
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

    // The scheme VAT comes on by: the one it has, where that has a rate since; else the supplier's, else the first with a rate.
    private TaxingSchemeDetail? RatedScheme =>
        (TaxingScheme is { Rate: > 0m } own ? own : null)
        ?? (Supplier is { } supplier && Choices.SchemeOfSupplier(supplier.Id) is { Rate: > 0m } theirs ? theirs : null)
        ?? Choices.TaxingSchemes.Where(t => t.IsActive && t.Rate > 0m).MinBy(t => t.Id);

    // Another scheme picked, VAT put on, or a supplier's taken: a scheme that charged nothing when the order was saved is charged at its rate now.
    private void TakeRateNow() => _taxedAnew = TaxingScheme is { Rate: > 0m } && KeepsTaxOn(TaxingScheme.Id, taxedAnew: false) && _saved is { TaxRate: <= 0m };

    // The order's scheme and VAT being set together: its prices are worked out once, for both.
    private bool _holdsPrices;

    private void HoldingPrices(Action set)
    {
        _holdsPrices = true;
        try
        {
            set();
        }
        finally
        {
            _holdsPrices = false;
        }
    }

    // The prices the form filled in, worked out again when the order's VAT isn't what it was, an amount off each unit in step
    // with its price, so it's worth what it was: what was typed on a line whose price was typed stays.
    private void RefillPrices((VatType VatType, decimal TaxRate) before)
    {
        if (_holdsPrices || (VatType, TaxRate) == before)
        {
            return;
        }

        foreach (var line in Lines.Where(l => l is { Item: not null, IsFilled: true }).ToList())
        {
            Show(line, Refilled(line.ToSnapshot(), Supplier?.Id, before, (VatType, TaxRate)));
        }
    }

    private static void Show(PurchaseOrderLineRow line, PurchaseOrderLineSnapshot refilled)
    {
        line.Fill(refilled.UnitPrice);
        line.Discount = refilled.Discount;
    }

    // A line the form filled in, as it is at another VAT.
    private PurchaseOrderLineSnapshot Refilled(PurchaseOrderLineSnapshot line, int? supplierId, (VatType Type, decimal Rate) was, (VatType Type, decimal Rate) now)
    {
        var unit = Choices.Units.FirstOrDefault(u => u.Id == line.UnitId);
        if (!line.IsFilled || Choices.Items.FirstOrDefault(i => i.Id == line.ItemId) is not { } item || PriceFor(item, unit, supplierId, now) is not { } price)
        {
            return line;
        }

        // By the VAT alone: the price known may be another since the line was filled in.
        return line with
        {
            UnitPrice = price,
            Discount = !line.IsDiscountPercent && line.Discount is { } off && PriceFor(item, unit, supplierId, was) is { } then
                ? UnitConversionRules.Rescale(off, then, price) : line.Discount,
        };
    }

    // The schemes as the form was last shown or read with, which its filled-in prices were worked out at.
    private IReadOnlyList<TaxingSchemeDetail> _schemesRead = [];

    // Settings gave its scheme another rate: the prices the form filled in are worked out at it, on the form as it stood before the
    // read and in every undo and redo step, so none puts back a price at the old rate. It's no edit of the user's.
    private void TakeRatesRead(PurchaseOrderFormSnapshot before)
    {
        var were = _schemesRead;
        _schemesRead = Choices.TaxingSchemes;
        // One deleted charges nothing.
        if (were.All(w => (_schemesRead.FirstOrDefault(t => t.Id == w.Id)?.Rate ?? 0m) == w.Rate))
        {
            return;
        }

        foreach (var (line, refilled) in Lines.Zip(AtRatesNow(before).Lines).Where(l => l.Second.IsFilled && l.First.Item is not null).ToList())
        {
            Show(line, refilled);
        }

        History.RewriteAll(AtRatesNow);

        PurchaseOrderFormSnapshot AtRatesNow(PurchaseOrderFormSnapshot s)
        {
            var (was, now) = (VatOf(s, were), VatOf(s, _schemesRead));
            return was == now ? s : s with { Lines = [.. s.Lines.Select(l => Refilled(l, s.SupplierId, was, now))] };
        }
    }

    private (VatType Type, decimal Rate) VatOf(PurchaseOrderFormSnapshot s, IReadOnlyList<TaxingSchemeDetail> schemes)
    {
        var rate = KeepsTaxOn(s.TaxingSchemeId, s.IsTaxedAnew) && _saved is { } saved ? saved.TaxRate : schemes.FirstOrDefault(t => t.Id == s.TaxingSchemeId)?.Rate ?? 0m;
        return (rate <= 0m ? VatType.NoVat : s.PricesIncludeTax ? VatType.Inclusive : VatType.Exclusive, rate);
    }

    // Another supplier's prices, where the form filled one in or none is typed: none known leaves it blank, never the last
    // supplier's. What was typed, copied or saved stays, a discount too: Save refuses an amount off that's above the new price.
    private void TakeSupplierPrices()
    {
        foreach (var line in Lines.Where(l => l.Item is not null && (l.IsFilled || l is { UnitPrice: null, LineId: 0 })).ToList())
        {
            // One no price was known for stays a blank nobody took a price from, which Save takes as free.
            if (PriceFor(line.Item!, line.Unit) is var theirs && (theirs ?? line.UnitPrice) is not null)
            {
                line.Fill(theirs);
            }
        }
    }

    // A price the form took off a line, with none known in its place, isn't one given free: that's a 0 typed.
    private void EnsurePricesKnown()
    {
        if (ToSave(Lines, static l => l.IsBlank).Select((line, i) => (Line: line, At: i + 1)).FirstOrDefault(l => l.Line is { IsFilled: true, UnitPrice: null }) is { Line: { } none } found)
        {
            throw new BusinessRuleException($"Line {found.At}: no price is known for {none.Item?.Name}. Type its price, or 0 if it's free.");
        }
    }

    // Another supplier puts the order on their scheme, its prices standing to VAT as their last did; one with none, on No VAT.
    private void TakeSupplierTax(int supplierId, TaxingSchemeDetail? scheme) => HoldingPrices(() =>
    {
        TaxingScheme = scheme;
        TakeRateNow();
        SetPricesIncludeTax(VatType != VatType.NoVat && IncludesTaxFrom(supplierId));
    });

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
    private bool KeepsTax => KeepsTaxOn(TaxingScheme?.Id, _taxedAnew);

    private bool KeepsTaxOn(int? schemeId, bool taxedAnew) => _saved is { } saved
        && (!PurchaseOrderRules.CanEdit(saved.Status) || (IsSettled && !taxedAnew && schemeId == saved.TaxingSchemeId));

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
