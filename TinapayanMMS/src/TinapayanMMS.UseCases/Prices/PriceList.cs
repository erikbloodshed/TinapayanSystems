using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.UseCases.Prices;

// What MMS Server tells TinapayanRMS of prices (docs/adr/0039): copied by hand into TinapayanRMS's
// ApplicationCore/Mms/MmsContracts.cs. Change them together.

/// <summary>Which MMS Server this is.</summary>
public sealed record PriceListStatus(string Name, string Version);

/// <summary>An item in use, its standard unit, and what each supplier in its catalog sells it at.</summary>
/// <param name="NetWeight">What one of its standard unit weighs, without what it comes in (docs/adr/0040); null when it wasn't typed.</param>
/// <param name="Length">How long one is; null when it wasn't typed.</param>
public sealed record PricedItem(
    int Id, string Name, string? Category, string Unit, IReadOnlyList<SupplierPrice> Suppliers, PricedMeasure? NetWeight, PricedMeasure? Length);

/// <summary>A measurement, as it was typed: 360 and "g", 50 and "m".</summary>
public sealed record PricedMeasure(decimal Value, string Unit);

/// <summary>A supplier's price for an item: the last one ordered at or typed, before discount.</summary>
/// <param name="Pack">What it's sold in: the supplier's own pack, the item's purchasing unit, or its standard unit.</param>
/// <param name="PackFactor">How many of the item's standard unit one pack holds.</param>
/// <param name="Price">Per pack; null with none yet.</param>
/// <param name="VatRate">What tax adds to it, in percent: the rate of the supplier's taxing scheme where VAT is added on top of the price, 0 where it's in it already or there's none (docs/adr/0051).</param>
/// <param name="PricedOn">The day the price was set; null for one from before that was kept.</param>
public sealed record SupplierPrice(int SupplierId, string Supplier, string? SupplierCode, string Pack, decimal PackFactor, decimal? Price, decimal VatRate, DateOnly? PricedOn);

/// <summary>
/// The price list another of the shop's apps may read with its key (docs/adr/0039), and nothing else of MMS's: what
/// TinapayanRMS matches its raw materials to. Never this app's own: it has no client in TinapayanMMS.Client.
/// </summary>
public interface IPriceList
{
    PriceListStatus GetStatus(string version);

    /// <summary>Every item in use, by name, with the suppliers in use in its catalog.</summary>
    Task<IReadOnlyList<PricedItem>> GetItemsAsync(CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPriceList"/>
internal sealed class PriceList(
    IItemRepository items, ISupplierRepository suppliers, IUnitOfMeasureRepository units, ICategoryRepository categories, ITaxingSchemeRepository schemes) : IPriceList
{
    public PriceListStatus GetStatus(string version) => new(Status.ServerStatus.AppName, version);

    public async Task<IReadOnlyList<PricedItem>> GetItemsAsync(CancellationToken cancellationToken)
    {
        var unitOf = (await units.GetAllAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.Abbreviation);
        var categoryOf = (await categories.GetAllAsync(cancellationToken)).ToDictionary(c => c.Id, c => c.Name);
        var supplierOf = (await suppliers.ListAsync(cancellationToken)).Where(s => s.IsActive).ToDictionary(s => s.Id);
        var taxing = await schemes.GetAllAsync(cancellationToken);
        return
        [
            .. (await items.ListWithCatalogsAsync(cancellationToken)).Where(i => i.IsActive).Select(i => new PricedItem(
                i.Id, i.Name, i.CategoryId is { } category ? categoryOf.GetValueOrDefault(category) : null, unitOf[i.StandardUnitId],
                [.. i.Suppliers.Where(s => supplierOf.ContainsKey(s.SupplierId)).Select(s => PriceOf(i, s, supplierOf[s.SupplierId], unitOf, taxing))],
                MeasureOf(i.Measurements.NetWeight, MeasurementRules.TextOf(i.Measurements.NetWeightUnit)),
                MeasureOf(i.Measurements.Length, MeasurementRules.TextOf(i.Measurements.LengthUnit)))),
        ];
    }

    private static PricedMeasure? MeasureOf(decimal? value, string unit) => value is { } typed ? new(typed, unit) : null;

    private static SupplierPrice PriceOf(Item item, SupplierItem entry, Supplier supplier, Dictionary<int, string> unitOf, IReadOnlyList<TaxingScheme> taxing)
    {
        // The pack SetLastPriceAsync keeps the price per: the supplier's own, else the item's purchasing unit, else its standard unit.
        var (unit, factor) = entry.PackFactor is { } own ? (entry.PackUnitId ?? item.PurchasingUnitId, own) : (item.PurchasingUnitId, item.PurchasingFactor ?? 1m);
        return new(supplier.Id, supplier.Name, entry.SupplierCode, unitOf[unit ?? item.StandardUnitId], factor, entry.LastPrice,
            AddedRate(entry, supplier, taxing), entry.PricedOn);
    }

    // What VAT adds to the price: nothing to one with it in already. One said to have it on top, of a supplier whose own
    // scheme has no rate, takes the shop's first scheme that has.
    private static decimal AddedRate(SupplierItem entry, Supplier supplier, IReadOnlyList<TaxingScheme> taxing)
    {
        var theirs = taxing.FirstOrDefault(t => t.Id == supplier.TaxingSchemeId)?.Rate ?? 0m;
        return VatRules.Of(entry.VatType, theirs) != VatType.Exclusive ? 0m
            : theirs > 0m ? theirs
            : taxing.Where(t => t.IsActive && t.Rate > 0m).MinBy(t => t.Id)?.Rate ?? 0m;
    }
}
