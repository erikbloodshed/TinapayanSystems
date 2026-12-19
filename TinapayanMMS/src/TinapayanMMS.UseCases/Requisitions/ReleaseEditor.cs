using System.Globalization;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.Requisitions;

/// <summary>
/// A lot proposed for a requisition's line: how much to take from it, in standard units, and whether it's elsewhere. No lot
/// for a non-stocked item (docs/adr/0047): all of it, from where the requisition is issued from.
/// </summary>
public sealed record ProposedPick(int? LotId, int LocationId, string Sublocation, decimal Quantity, bool IsElsewhere);

/// <summary>
/// A requisition's line as a release sees it: what's still to be released, in standard units; every lot of its item with
/// stock, at its place; and the lots proposed, earliest expiry first (ReleaseRules.ProposeLots). A non-stocked item
/// (<paramref name="IsStocked"/> false, docs/adr/0047) has no lots: it's released for the record, taking nothing out of stock.
/// </summary>
public sealed record ReleasePlanLine(
    int RequisitionLineId, int ItemId, int UnitId, decimal UomFactor, decimal Remaining, IReadOnlyList<LotAtPlace> Lots, IReadOnlyList<ProposedPick> Proposed,
    bool IsStocked = true);

/// <summary>A release as a requisition's form lists it.</summary>
public sealed record ReleaseSummary(int Id, string Number, DateOnly ReleasedOn, string ReceivedBy, string? PostedBy);

/// <summary>
/// What a release of a requisition starts from: its lines still to be released, the releases before, and whether the shop
/// allows a lot to go below 0 at its place (docs/adr/0022), which the panel warns of before it posts.
/// </summary>
public sealed record ReleasePlan(
    int RequisitionId, DateTime? SavedAt, IReadOnlyList<ReleasePlanLine> Lines, IReadOnlyList<ReleaseSummary> Earlier, bool AllowsNegativeStock);

/// <summary>
/// A release's line: how much of a lot at a place, in standard units, against a requisition's line; no lot for a non-stocked
/// item (docs/adr/0047), whose place is the requisition's.
/// </summary>
public sealed record ReleasePick(int RequisitionLineId, int? LotId, int LocationId, string Sublocation, decimal Quantity);

/// <summary>A release to post: the requisition as the form opened it (SavedVersionRules), who took the materials, and its lines.</summary>
public sealed record ReleaseRequest(
    int RequisitionId, DateTime? OpenedSavedAt, DateOnly ReleasedOn, string ReceivedBy, string? Remarks, IReadOnlyList<ReleasePick> Lines);

/// <summary>A requisition's releases, with Releases' View right.</summary>
public interface IReleaseQueries
{
    Task<ReleasePlan> GetPlanAsync(int requisitionId, CancellationToken cancellationToken);
}

/// <summary>Posting a release, MIS (docs/adr/0024), with Releases' Edit right.</summary>
public interface IReleaseEditor
{
    /// <summary>
    /// Posts it at once: numbered MIS-YYYY-####, its lots taken out of stock with the requisition's department (StockPoster,
    /// refused below 0), and counted against the requisition's lines, all of each, never part (docs/adr/0041). The
    /// requisition is numbered MRS-YYYY-#### if it isn't yet, and released. Its id.
    /// </summary>
    Task<int> PostAsync(ReleaseRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IReleaseQueries"/>
internal sealed class ReleaseQueries(
    IRequisitionRepository requisitions, IReleaseRepository releases, IItemRepository items, IStockReads stock, IUserRepository users,
    IStoresSettingsRepository settings, ICurrentUser current)
    : IReleaseQueries
{
    public async Task<ReleasePlan> GetPlanAsync(int requisitionId, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Releases);
        var found = await requisitions.FindAsync(requisitionId, cancellationToken) ?? throw new BusinessRuleException(RequisitionQueries.GoneText);
        var byId = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id);
        var lots = (await stock.AllLotsAsync(cancellationToken)).ToLookup(l => l.ItemId);
        var names = (await users.ListAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.FullName);
        var open = RequisitionRules.IsOpen(found.Status);
        return new(
            found.Id,
            found.UpdatedAt,
            [.. found.Lines.Where(l => open && RequisitionRules.Remaining(l) > 0m).Select(l => PlanLine(found, l, byId.GetValueOrDefault(l.ItemId), lots[l.ItemId]))],
            [.. (await releases.OfRequisitionAsync(requisitionId, cancellationToken)).Select(r =>
                new ReleaseSummary(r.Id, r.Number, r.ReleasedOn, r.ReceivedBy, names.GetValueOrDefault(r.PostedByUserId)))],
            await AllowsNegativeStockAsync(cancellationToken));
    }

    // A line still to be released, with its item's lots and those proposed; a non-stocked item's (docs/adr/0047) all of
    // it, with no lot, from where the requisition is issued from.
    private static ReleasePlanLine PlanLine(Requisition found, RequisitionLine l, Item? item, IEnumerable<LotAtPlace> lots)
    {
        var remaining = RequisitionRules.Remaining(l);
        if (item is { InventoryType: InventoryType.NonStocked })
        {
            return new ReleasePlanLine(
                l.Id, l.ItemId, l.UnitId, l.UomFactor, remaining, [], [new ProposedPick(null, found.IssueFromLocationId, string.Empty, remaining, false)], false);
        }

        var itemLots = lots.ToList();
        var proposed = ReleaseRules.ProposeLots(itemLots, found.IssueFromLocationId, item?.DefaultSublocation ?? string.Empty, found.NeededOn, remaining);
        return new ReleasePlanLine(
            l.Id, l.ItemId, l.UnitId, l.UomFactor, remaining, itemLots,
            [.. proposed.Select(p => new ProposedPick(p.Lot.LotId, p.Lot.LocationId, p.Lot.Sublocation, p.Quantity, p.IsElsewhere))]);
    }

    /// <summary>Whether the shop lets a lot go below 0 at its place (docs/adr/0022), which the Release panel warns of.</summary>
    private async Task<bool> AllowsNegativeStockAsync(CancellationToken cancellationToken) =>
        (await settings.GetAsync(cancellationToken)).AllowsNegativeStock;
}

/// <inheritdoc cref="IReleaseEditor"/>
internal sealed class ReleaseEditor(
    IUnitOfWork unitOfWork, IRequisitionRepository requisitions, IReleaseRepository releases, IItemRepository items, IStockReads lots, IStockPoster stock,
    IFormNumberSource numbers, ICurrentUser current, IChangeFeed changes, TimeProvider clock) : IReleaseEditor
{
    public async Task<int> PostAsync(ReleaseRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Releases);
        var receivedBy = TextRules.Required(request.ReceivedBy, Release.ReceivedByMaxLength, "who received the materials");
        var remarks = TextRules.Optional(request.Remarks, Release.RemarksMaxLength, "the remarks");
        if (request.Lines.Count == 0)
        {
            throw new BusinessRuleException("A release needs a line: a lot to take.");
        }

        var (id, itemIds) = await unitOfWork.RunAsync(() => ReleaseAsync(request, user.Id, receivedBy, remarks, cancellationToken), cancellationToken);
        changes.Published(ChangeArea.Releases, id);
        changes.Published(ChangeArea.Requisitions, request.RequisitionId);
        if (request.Lines.Any(l => l.LotId is not null))
        {
            changes.Published(ChangeArea.Stock, 0);
        }

        foreach (var itemId in itemIds)
        {
            changes.Published(ChangeArea.Items, itemId);
        }

        return id;
    }

    // Under the requisition's lock: the release numbered and added, its lots taken out of stock, the requisition's lines counted.
    private async Task<(int Id, List<int> ItemIds)> ReleaseAsync(
        ReleaseRequest request, int userId, string receivedBy, string? remarks, CancellationToken cancellationToken)
    {
        await requisitions.LockAsync(request.RequisitionId, cancellationToken);
        var found = await requisitions.FindAsync(request.RequisitionId, cancellationToken) ?? throw new BusinessRuleException(RequisitionQueries.GoneText);
        var number = found.Number ?? "The requisition";
        SavedVersionRules.EnsureNotSavedSince(number, found.UpdatedAt, request.OpenedSavedAt);
        if (!RequisitionRules.IsOpen(found.Status))
        {
            throw new BusinessRuleException($"{number} is {RequisitionEditor.Words(found.Status)}, so nothing is released against it.");
        }

        var release = new Release
        {
            RequisitionId = found.Id,
            ReleasedOn = request.ReleasedOn,
            DepartmentId = found.DepartmentId,
            ReceivedBy = receivedBy,
            Remarks = remarks,
            PostedByUserId = userId,
            PostedAt = clock.GetLocalNow().DateTime,
            Lines = await LinesAsync(request, found, cancellationToken),
        };
        release.Number = await numbers.TakeNumberAsync(FormNumbers.Releases, release.ReleasedOn.Year, cancellationToken);
        found.Number ??= await numbers.TakeNumberAsync(FormNumbers.Requisitions, found.RequestedOn.Year, cancellationToken);
        await releases.AddAsync(release, cancellationToken);
        await TakeOutAsync(release, userId, cancellationToken);
        foreach (var line in found.Lines)
        {
            line.ReleasedStandardQuantity += release.Lines.Where(l => l.RequisitionLineId == line.Id).Sum(l => l.Quantity);
        }

        found.Status = RequisitionStatus.Released;
        await requisitions.SaveAsync(found, cancellationToken);
        return (release.Id, release.Lines.Select(l => l.ItemId).Distinct().ToList());
    }

    // What the lots give, out of stock; a non-stocked item's line (docs/adr/0047) moves nothing.
    private Task TakeOutAsync(Release release, int userId, CancellationToken cancellationToken) => stock.PostAsync(
        [.. release.Lines.Where(l => l.LotId is not null).Select(l => new StockPosting(
            StockMovementType.Release, l.ItemId, l.LotId!.Value, l.Quantity, new StockPlace(l.LocationId, l.Sublocation), null,
            FormNumbers.Releases, release.Id, release.Number, release.DepartmentId, release.Remarks))],
        userId,
        cancellationToken);

    // The lines as asked, each a lot of its requisition line's item at a place with stock, in date on the day, each of the
    // requisition's lines taking all that's still to be released, no more and no less but for its unit's rounding (3.6667
    // packs of 3 is 11.0001 pcs, and 11 on hand releases it). StockPoster refuses one that takes a place below 0. A
    // non-stocked item's line (docs/adr/0047) takes no lot: it's released from the requisition's issue-from location.
    private async Task<List<ReleaseLine>> LinesAsync(ReleaseRequest request, Requisition found, CancellationToken cancellationToken)
    {
        var all = await items.ListAsync(cancellationToken);
        var names = all.ToDictionary(i => i.Id, i => i.Name);
        var unstocked = all.Where(i => !Receiving.ReceivingItems.IsStocked(i)).Select(i => i.Id).ToHashSet();
        var atPlaces = await lots.AllLotsAsync(cancellationToken);
        var lines = new List<ReleaseLine>();
        foreach (var (pick, i) in request.Lines.Select((p, i) => (p, i + 1)))
        {
            var line = found.Lines.FirstOrDefault(l => l.Id == pick.RequisitionLineId)
                ?? throw new BusinessRuleException($"Line {i}: that line isn't on {found.Number}. Open it again.");
            var name = names.GetValueOrDefault(line.ItemId, "the item");
            var quantity = Math.Round(pick.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
            if (quantity <= 0m || quantity > ItemRules.MaxQuantity)
            {
                throw new BusinessRuleException($"Line {i}: type how much of {name} is taken, above 0.");
            }

            if (unstocked.Contains(line.ItemId))
            {
                lines.Add(pick.LotId is null
                    ? new ReleaseLine
                    {
                        SortOrder = i, RequisitionLineId = line.Id, ItemId = line.ItemId, LotId = null, LocationId = found.IssueFromLocationId,
                        Sublocation = string.Empty, Quantity = quantity,
                    }
                    : throw new BusinessRuleException($"Line {i}: {name} isn't stocked, so it's released with no lot. Open the requisition again."));
                continue;
            }

            var sublocation = pick.Sublocation ?? string.Empty;
            var lot = atPlaces.FirstOrDefault(l => l.LotId == pick.LotId && l.ItemId == line.ItemId && l.LocationId == pick.LocationId
                    && string.Equals(l.Sublocation, sublocation, StringComparison.OrdinalIgnoreCase))
                ?? throw new BusinessRuleException($"Line {i}: that lot of {name} has nothing left at that place. Pick another.");
            if (!ReleaseRules.IsInDate(lot.ExpiryDate, request.ReleasedOn))
            {
                throw new BusinessRuleException(
                    $"Line {i}: lot {lot.LotNumber} of {name} expired on {lot.ExpiryDate!.Value.ToString("MMM d, yyyy", CultureInfo.CurrentCulture)}. Pick another lot.");
            }

            lines.Add(new ReleaseLine
            {
                SortOrder = i, RequisitionLineId = line.Id, ItemId = line.ItemId, LotId = lot.LotId, LocationId = lot.LocationId, Sublocation = lot.Sublocation, Quantity = quantity,
            });
        }

        foreach (var line in found.Lines)
        {
            var taken = lines.Where(l => l.RequisitionLineId == line.Id).Sum(l => l.Quantity);
            var remaining = RequisitionRules.Remaining(line);
            if (Math.Abs(taken - remaining) > UnitConversionRules.RoundingOf(line.UomFactor))
            {
                throw new BusinessRuleException(taken < remaining
                    ? $"{names.GetValueOrDefault(line.ItemId, "An item")}: {taken:#,0.####} picked of the {remaining:#,0.####} to release. A requisition is released all at once: pick the rest, or change its quantity to what's released."
                    : $"{names.GetValueOrDefault(line.ItemId, "An item")}: {taken:#,0.####} is more than the {remaining:#,0.####} to release.");
            }
        }

        return lines;
    }
}
