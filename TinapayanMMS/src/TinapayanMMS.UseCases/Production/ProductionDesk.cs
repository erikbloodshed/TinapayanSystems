using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Entities;

namespace TinapayanMMS.UseCases.Production;

/// <summary>The key the request came with (docs/adr/0038): whose department it asks for, and as whom.</summary>
public interface ICurrentApp
{
    AppKey Key { get; }
}

/// <summary>
/// What TinapayanBMS may ask of the warehouse with its key (docs/adr/0038), and nothing else of MMS: which server this is,
/// and what's in stock. Its requisitions and returns are retired (docs/adr/0050): the warehouse types the department's slip
/// in as a material transfer, and nothing is promised before it's transferred. Never the app's: it has no client in
/// TinapayanMMS.Client.
/// </summary>
public interface IProductionDesk
{
    Task<ProductionStatus> GetStatusAsync(string version, CancellationToken cancellationToken);

    /// <summary>
    /// Every item in use that's linked to a material of TinapayanRMS's, with what's on hand. <paramref name="inDateOn"/> is
    /// what TinapayanBMS still sends; with no expiry (docs/adr/0049) every day has it all. Nothing is promised now (docs/adr/0050):
    /// <paramref name="besides"/>, the requisition of the sender's own it still sends, changes nothing, and Promised is 0.
    /// </summary>
    Task<IReadOnlyList<ProductionStock>> GetStockAsync(DateOnly inDateOn, Guid? besides, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IProductionDesk"/>
internal sealed class ProductionDesk(
    ICurrentApp app, IItemRepository items, IUnitOfMeasureRepository units, IDepartmentRepository departments, IStockReads stock) : IProductionDesk
{
    public async Task<ProductionStatus> GetStatusAsync(string version, CancellationToken cancellationToken)
    {
        var department = (await departments.GetAllAsync(cancellationToken)).Single(d => d.Id == app.Key.DepartmentId);
        return new(Status.ServerStatus.AppName, version, department.Name);
    }

    public async Task<IReadOnlyList<ProductionStock>> GetStockAsync(DateOnly inDateOn, Guid? besides, CancellationToken cancellationToken)
    {
        // Stock has no expiry now (docs/adr/0049): all of it is in date on any day.
        _ = (inDateOn, besides);
        var inDate = (await stock.AllStockAsync(cancellationToken)).ToLookup(p => p.ItemId, p => p.Quantity);
        var unitsOf = await UnitsAsync(cancellationToken);
        return [.. (await LinkedItemsAsync(cancellationToken)).Values.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(i => new ProductionStock(i.RmsMaterialId!.Value, i.Name, unitsOf.ToldIn(i), unitsOf.Tell(i, inDate[i.Id].Sum()), 0m))];
    }

    private async Task<IReadOnlyDictionary<int, Item>> LinkedItemsAsync(CancellationToken cancellationToken) =>
        (await items.ListAsync(cancellationToken)).Where(i => i is { IsActive: true, RmsMaterialId: not null }).ToDictionary(i => i.RmsMaterialId!.Value);

    private async Task<ProductionUnits> UnitsAsync(CancellationToken cancellationToken) =>
        new((await units.GetAllAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.Abbreviation));
}
