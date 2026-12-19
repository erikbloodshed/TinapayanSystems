using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;

namespace TinapayanMMS.UseCases.StockControl;

/// <summary>A wastage report or adjustment as its list shows it.</summary>
public sealed record StockAdjustmentSummary(
    int Id, AdjustmentKind Kind, string? Number, AdjustmentStatus Status, DateOnly AdjustedOn, int CreatedByUserId, string CreatedBy, DateTime? UpdatedAt);

/// <summary>
/// A line: an item's lot at a place (no lot, on an adjustment, for a new one named by its number and expiry), what was on
/// hand there (the server's), and the change in standard units: below 0 for wastage, with its reason.
/// </summary>
public sealed record StockAdjustmentLineDetail(
    int ItemId, int? LotId, string LotNumber, DateOnly? ExpiryDate, int LocationId, string Sublocation, decimal Before, decimal Change, WastageReason? WastageReason,
    int? TypedInUnitId = null);

/// <summary>A wastage report or adjustment as its form edits it.</summary>
public sealed record StockAdjustmentDetail(
    int Id, AdjustmentKind Kind, string? Number, AdjustmentStatus Status, DateOnly AdjustedOn, string? Remarks, string? Reason, int CreatedByUserId,
    string? CreatedBy, string? PostedBy, DateTime? PostedAt, DateTime? UpdatedAt, IReadOnlyList<StockAdjustmentLineDetail> Lines);

public sealed record StockAdjustmentSaveRequest(StockAdjustmentDetail Adjustment, DateTime? OpenedSavedAt);

/// <summary>The wastage reports' and adjustments' reads, with Stock Control's View right.</summary>
public interface IStockAdjustmentQueries
{
    Task<IReadOnlyList<StockAdjustmentSummary>> ListAsync(AdjustmentKind kind, CancellationToken cancellationToken);

    Task<StockAdjustmentDetail> GetAsync(int id, CancellationToken cancellationToken);
}

/// <summary>
/// A wastage report's or adjustment's steps, with Stock Control's Edit right: Save keeps a draft, Post saves and posts it
/// at once (docs/adr/0041). Nothing waits for an approval.
/// </summary>
public interface IStockAdjustmentEditor
{
    Task<int> SaveAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Saves it, numbers it WR-YYYY-#### or ADJ-YYYY-####, and posts it: each line's change into or out of stock
    /// (StockPoster). It never changes after.
    /// </summary>
    Task<int> PostAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Deletes a draft that was never numbered.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IStockAdjustmentQueries"/>
internal sealed class StockAdjustmentQueries(IStockAdjustmentRepository adjustments, IUserRepository users, ICurrentUser current) : IStockAdjustmentQueries
{
    public const string GoneText = "That form isn't there any more. It may have been deleted on another PC.";

    public async Task<IReadOnlyList<StockAdjustmentSummary>> ListAsync(AdjustmentKind kind, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.StockControl);
        var names = await StockControlQueries.NamesAsync(users, cancellationToken);
        return [.. (await adjustments.ListAsync(cancellationToken)).Where(a => a.Kind == kind).Select(a => new StockAdjustmentSummary(
            a.Id, a.Kind, a.Number, a.Status, a.AdjustedOn, a.CreatedByUserId, names.GetValueOrDefault(a.CreatedByUserId, "?"), a.UpdatedAt))];
    }

    public async Task<StockAdjustmentDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.StockControl);
        var a = await adjustments.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        var names = await StockControlQueries.NamesAsync(users, cancellationToken);
        return new(
            a.Id, a.Kind, a.Number, a.Status, a.AdjustedOn, a.Remarks, a.Reason, a.CreatedByUserId, names.GetValueOrDefault(a.CreatedByUserId),
            a.PostedByUserId is { } by ? names.GetValueOrDefault(by) : null, a.PostedAt, a.UpdatedAt,
            [.. a.Lines.Select(l => new StockAdjustmentLineDetail(l.ItemId, l.LotId, l.LotNumber, l.ExpiryDate, l.LocationId, l.Sublocation, l.Before, l.Change, l.WastageReason))]);
    }
}

/// <inheritdoc cref="IStockAdjustmentEditor"/>
internal sealed class StockAdjustmentEditor(
    IUnitOfWork unitOfWork, IStockAdjustmentRepository adjustments, IItemRepository items, IStockReads reads, IFormNumberSource numbers, IStockPoster stock,
    ICurrentUser current, IChangeFeed changes, TimeProvider clock) : IStockAdjustmentEditor
{
    public async Task<int> SaveAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.StockControl);
        var id = await unitOfWork.RunAsync(async () => (await PrepareAsync(request, user.Id, cancellationToken)).Id, cancellationToken);
        changes.Published(ChangeArea.StockControl, id);
        return id;
    }

    public Task<int> PostAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken) => PostAsync(request, null, publishes: true, cancellationToken);

    /// <summary>
    /// Post, numbered <paramref name="number"/> where it was taken beforehand: an item's Storage table names its new lot
    /// after the adjustment (ItemStoragePosting). One posted within another's transaction leaves the change to be published
    /// by it (<paramref name="publishes"/> false), once it's committed, so no PC reads it before it's there.
    /// </summary>
    internal async Task<int> PostAsync(StockAdjustmentSaveRequest request, string? number, bool publishes, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.StockControl);
        var (id, itemIds) = await unitOfWork.RunAsync(
            async () =>
            {
                var found = await PrepareAsync(request, user.Id, cancellationToken);
                found.Number ??= number ?? await numbers.TakeNumberAsync(SeriesOf(found.Kind), found.AdjustedOn.Year, cancellationToken);
                var postings = new List<StockPosting>();
                foreach (var line in found.Lines)
                {
                    line.LotId ??= await stock.LotForAsync(line.ItemId, line.LotNumber, line.ExpiryDate, found.AdjustedOn, null, cancellationToken);
                    postings.Add(StockControlRules.Posting(found, line, line.LotId.Value));
                }

                await SetBeforeAsync(found.Lines, cancellationToken);
                found.Status = AdjustmentStatus.Posted;
                found.PostedByUserId = user.Id;
                found.PostedAt = clock.GetLocalNow().DateTime;
                await adjustments.SaveAsync(found, cancellationToken);
                await stock.PostAsync(postings, user.Id, cancellationToken);
                return (found.Id, found.Lines.Select(l => l.ItemId).Distinct().ToList());
            },
            cancellationToken);
        if (publishes)
        {
            Published(changes, id, itemIds);
        }

        return id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.StockControl);
        await unitOfWork.RunAsync(
            async () =>
            {
                var stored = await adjustments.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(StockAdjustmentQueries.GoneText);
                if (stored.Status != AdjustmentStatus.Draft || stored.Number is not null)
                {
                    throw new BusinessRuleException($"{stored.Number} is numbered, so it stays on record.");
                }

                await adjustments.DeleteAsync(id, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.StockControl, id);
    }

    /// <summary>What a posted adjustment changed, told to every PC.</summary>
    internal static void Published(IChangeFeed changes, int id, IEnumerable<int> itemIds)
    {
        changes.Published(ChangeArea.StockControl, id);
        changes.Published(ChangeArea.Stock, 0);
        foreach (var itemId in itemIds)
        {
            changes.Published(ChangeArea.Items, itemId);
        }
    }

    internal static string SeriesOf(AdjustmentKind kind) => kind == AdjustmentKind.Wastage ? FormNumbers.Wastage : FormNumbers.Adjustments;

    internal static string Words(AdjustmentStatus status) => status.ToString().ToLowerInvariant();

    // What's on hand at each line's lot and place now, as its Before.
    private async Task SetBeforeAsync(IReadOnlyList<StockAdjustmentLine> lines, CancellationToken cancellationToken)
    {
        foreach (var itemId in lines.Select(l => l.ItemId).Distinct())
        {
            var lots = await reads.LotsOfAsync(itemId, cancellationToken);
            foreach (var line in lines.Where(l => l.ItemId == itemId))
            {
                line.Before = lots.FirstOrDefault(l => l.LotId == line.LotId && l.LocationId == line.LocationId
                    && string.Equals(l.Sublocation, line.Sublocation, StringComparison.OrdinalIgnoreCase))?.Quantity ?? 0m;
            }
        }
    }

    private async Task<StockAdjustment> PrepareAsync(StockAdjustmentSaveRequest request, int userId, CancellationToken cancellationToken)
    {
        var d = request.Adjustment;
        var found = new StockAdjustment
        {
            Id = d.Id,
            Kind = d.Kind,
            AdjustedOn = d.AdjustedOn,
            Remarks = TextRules.Optional(d.Remarks, StockAdjustment.RemarksMaxLength, "the remarks"),
            CreatedByUserId = userId,
            Lines = [.. d.Lines.Select((l, i) => new StockAdjustmentLine
            {
                SortOrder = i + 1, ItemId = l.ItemId, LotId = l.LotId, LotNumber = l.LotNumber ?? string.Empty, ExpiryDate = l.ExpiryDate, LocationId = l.LocationId,
                Sublocation = l.Sublocation ?? string.Empty, Change = l.Change, WastageReason = l.WastageReason,
            })],
        };
        await LinesAsync(found, cancellationToken);
        await TypedIn.EnsureAsync(items, d.Lines.Select((l, i) => (i + 1, l.ItemId, l.TypedInUnitId)), cancellationToken);
        if (found.Id != 0)
        {
            // Locked first: of two Posts of one draft, the second waits, then finds it posted (saved since) and is refused.
            await adjustments.LockAsync(found.Id, cancellationToken);
            var stored = await adjustments.FindAsync(found.Id, cancellationToken) ?? throw new BusinessRuleException(StockAdjustmentQueries.GoneText);
            // One submitted for approval before (docs/adr/0041) is a draft like any other.
            if (stored.Status is not (AdjustmentStatus.Draft or AdjustmentStatus.Submitted) || stored.Kind != found.Kind)
            {
                throw new BusinessRuleException($"{stored.Number} is {Words(stored.Status)}, so it can't change.");
            }

            SavedVersionRules.EnsureNotSavedSince(stored.Number ?? "the draft", stored.UpdatedAt, request.OpenedSavedAt);
            found.CreatedByUserId = stored.CreatedByUserId;
            found.Number = stored.Number;
        }

        await SetBeforeAsync(found.Lines, cancellationToken);
        await adjustments.SaveAsync(found, cancellationToken);
        return found;
    }

    // Each line checked against its item, its lot named as the lot has it.
    private async Task LinesAsync(StockAdjustment found, CancellationToken cancellationToken)
    {
        if (found.Lines.Count == 0)
        {
            throw new BusinessRuleException(found.Kind == AdjustmentKind.Wastage ? "A wastage report needs a line: the lot that was wasted." : "An adjustment needs a line: the lot it changes.");
        }

        var known = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id);
        var lots = await reads.LotsByIdAsync([.. found.Lines.Where(l => l.LotId is not null).Select(l => l.LotId!.Value)], cancellationToken);
        foreach (var line in found.Lines)
        {
            var item = known.GetValueOrDefault(line.ItemId);
            if (StockControlRules.Check(found.Kind, line, item?.TracksExpiry ?? false) is { } problem)
            {
                throw new BusinessRuleException(problem);
            }

            if (item is null || (line.LotId is { } lotId && (!lots.TryGetValue(lotId, out var lot) || lot.ItemId != line.ItemId)))
            {
                throw new BusinessRuleException($"Line {line.SortOrder}: that item or lot isn't there any more. Pick it again.");
            }

            // A non-stocked item's lots from before (docs/adr/0047) can still be taken down, but nothing of it comes in: no
            // new lot opens, and no lot it has goes up.
            if ((line.LotId is null || line.Change > 0m) && !Receiving.ReceivingItems.IsStocked(item))
            {
                throw new BusinessRuleException($"Line {line.SortOrder}: {StockControlRules.NotStockedText(item.Name)}");
            }

            if (line.LotId is { } id)
            {
                line.LotNumber = lots[id].LotNumber;
                line.ExpiryDate = lots[id].ExpiryDate;
            }
        }
    }
}
