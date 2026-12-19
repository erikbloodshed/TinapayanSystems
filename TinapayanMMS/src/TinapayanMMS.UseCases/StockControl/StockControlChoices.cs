using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.UseCases.StockControl;

/// <summary>
/// What Stock Control's forms pick from: the items, their units, the locations with their shelves, every lot with stock at
/// its place, and whether the shop allows a lot to go below 0 there (docs/adr/0022), which its forms warn of before they post.
/// </summary>
public sealed record StockControlChoices(
    IReadOnlyList<ReceivingItemChoice> Items, IReadOnlyList<UnitOfMeasureDetail> Units, IReadOnlyList<LocationDetail> Locations, IReadOnlyList<LotAtPlace> Lots,
    bool AllowsNegativeStock)
{
    /// <summary>Nothing picked from yet, as a screen stands before its first load.</summary>
    public static StockControlChoices Empty { get; } = new([], [], [], [], false);
}

/// <summary>Stock Control's choices, with its View right.</summary>
public interface IStockControlQueries
{
    Task<StockControlChoices> GetChoicesAsync(CancellationToken cancellationToken);
}

/// <inheritdoc cref="IStockControlQueries"/>
internal sealed class StockControlQueries(
    IItemRepository items, IUnitOfMeasureRepository units, ILocationRepository locations, IStockReads stock, IStoresSettingsRepository settings,
    ICurrentUser current) : IStockControlQueries
{
    public async Task<StockControlChoices> GetChoicesAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.StockControl);
        return new(
            [.. (await items.ListAsync(cancellationToken)).Select(i => new ReceivingItemChoice(
                i.Id, i.Name, i.IsActive, i.TracksExpiry, i.ShelfLifeDays, i.DefaultLocationId, i.DefaultSublocation,
                i.StandardUnitId, i.PurchasingUnitId, i.PurchasingFactor, i.IssuingUnitId, i.IssuingFactor))],
            [.. (await units.GetAllAsync(cancellationToken)).Select(u => new UnitOfMeasureDetail(u.Id, u.Name, u.Abbreviation))],
            [.. (await locations.GetAllAsync(cancellationToken)).Select(LocationDetails.Of)],
            await stock.AllLotsAsync(cancellationToken),
            (await settings.GetAsync(cancellationToken)).AllowsNegativeStock);
    }

    /// <summary>The names of the users who raised or decided on Stock Control's forms, by id.</summary>
    internal static async Task<Dictionary<int, string>> NamesAsync(IUserRepository users, CancellationToken cancellationToken) =>
        (await users.ListAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.FullName);
}
