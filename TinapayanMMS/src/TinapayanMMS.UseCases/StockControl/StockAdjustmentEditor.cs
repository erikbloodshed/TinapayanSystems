using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.UseCases.Stock;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Saving;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.UseCases.StockControl;

/// <summary>A wastage report or adjustment as its list shows it.</summary>
public sealed record StockAdjustmentSummary(
    int Id, AdjustmentKind Kind, string? Number, AdjustmentStatus Status, DateOnly AdjustedOn, int CreatedByUserId, string CreatedBy, DateTime? UpdatedAt);

/// <summary>
/// A line: an item at a place (docs/adr/0049), what was on hand there (the server's), and the change in standard units:
/// below 0 for wastage, with its reason.
/// </summary>
public sealed record StockAdjustmentLineDetail(
    int ItemId, int LocationId, string Sublocation, decimal Before, decimal Change, WastageReason? WastageReason, int? TypedInUnitId = null);

/// <summary>A wastage report or adjustment as its form edits it.</summary>
public sealed record StockAdjustmentDetail(
    int Id, AdjustmentKind Kind, string? Number, AdjustmentStatus Status, DateOnly AdjustedOn, string? Remarks, string? Reason, int CreatedByUserId,
    string? CreatedBy, string? PostedBy, DateTime? PostedAt, DateTime? UpdatedAt, IReadOnlyList<StockAdjustmentLineDetail> Lines);

/// <param name="SaveKey">A new one's own, the same each time it's sent (docs/adr/0054).</param>
public sealed record StockAdjustmentSaveRequest(StockAdjustmentDetail Adjustment, DateTime? OpenedSavedAt, Guid? SaveKey = null);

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
        return [.. (await adjustments.ListAsync(kind, cancellationToken)).Select(a => new StockAdjustmentSummary(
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
            [.. a.Lines.Select(l => new StockAdjustmentLineDetail(l.ItemId, l.LocationId, l.Sublocation, l.Before, l.Change, l.WastageReason))]);
    }
}

/// <inheritdoc cref="IStockAdjustmentEditor"/>
internal sealed class StockAdjustmentEditor(
    IUnitOfWork unitOfWork, IStockAdjustmentRepository adjustments, IItemRepository items, IStockReads reads, IFormNumberSource numbers, IStockPoster stock,
    ICurrentUser current, IChangeFeed changes, TimeProvider clock, SaveOnce once) : IStockAdjustmentEditor
{
    public async Task<int> SaveAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.StockControl);
        var id = await OnceAsync(AdjustmentStatus.Draft, request, async () => (await PrepareAsync(request, user.Id, cancellationToken)).Id, cancellationToken);
        changes.Published(ChangeArea.StockControl, id);
        return id;
    }

    // A new one is made once, however often its save is sent (docs/adr/0054).
    private Task<int> OnceAsync(AdjustmentStatus left, StockAdjustmentSaveRequest request, Func<Task<int>> save, CancellationToken cancellationToken) =>
        once.RunAsync(
            request.SaveKey, left, request, StockControlWireJson.Default.StockAdjustmentSaveRequest, async id => (await adjustments.FindAsync(id, cancellationToken))?.Status,
            save, cancellationToken);

    public Task<int> PostAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken) => PostAsync(request, null, publishes: true, cancellationToken);

    /// <summary>
    /// Post, numbered <paramref name="number"/> where it was taken beforehand, as an item's Storage table takes it
    /// (ItemStoragePosting). One posted within another's transaction leaves the change to be published
    /// by it (<paramref name="publishes"/> false), once it's committed, so no PC reads it before it's there.
    /// </summary>
    internal async Task<int> PostAsync(StockAdjustmentSaveRequest request, string? number, bool publishes, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.StockControl);
        IReadOnlyList<int> itemIds = [];
        var id = await OnceAsync(
            AdjustmentStatus.Posted, request,
            async () =>
            {
                var found = await PrepareAsync(request, user.Id, cancellationToken);
                found.Number ??= number ?? await numbers.TakeNumberAsync(SeriesOf(found.Kind), found.AdjustedOn.Year, cancellationToken);
                List<StockPosting> postings = [.. found.Lines.Select(l => StockControlRules.Posting(found, l))];

                await SetBeforeAsync(found.Lines, cancellationToken);
                found.Status = AdjustmentStatus.Posted;
                found.PostedByUserId = user.Id;
                found.PostedAt = clock.GetLocalNow().DateTime;
                await adjustments.SaveAsync(found, cancellationToken);
                await stock.PostAsync(postings, user.Id, cancellationToken);
                itemIds = [.. found.Lines.Select(l => l.ItemId).Distinct()];
                return found.Id;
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

    // What's on hand at each line's place now, as its Before; of two lines at one place, the second's is what the first leaves.
    private async Task SetBeforeAsync(IReadOnlyList<StockAdjustmentLine> lines, CancellationToken cancellationToken)
    {
        foreach (var itemId in lines.Select(l => l.ItemId).Distinct())
        {
            var held = (await reads.StockOfAsync(itemId, cancellationToken)).ToDictionary(p => (p.LocationId, p.Sublocation.ToUpperInvariant()), p => p.Quantity);
            foreach (var line in lines.Where(l => l.ItemId == itemId))
            {
                var place = (line.LocationId, line.Sublocation.ToUpperInvariant());
                line.Before = held.GetValueOrDefault(place);
                held[place] = line.Before + line.Change;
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
                SortOrder = i + 1, ItemId = l.ItemId, LocationId = l.LocationId, Sublocation = l.Sublocation ?? string.Empty, Change = l.Change, WastageReason = l.WastageReason,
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

    // Each line checked against its item.
    private async Task LinesAsync(StockAdjustment found, CancellationToken cancellationToken)
    {
        if (found.Lines.Count == 0)
        {
            throw new BusinessRuleException(found.Kind == AdjustmentKind.Wastage ? "A wastage report needs a line: the item that was wasted." : "An adjustment needs a line: the item it changes.");
        }

        var known = (await items.ListAsync(cancellationToken)).ToDictionary(i => i.Id);
        foreach (var line in found.Lines)
        {
            if (StockControlRules.Check(found.Kind, line) is { } problem)
            {
                throw new BusinessRuleException(problem);
            }

            if (known.GetValueOrDefault(line.ItemId) is not { } item)
            {
                throw new BusinessRuleException($"Line {line.SortOrder}: that item isn't there any more. Select it again.");
            }

            // A non-stocked item's stock from before (docs/adr/0047) can still be taken down, but nothing of it comes in.
            if (line.Change > 0m && !Receiving.ReceivingItems.IsStocked(item))
            {
                throw new BusinessRuleException($"Line {line.SortOrder}: {StockControlRules.NotStockedText(item.Name)}");
            }
        }
    }
}
