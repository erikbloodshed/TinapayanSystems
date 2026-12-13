using TinapayanRMS.ApplicationCore.Interfaces;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.ApplicationCore.Rules;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.UseCases.Mms;

/// <summary>A brand price whose price in TinapayanMMS isn't what it is here: what it is, and what it would be.</summary>
/// <param name="Pack">What both prices are for: "bag of 25 kg".</param>
/// <param name="Since">The day MMS's price was set; null when it doesn't know.</param>
public sealed record MmsPriceChange(
    int BrandPriceId, int RawMaterialId, string Material, string? Brand, string? Supplier, string Pack, decimal Before, decimal After, DateOnly? Since)
{
    public decimal ChangePercent => MmsPriceRules.ChangePercent(Before, After);

    /// <summary>How many base units one of the item's units is, as the new price was worked out with: Accept keeps it with the match.</summary>
    public required decimal UnitSize { get; init; }

    /// <summary>That it's another amount in TinapayanMMS than when it was matched, in words; null when it isn't.</summary>
    public string? SizeNote { get; init; }

    /// <summary>What it is whatever its row's id, which every Save of the material changes: the material, the item, the supplier and the pack.</summary>
    public required string Key { get; init; }
}

/// <summary>What TinapayanMMS's prices would change here, and the matched prices it has none for any more, each in words.</summary>
public sealed record MmsPriceReview(IReadOnlyList<MmsPriceChange> Changes, IReadOnlyList<string> Unpriced)
{
    public static MmsPriceReview None { get; } = new([], []);

    /// <summary>Whether no price here takes MMS's at all, so there was nothing to compare.</summary>
    public bool IsOfNothing => ReferenceEquals(this, None);
}

/// <summary>
/// Raw-material prices from TinapayanMMS (docs/adr/0029): its items to match brand prices to, what its prices would change
/// here, and taking those picked. Nothing is taken without being picked.
/// </summary>
public interface IMmsPrices
{
    /// <summary>Whether this PC is connected to MMS at all (Settings → MMS Server).</summary>
    bool IsOn { get; }

    Task<MmsStatus> GetStatusAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<MmsItem>> GetItemsAsync(CancellationToken cancellationToken);

    /// <summary>Every price that takes MMS's and differs from it, by material.</summary>
    Task<MmsPriceReview> ReviewAsync(CancellationToken cancellationToken);

    /// <summary>Takes the prices picked, all or none, with the cost cascade a Save runs.</summary>
    Task AcceptAsync(IReadOnlyList<MmsPriceChange> picked, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IMmsPrices"/>
public sealed class MmsPrices(
    IMmsPriceSource mms, IRawMaterialRepository materials, IRawMaterialBrandPriceRepository brandPrices, ISupplierRepository suppliers) : IMmsPrices
{
    public bool IsOn => mms.IsOn;

    public Task<MmsStatus> GetStatusAsync(CancellationToken cancellationToken) => mms.GetStatusAsync(cancellationToken);

    public Task<IReadOnlyList<MmsItem>> GetItemsAsync(CancellationToken cancellationToken) => mms.GetItemsAsync(cancellationToken);

    public async Task<MmsPriceReview> ReviewAsync(CancellationToken cancellationToken)
    {
        // Asked here first: with nothing taking MMS's prices, MMS isn't asked at all.
        var taking = (await brandPrices.GetAllAsync(cancellationToken)).Where(p => p.TakesMmsPrice).ToList();
        if (taking.Count == 0)
        {
            return MmsPriceReview.None;
        }

        var items = (await mms.GetItemsAsync(cancellationToken)).ToDictionary(i => i.Id);
        var nameOf = (await materials.GetAllAsync(cancellationToken)).ToDictionary(m => m.Id);
        var supplierOf = (await suppliers.GetAllAsync(cancellationToken)).ToDictionary(s => s.Id, s => s.Name);
        var changes = new List<MmsPriceChange>();
        var unpriced = new List<string>();
        foreach (var price in taking)
        {
            var match = MmsMatch.Of(price)!;
            var material = nameOf[price.RawMaterialId];
            var item = items.GetValueOrDefault(match.ItemId);
            var offered = item?.Suppliers.FirstOrDefault(s => s.SupplierId == match.SupplierId);

            // What TinapayanMMS says one is now, before what was typed or said when it was matched.
            var size = item is null ? match.UnitSize : MmsPriceRules.UnitSizeOf(item, material.Type, material.BaseUnit)?.Size ?? match.UnitSize;
            if (item is not null && !item.Unit.Equals(match.Unit, StringComparison.OrdinalIgnoreCase))
            {
                // The size kept is of the unit it was counted in: a price worked out with it would be wrong by as much as the two differ.
                unpriced.Add($"{material.Name}: {match.Name} is counted in {item.Unit} in TinapayanMMS now, not {match.Unit}. Match it again.");
            }
            else if (offered is null || MmsPriceRules.PriceFor(offered, size, price.BaseUnitsPerPack) is not { } now)
            {
                unpriced.Add(offered is null ? $"{material.Name}: {match.Name} isn't in use in TinapayanMMS any more." : $"{material.Name}: {match.Name} has no price in TinapayanMMS yet.");
            }
            else if (now != price.Price)
            {
                changes.Add(new(
                    price.Id, material.Id, material.Name, price.Brand, price.SupplierId is { } supplier ? supplierOf.GetValueOrDefault(supplier) : null,
                    PackText(price, material), price.Price, now, offered.PricedOn)
                {
                    UnitSize = size,
                    SizeNote = size == match.UnitSize ? null : SizeNote(match, size, material.BaseUnit?.Abbreviation ?? "g"),
                    Key = $"{material.Id}/{match.ItemId}/{match.SupplierId}/{price.BaseUnitsPerPack}",
                });
            }
        }

        return new([.. changes.OrderBy(c => c.Material, StringComparer.CurrentCultureIgnoreCase).ThenBy(c => c.Brand, StringComparer.CurrentCultureIgnoreCase)], unpriced);
    }

    public Task AcceptAsync(IReadOnlyList<MmsPriceChange> picked, CancellationToken cancellationToken) =>
        brandPrices.AcceptPricesAsync([.. picked.Select(c => new AcceptedPrice(c.BrandPriceId, c.Before, c.After, c.UnitSize))], cancellationToken);

    // The row's own contents are left alone, so it says to look at them: a 380 g tin may still be typed here as 360.
    private static string SizeNote(MmsMatch match, decimal size, string baseUnit) =>
        string.Create(System.Globalization.CultureInfo.CurrentCulture, $"One {match.Unit} is {size:#,0.####} {baseUnit} in TinapayanMMS now, not {match.UnitSize:#,0.####}. Check the Contents here.");

    private static string PackText(RawMaterialBrandPrice price, RawMaterial material)
    {
        var baseUnit = material.BaseUnit?.Abbreviation ?? "g";
        return price.PackUnit is not { } pack ? baseUnit
            : price.BaseUnitsPerPack == 1m || price.ContentsUnitId == price.PackUnitId ? pack.Name
            : $"{pack.Name} of {price.ContentsQuantity:#,0.####} {price.ContentsUnit?.Abbreviation ?? baseUnit}";
    }
}
