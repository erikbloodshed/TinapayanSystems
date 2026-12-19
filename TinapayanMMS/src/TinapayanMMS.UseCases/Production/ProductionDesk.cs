using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Requisitions;
using TinapayanMMS.UseCases.Returns;

namespace TinapayanMMS.UseCases.Production;

/// <summary>The key the request came with (docs/adr/0038): whose department it asks for, and as whom.</summary>
public interface ICurrentApp
{
    AppKey Key { get; }
}

/// <summary>
/// What TinapayanBMS may ask of the warehouse with its key (docs/adr/0038), and nothing else of MMS: what's in stock, a
/// requisition filed for production, how it stands, its cancelling, and a draft return for what never arrived. The forms'
/// own rules are the screens' (RequisitionEditor, StoresReturnEditor), as the key's user. Never the app's: it has no client
/// in TinapayanMMS.Client.
/// </summary>
public interface IProductionDesk
{
    Task<ProductionStatus> GetStatusAsync(string version, CancellationToken cancellationToken);

    /// <summary>Every item in use that's linked to a material of TinapayanRMS's, with what's in date on <paramref name="inDateOn"/>, and what's promised of it.
    /// What's promised to <paramref name="besides"/>, a requisition of the sender's own, is left out: it's set aside for who asks.</summary>
    Task<IReadOnlyList<ProductionStock>> GetStockAsync(DateOnly inDateOn, Guid? besides, CancellationToken cancellationToken);

    /// <summary>
    /// Files a requisition as Submitted, under the id the sender gives it: the same id again files nothing more, and answers
    /// with the one filed. Refused, naming them all, for a material MMS has no item for or keeps in another unit.
    /// </summary>
    Task<ProductionRequisition> FileAsync(Guid sourceId, ProductionRequest request, CancellationToken cancellationToken);

    Task<ProductionRequisition> GetAsync(Guid sourceId, CancellationToken cancellationToken);

    /// <summary>Calls one off: cancelled when nothing has been released against it, closed short when something has. One finished with stays as it is.</summary>
    Task<ProductionRequisition> CancelAsync(Guid sourceId, ProductionCancel cancel, CancellationToken cancellationToken);

    /// <summary>Makes the draft return, under the id the sender gives it: the same id again makes nothing more.</summary>
    Task ReturnAsync(Guid sourceId, ProductionReturn missing, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IProductionDesk"/>
internal sealed class ProductionDesk(
    ICurrentApp app, RequisitionEditor requisitionEditor, StoresReturnEditor returnEditor, IRequisitionRepository requisitions, IReleaseRepository releases,
    IStoresReturnRepository returns, IItemRepository items, IUnitOfMeasureRepository units, ILocationRepository locations, IDepartmentRepository departments,
    IStockReads stock) : IProductionDesk
{
    public const string GoneText = "MMS has no requisition from this app under that id.";

    public async Task<ProductionStatus> GetStatusAsync(string version, CancellationToken cancellationToken)
    {
        var department = (await departments.GetAllAsync(cancellationToken)).Single(d => d.Id == app.Key.DepartmentId);
        return new(Status.ServerStatus.AppName, version, department.Name);
    }

    public async Task<IReadOnlyList<ProductionStock>> GetStockAsync(DateOnly inDateOn, Guid? besides, CancellationToken cancellationToken)
    {
        var inDate = (await stock.AllLotsAsync(cancellationToken))
            .Where(l => l.ExpiryDate is not { } expiry || expiry >= inDateOn)
            .ToLookup(l => l.ItemId, l => l.Quantity);
        var promised = await requisitions.CommittedAsync(cancellationToken);
        var own = await OwnPromiseAsync(besides, cancellationToken);
        var unitsOf = await UnitsAsync(cancellationToken);
        return [.. (await LinkedItemsAsync(cancellationToken)).Values.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(i => new ProductionStock(
                i.RmsMaterialId!.Value, i.Name, unitsOf.ToldIn(i), unitsOf.Tell(i, inDate[i.Id].Sum()), unitsOf.Tell(i, promised.GetValueOrDefault(i.Id) - own.GetValueOrDefault(i.Id))))];
    }

    // What's set aside and not released of the requisition asked besides (one partly released from before): the stock is
    // set aside for the one who asks.
    private async Task<Dictionary<int, decimal>> OwnPromiseAsync(Guid? besides, CancellationToken cancellationToken) =>
        besides is { } sourceId && await requisitions.FindBySourceAsync(sourceId, cancellationToken) is { Status: RequisitionStatus.PartlyReleased } own
            ? EnsureOurs(own).Lines.GroupBy(l => l.ItemId).ToDictionary(g => g.Key, g => g.Sum(RequisitionRules.Remaining))
            : [];

    public async Task<ProductionRequisition> FileAsync(Guid sourceId, ProductionRequest request, CancellationToken cancellationToken)
    {
        if (await requisitions.FindBySourceAsync(sourceId, cancellationToken) is { } filed)
        {
            return await DetailAsync(EnsureOurs(filed), cancellationToken);
        }

        // A department asks on its paper slip, which the warehouse types in as it releases it (docs/adr/0041).
        throw new BusinessRuleException("MMS takes requisitions on the department's paper slip now: the warehouse types it in as it releases the materials.");
    }

    public async Task<ProductionRequisition> GetAsync(Guid sourceId, CancellationToken cancellationToken) =>
        await DetailAsync(await FindAsync(sourceId, cancellationToken), cancellationToken);

    public async Task<ProductionRequisition> CancelAsync(Guid sourceId, ProductionCancel cancel, CancellationToken cancellationToken)
    {
        var found = await FindAsync(sourceId, cancellationToken);
        var step = new RequisitionStep(found.Id, found.UpdatedAt, cancel.Reason);
        if (found.Status == RequisitionStatus.PartlyReleased)
        {
            await requisitionEditor.CloseShortAsync(step, cancellationToken);
        }
        else if (found.Status is not (RequisitionStatus.Cancelled or RequisitionStatus.Released or RequisitionStatus.ClosedShort))
        {
            await requisitionEditor.CancelAsync(step, cancellationToken);
        }

        return await GetAsync(sourceId, cancellationToken);
    }

    // Production counts a release in the unit it was told it in: refused when the item's standard unit has changed since
    // (docs/adr/0044) unless it's told in the same unit at the same scale now, every change since taken together: kg to g,
    // both told in g, at 1000 g a kg, is; pc to box and back at 12 a box, its records 1.2 times what they were, isn't.
    private async Task EnsureToldAlikeSinceAsync(Item item, Release release, ProductionUnits unitsOf, CancellationToken cancellationToken)
    {
        if (await items.UnitChangesAfterAsync(item.Id, release.PostedAt, cancellationToken) is [var first, ..] changes
            && (!string.Equals(unitsOf.ToldIn(first.FromUnitId), unitsOf.ToldIn(item), StringComparison.Ordinal)
                || changes.Aggregate(1m, (scale, change) => scale * change.PerOld) * unitsOf.ToldPerStandard(item.StandardUnitId)
                    != unitsOf.ToldPerStandard(first.FromUnitId)))
        {
            throw new BusinessRuleException(
                $"{item.Name}'s standard unit changed in MMS after {release.Number} was released, so what's missing of it may be counted in "
                + $"{unitsOf.ToldIn(first.FromUnitId)}, not {unitsOf.ToldIn(item)}. The warehouse types its return to stores in MMS.");
        }
    }

    public async Task ReturnAsync(Guid sourceId, ProductionReturn missing, CancellationToken cancellationToken)
    {
        if (await returns.HasSourceAsync(sourceId, cancellationToken))
        {
            return;
        }

        var requisition = await FindAsync(missing.RequisitionSourceId, cancellationToken);
        var released = (await releases.OfRequisitionAsync(requisition.Id, cancellationToken))
            .SelectMany(r => r.Lines.Select(l => (Line: l, Release: r))).ToDictionary(x => x.Line.Id);
        if (missing.Lines.Any(l => !released.ContainsKey(l.ReleaseLineId)))
        {
            throw new BusinessRuleException($"What's missing has to be of {requisition.Number}'s own releases.");
        }

        var byId = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id);
        var unitsOf = await UnitsAsync(cancellationToken);
        foreach (var (line, release) in missing.Lines.Select(l => released[l.ReleaseLineId]).DistinctBy(x => (x.Line.ItemId, x.Release.Id)))
        {
            await EnsureToldAlikeSinceAsync(byId[line.ItemId], release, unitsOf, cancellationToken);
        }

        var lines = missing.Lines.Select(l => new StoresReturnLineDetail(l.ReleaseLineId, unitsOf.Count(byId[released[l.ReleaseLineId].Line.ItemId], l.Quantity)))
            .Where(l => l.Quantity > 0m).ToList();
        if (lines.Count == 0)
        {
            return;
        }

        var by = TextRules.Required(missing.ReportedBy, Release.ReceivedByMaxLength, "who counted the materials in");
        var detail = new StoresReturnDetail(
            0, null, ReceiptStatus.Draft, missing.ReturnedOn, requisition.DepartmentId,
            $"Released against {requisition.Number} but not there when {by} counted it in, in {app.Key.Name}. Look into it, then post what's back in stock.", null, null, null,
            lines);
        await returnEditor.SaveAsync(new StoresReturnSaveRequest(detail, null), sourceId, cancellationToken);
    }

    private async Task<Requisition> FindAsync(Guid sourceId, CancellationToken cancellationToken) =>
        EnsureOurs(await requisitions.FindBySourceAsync(sourceId, cancellationToken) ?? throw new BusinessRuleException(GoneText));

    // By the department, not the user, so a key made again for another user still finds what the last one filed.
    private Requisition EnsureOurs(Requisition found) =>
        found.DepartmentId == app.Key.DepartmentId ? found : throw new BusinessRuleException(GoneText);

    private async Task<IReadOnlyDictionary<int, Item>> LinkedItemsAsync(CancellationToken cancellationToken) =>
        (await items.ListAsync(cancellationToken)).Where(i => i is { IsActive: true, RmsMaterialId: not null }).ToDictionary(i => i.RmsMaterialId!.Value);

    private async Task<ProductionUnits> UnitsAsync(CancellationToken cancellationToken) =>
        new((await units.GetAllAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.Abbreviation));

    private async Task<ProductionRequisition> DetailAsync(Requisition r, CancellationToken cancellationToken)
    {
        var byId = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id);
        var unitsOf = await UnitsAsync(cancellationToken);
        var places = (await locations.GetAllAsync(cancellationToken)).ToDictionary(l => l.Id, l => l.Name);
        var released = await releases.OfRequisitionAsync(r.Id, cancellationToken);
        var lots = await stock.LotsByIdAsync([.. released.SelectMany(x => x.Lines).Where(l => l.LotId is not null).Select(l => l.LotId!.Value).Distinct()], cancellationToken);
        // Nobody approves one now (docs/adr/0041): what's released is what was asked, once it's released.
        var isReleased = r.Status is RequisitionStatus.PartlyReleased or RequisitionStatus.Released or RequisitionStatus.ClosedShort;
        return new(
            r.SourceId!.Value, r.Number!, r.Status, r.Reason, null, null,
            [.. r.Lines.Select(l => new ProductionRequisitionLine(
                byId[l.ItemId].RmsMaterialId ?? 0, byId[l.ItemId].Name, unitsOf.ToldIn(byId[l.ItemId]), unitsOf.Tell(byId[l.ItemId], l.StandardQuantity),
                isReleased ? unitsOf.Tell(byId[l.ItemId], l.StandardQuantity) : null, unitsOf.Tell(byId[l.ItemId], l.ReleasedStandardQuantity)))],
            // The lots released: a non-stocked item's line (docs/adr/0047) took none, and nothing of it comes back to stores.
            [.. released.SelectMany(x => x.Lines.Where(l => l.LotId is not null).OrderBy(l => l.SortOrder).Select(l => new ProductionLot(
                l.Id, x.Number, x.ReleasedOn, byId[l.ItemId].RmsMaterialId ?? 0, byId[l.ItemId].Name, lots[l.LotId!.Value].LotNumber, lots[l.LotId!.Value].ExpiryDate, places.GetValueOrDefault(l.LocationId, "?"),
                unitsOf.Tell(byId[l.ItemId], l.Quantity))))]);
    }
}
