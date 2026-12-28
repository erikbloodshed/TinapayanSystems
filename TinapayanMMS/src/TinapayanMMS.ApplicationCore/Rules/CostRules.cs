using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.ApplicationCore.Rules;

/// <summary>What materials cost as they leave the warehouse (docs/adr/0061): the last price paid, in the unit they leave in.</summary>
public static class CostRules
{
    /// <summary>A unit cost's decimals: a gram of a 1,318.75 sack is 0.05275, which 4 would round by a tenth of a percent.</summary>
    public const int Decimals = 6;

    /// <summary>
    /// The last price paid of an item, of all its suppliers' (docs/adr/0053): the one of the latest day, and of one day its last
    /// supplier's. A price of 0, or none, isn't one. Null when it has none.
    /// </summary>
    public static decimal? LastPaid(IEnumerable<SupplierItem> prices, int? lastSupplierId) => prices
        .Where(p => p.LastPrice > 0m)
        .OrderByDescending(p => p.PricedOn ?? DateOnly.MinValue)
        .ThenByDescending(p => p.SupplierId == lastSupplierId)
        .ThenByDescending(p => p.Id)
        .FirstOrDefault()?.LastPrice;

    /// <summary>A cost of one unit worth <paramref name="fromFactor"/> standard units, as one of a unit worth <paramref name="toFactor"/>.</summary>
    public static decimal Rescale(decimal cost, decimal fromFactor, decimal toFactor) =>
        fromFactor <= 0m || fromFactor == toFactor ? cost : Math.Round(cost * toFactor / fromFactor, Decimals, MidpointRounding.AwayFromZero);

    /// <summary>What a line comes to, in centavos, as each line is before they're added up.</summary>
    public static decimal Amount(decimal quantity, decimal unitCost) => Math.Round(quantity * unitCost, 2, MidpointRounding.AwayFromZero);
}
