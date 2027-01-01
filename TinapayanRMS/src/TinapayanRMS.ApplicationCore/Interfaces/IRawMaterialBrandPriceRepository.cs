using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Interfaces;

public interface IRawMaterialBrandPriceRepository
{
    /// <summary>A purchased material's brand prices with the unit each is for, in the order they were added.</summary>
    Task<IReadOnlyList<RawMaterialBrandPrice>> GetForRawMaterialAsync(int rawMaterialId, CancellationToken cancellationToken);

    /// <summary>Every purchased material's brand prices with the unit each is for, by material, each's in the order they were added.</summary>
    Task<IReadOnlyList<RawMaterialBrandPrice>> GetAllAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Replaces a purchased material's brand prices with <paramref name="brandPrices"/> (only their Brand,
    /// UnitId and Price are read) and reprices it at the highest-priced per base unit. A new cost is logged in
    /// price history, dated today, and cascaded.
    /// </summary>
    Task SetAsync(int rawMaterialId, IReadOnlyList<RawMaterialBrandPrice> brandPrices, CancellationToken cancellationToken);

    /// <summary>
    /// Takes new prices for saved brand prices, all or none, repricing each material and cascading its cost as a Save does, its
    /// price history logging what moved it. Refused when one isn't as it was when it was offered: gone, or at another price.
    /// </summary>
    Task AcceptPricesAsync(IReadOnlyList<AcceptedPrice> accepted, CancellationToken cancellationToken);
}

/// <summary>A new price for a saved brand price, taken from TinapayanMMS: what it was when offered, and what it's to be.</summary>
/// <param name="MmsUnitSize">How many base units one of the item's units was taken as, which the match keeps from now on; null to leave it.</param>
/// <param name="Contents">What its pack holds from now on, in its contents' unit; null to leave it.</param>
public sealed record AcceptedPrice(int BrandPriceId, decimal Before, decimal Price, decimal? MmsUnitSize = null, decimal? Contents = null);
