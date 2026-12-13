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

    /// <summary>Every item in use that's linked to a material of TinapayanRMS's, with what's in date on <paramref name="inDateOn"/>.</summary>
    Task<IReadOnlyList<ProductionStock>> GetStockAsync(DateOnly inDateOn, CancellationToken cancellationToken);

    /// <summary>
    /// Files a requisition as Submitted, under the id the sender gives it: the same id again files nothing more, and answers
    /// with the one filed. Refused, naming them all, for a material MMS has no item for or keeps in another unit.
    /// </summary>
    Task<ProductionRequisition> FileAsync(Guid sourceId, ProductionRequest request, CancellationToken cancellationToken);

    Task<ProductionRequisition> GetAsync(Guid sourceId, CancellationToken cancellationToken);

    /// <summary>Cancels one nothing has been released against; one cancelled already stays so.</summary>
    Task<ProductionRequisition> CancelAsync(Guid sourceId, ProductionCancel cancel, CancellationToken cancellationToken);

    /// <summary>Makes the draft return, under the id the sender gives it: the same id again makes nothing more.</summary>
    Task ReturnAsync(Guid sourceId, ProductionReturn missing, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IProductionDesk"/>
internal sealed class ProductionDesk(
    ICurrentApp app, RequisitionEditor requisitionEditor, StoresReturnEditor returnEditor, IRequisitionRepository requisitions, IReleaseRepository releases,
    IStoresReturnRepository returns, IItemRepository items, IUnitOfMeasureRepository units, ILocationRepository locations, IDepartmentRepository departments,
    IUserRepository users, IStockReads stock) : IProductionDesk
{
    public const string GoneText = "MMS has no requisition from this app under that id.";

    public async Task<ProductionStatus> GetStatusAsync(string version, CancellationToken cancellationToken)
    {
        var department = (await departments.GetAllAsync(cancellationToken)).Single(d => d.Id == app.Key.DepartmentId);
        return new(Status.ServerStatus.AppName, version, department.Name);
    }

    public async Task<IReadOnlyList<ProductionStock>> GetStockAsync(DateOnly inDateOn, CancellationToken cancellationToken)
    {
        var inDate = (await stock.AllLotsAsync(cancellationToken))
            .Where(l => l.ExpiryDate is not { } expiry || expiry >= inDateOn)
            .ToLookup(l => l.ItemId, l => l.Quantity);
        var promised = await requisitions.CommittedAsync(cancellationToken);
        var unitOf = await UnitsAsync(cancellationToken);
        return [.. (await LinkedItemsAsync(cancellationToken)).Values.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(i => new ProductionStock(i.RmsMaterialId!.Value, i.Name, unitOf[i.StandardUnitId], inDate[i.Id].Sum(), promised.GetValueOrDefault(i.Id)))];
    }

    public async Task<ProductionRequisition> FileAsync(Guid sourceId, ProductionRequest request, CancellationToken cancellationToken)
    {
        if (await requisitions.FindBySourceAsync(sourceId, cancellationToken) is { } filed)
        {
            return await DetailAsync(EnsureOurs(filed), cancellationToken);
        }

        var lines = await LinesAsync(request.Lines, cancellationToken);
        var by = TextRules.Required(request.RequestedBy, Release.ReceivedByMaxLength, "who asks for the materials");
        var remarks = TextRules.Optional(request.Remarks, Requisition.RemarksMaxLength - Release.ReceivedByMaxLength - 60, "the remarks");
        var detail = new RequisitionDetail(
            0, null, RequisitionStatus.Draft, request.RequestedOn, request.NeededOn, app.Key.DepartmentId, await IssueFromAsync(cancellationToken),
            $"Asked for by {by} in {app.Key.Name}.{(remarks is null ? string.Empty : " " + remarks)}", null, 0, null, null, null, null, lines);
        await requisitionEditor.SubmitAsync(new RequisitionSaveRequest(detail, null), sourceId, cancellationToken);
        return await GetAsync(sourceId, cancellationToken);
    }

    public async Task<ProductionRequisition> GetAsync(Guid sourceId, CancellationToken cancellationToken) =>
        await DetailAsync(await FindAsync(sourceId, cancellationToken), cancellationToken);

    public async Task<ProductionRequisition> CancelAsync(Guid sourceId, ProductionCancel cancel, CancellationToken cancellationToken)
    {
        var found = await FindAsync(sourceId, cancellationToken);
        if (found.Status != RequisitionStatus.Cancelled)
        {
            await requisitionEditor.CancelAsync(new RequisitionStep(found.Id, found.UpdatedAt, cancel.Reason), cancellationToken);
        }

        return await GetAsync(sourceId, cancellationToken);
    }

    public async Task ReturnAsync(Guid sourceId, ProductionReturn missing, CancellationToken cancellationToken)
    {
        if (await returns.HasSourceAsync(sourceId, cancellationToken))
        {
            return;
        }

        var requisition = await FindAsync(missing.RequisitionSourceId, cancellationToken);
        var released = (await releases.OfRequisitionAsync(requisition.Id, cancellationToken)).SelectMany(r => r.Lines).Select(l => l.Id).ToHashSet();
        if (missing.Lines.Any(l => !released.Contains(l.ReleaseLineId)))
        {
            throw new BusinessRuleException($"What's missing has to be of {requisition.Number}'s own releases.");
        }

        var by = TextRules.Required(missing.ReportedBy, Release.ReceivedByMaxLength, "who counted the materials in");
        var detail = new StoresReturnDetail(
            0, null, ReceiptStatus.Draft, missing.ReturnedOn, requisition.DepartmentId,
            $"Released against {requisition.Number} but not there when {by} counted it in, in {app.Key.Name}. Look into it, then post what's back in stock.", null, null, null,
            [.. missing.Lines.Select(l => new StoresReturnLineDetail(l.ReleaseLineId, l.Quantity))]);
        await returnEditor.SaveAsync(new StoresReturnSaveRequest(detail, null), sourceId, cancellationToken);
    }

    private async Task<Requisition> FindAsync(Guid sourceId, CancellationToken cancellationToken) =>
        EnsureOurs(await requisitions.FindBySourceAsync(sourceId, cancellationToken) ?? throw new BusinessRuleException(GoneText));

    // By the department, not the user, so a key made again for another user still finds what the last one filed.
    private Requisition EnsureOurs(Requisition found) =>
        found.DepartmentId == app.Key.DepartmentId ? found : throw new BusinessRuleException(GoneText);

    private async Task<IReadOnlyDictionary<int, Item>> LinkedItemsAsync(CancellationToken cancellationToken) =>
        (await items.ListAsync(cancellationToken)).Where(i => i is { IsActive: true, RmsMaterialId: not null }).ToDictionary(i => i.RmsMaterialId!.Value);

    private async Task<Dictionary<int, string>> UnitsAsync(CancellationToken cancellationToken) =>
        (await units.GetAllAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.Abbreviation);

    // Each material's item, in its standard unit. Nothing is guessed at or converted: everything that doesn't match is named.
    private async Task<IReadOnlyList<RequisitionLineDetail>> LinesAsync(IReadOnlyList<ProductionLine> asked, CancellationToken cancellationToken)
    {
        var linked = await LinkedItemsAsync(cancellationToken);
        var unitOf = await UnitsAsync(cancellationToken);
        var missing = asked.Where(l => !linked.ContainsKey(l.RmsMaterialId)).Select(l => l.Name).ToList();
        if (missing.Count > 0)
        {
            throw new BusinessRuleException(
                $"MMS has no item in use for {string.Join(", ", missing)}. Bring them in with Import from TinapayanRMS on MMS's Items screen, which links them.");
        }

        var otherUnit = asked.Where(l => !unitOf[linked[l.RmsMaterialId].StandardUnitId].Equals(l.Unit, StringComparison.OrdinalIgnoreCase))
            .Select(l => $"{l.Name} ({unitOf[linked[l.RmsMaterialId].StandardUnitId]} in MMS, {l.Unit} in TinapayanRMS)").ToList();
        return otherUnit.Count == 0
            ? [.. asked.Select(l => new RequisitionLineDetail(0, linked[l.RmsMaterialId].Id, linked[l.RmsMaterialId].StandardUnitId, l.Quantity))]
            : throw new BusinessRuleException($"MMS keeps these in another unit than TinapayanRMS: {string.Join(", ", otherUnit)}. Their standard unit in MMS has to be the same.");
    }

    // Where a new form of the key's user starts, as the screens have it: their default location, the shop's, or the first in use.
    private async Task<int> IssueFromAsync(CancellationToken cancellationToken)
    {
        var active = (await locations.GetAllAsync(cancellationToken)).Where(l => l.IsActive).ToList();
        var from = active.FirstOrDefault(l => l.Id == app.Key.User!.DefaultLocationId) ?? active.FirstOrDefault(l => l.IsDefault) ?? active.FirstOrDefault();
        return from?.Id ?? throw new BusinessRuleException("MMS has no location in use to release from (Settings → Locations).");
    }

    private async Task<ProductionRequisition> DetailAsync(Requisition r, CancellationToken cancellationToken)
    {
        var byId = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id);
        var unitOf = await UnitsAsync(cancellationToken);
        var places = (await locations.GetAllAsync(cancellationToken)).ToDictionary(l => l.Id, l => l.Name);
        var released = await releases.OfRequisitionAsync(r.Id, cancellationToken);
        var lots = await stock.LotsByIdAsync([.. released.SelectMany(x => x.Lines).Select(l => l.LotId).Distinct()], cancellationToken);
        var decidedBy = r.ApprovedByUserId is { } by ? (await users.FindAsync(by, cancellationToken))?.FullName : null;
        return new(
            r.SourceId!.Value, r.Number!, r.Status, r.Reason, decidedBy, r.ApprovedAt,
            [.. r.Lines.Select(l => new ProductionRequisitionLine(
                byId[l.ItemId].RmsMaterialId ?? 0, byId[l.ItemId].Name, unitOf[byId[l.ItemId].StandardUnitId], l.StandardQuantity, l.ApprovedStandardQuantity, l.ReleasedStandardQuantity))],
            [.. released.SelectMany(x => x.Lines.OrderBy(l => l.SortOrder).Select(l => new ProductionLot(
                l.Id, x.Number, x.ReleasedOn, byId[l.ItemId].RmsMaterialId ?? 0, byId[l.ItemId].Name, lots[l.LotId].LotNumber, lots[l.LotId].ExpiryDate, places.GetValueOrDefault(l.LocationId, "?"), l.Quantity)))]);
    }
}
