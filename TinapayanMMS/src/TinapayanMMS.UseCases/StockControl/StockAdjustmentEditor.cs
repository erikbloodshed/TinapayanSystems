using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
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
    int ItemId, int? LotId, string LotNumber, DateOnly? ExpiryDate, int LocationId, string Sublocation, decimal Before, decimal Change, WastageReason? WastageReason);

/// <summary>A wastage report or adjustment as its form edits it.</summary>
public sealed record StockAdjustmentDetail(
    int Id, AdjustmentKind Kind, string? Number, AdjustmentStatus Status, DateOnly AdjustedOn, string? Remarks, string? Reason, int CreatedByUserId,
    string? CreatedBy, string? PostedBy, DateTime? PostedAt, DateTime? UpdatedAt, IReadOnlyList<StockAdjustmentLineDetail> Lines);

public sealed record StockAdjustmentSaveRequest(StockAdjustmentDetail Adjustment, DateTime? OpenedSavedAt);

/// <summary>An approval or a decline (with why) of the version the form opened.</summary>
public sealed record StockAdjustmentStep(int Id, DateTime? OpenedSavedAt, string? Reason = null);

/// <summary>The wastage reports' and adjustments' reads, with Stock Control's View right.</summary>
public interface IStockAdjustmentQueries
{
    Task<IReadOnlyList<StockAdjustmentSummary>> ListAsync(AdjustmentKind kind, CancellationToken cancellationToken);

    Task<StockAdjustmentDetail> GetAsync(int id, CancellationToken cancellationToken);
}

/// <summary>
/// A wastage report's or adjustment's steps: Save and Submit with Stock Control's Edit right; Approve, which posts it, and
/// Decline with its Approve right, by someone who didn't raise it (docs/adr/0024).
/// </summary>
public interface IStockAdjustmentEditor
{
    Task<int> SaveAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Saves it and sends it for approval, numbered WR-YYYY-#### or ADJ-YYYY-####.</summary>
    Task<int> SubmitAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Approves and posts it: each line's change into or out of stock (StockPoster); it never changes after.</summary>
    Task ApproveAsync(StockAdjustmentStep step, CancellationToken cancellationToken);

    Task DeclineAsync(StockAdjustmentStep step, CancellationToken cancellationToken);

    /// <summary>Deletes a draft that was never submitted.</summary>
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

    public async Task<int> SubmitAsync(StockAdjustmentSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.StockControl);
        var id = await unitOfWork.RunAsync(
            async () =>
            {
                var found = await PrepareAsync(request, user.Id, cancellationToken);
                found.Number ??= await numbers.TakeNumberAsync(SeriesOf(found.Kind), found.AdjustedOn.Year, cancellationToken);
                found.Status = AdjustmentStatus.Submitted;
                await adjustments.SaveAsync(found, cancellationToken);
                return found.Id;
            },
            cancellationToken);
        changes.Published(ChangeArea.StockControl, id);
        return id;
    }

    public async Task ApproveAsync(StockAdjustmentStep step, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanApprove(user, AccessArea.StockControl);
        var itemIds = await unitOfWork.RunAsync(
            async () =>
            {
                var stored = await DecidingAsync(step, user.Id, cancellationToken);
                var postings = new List<StockPosting>();
                foreach (var line in stored.Lines)
                {
                    line.LotId ??= await stock.LotForAsync(line.ItemId, line.LotNumber, line.ExpiryDate, stored.AdjustedOn, null, cancellationToken);
                    postings.Add(StockControlRules.Posting(stored, line, line.LotId.Value));
                }

                await SetBeforeAsync(stored.Lines, cancellationToken);
                stored.Status = AdjustmentStatus.Posted;
                stored.PostedByUserId = user.Id;
                stored.PostedAt = clock.GetLocalNow().DateTime;
                await adjustments.SaveAsync(stored, cancellationToken);
                await stock.PostAsync(postings, user.Id, cancellationToken);
                return stored.Lines.Select(l => l.ItemId).Distinct().ToList();
            },
            cancellationToken);
        changes.Published(ChangeArea.StockControl, step.Id);
        changes.Published(ChangeArea.Stock, 0);
        foreach (var itemId in itemIds)
        {
            changes.Published(ChangeArea.Items, itemId);
        }
    }

    public async Task DeclineAsync(StockAdjustmentStep step, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanApprove(user, AccessArea.StockControl);
        await unitOfWork.RunAsync(
            async () =>
            {
                var stored = await DecidingAsync(step, user.Id, cancellationToken);
                stored.Reason = TextRules.Required(step.Reason, StockAdjustment.ReasonMaxLength, "why it's declined");
                stored.Status = AdjustmentStatus.Declined;
                stored.PostedByUserId = user.Id;
                stored.PostedAt = clock.GetLocalNow().DateTime;
                await adjustments.SaveAsync(stored, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.StockControl, step.Id);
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
                    throw new BusinessRuleException($"{stored.Number} was submitted, so it stays on record.");
                }

                await adjustments.DeleteAsync(id, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.StockControl, id);
    }

    internal static string SeriesOf(AdjustmentKind kind) => kind == AdjustmentKind.Wastage ? FormNumbers.Wastage : FormNumbers.Adjustments;

    internal static string Words(AdjustmentStatus status) => status.ToString().ToLowerInvariant();

    // The stored form a decision is on: submitted, raised by someone else, and as the form opened it.
    private async Task<StockAdjustment> DecidingAsync(StockAdjustmentStep step, int userId, CancellationToken cancellationToken)
    {
        var stored = await adjustments.FindAsync(step.Id, cancellationToken) ?? throw new BusinessRuleException(StockAdjustmentQueries.GoneText);
        if (stored.Status != AdjustmentStatus.Submitted)
        {
            throw new BusinessRuleException($"{stored.Number ?? "That form"} is {Words(stored.Status)}, so it isn't waiting for a decision.");
        }

        ApprovalRules.EnsureNotRaiser(userId, stored.CreatedByUserId, stored.Number ?? "it");
        SavedVersionRules.EnsureNotSavedSince(stored.Number ?? "the form", stored.UpdatedAt, step.OpenedSavedAt);
        return stored;
    }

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
        if (found.Id != 0)
        {
            var stored = await adjustments.FindAsync(found.Id, cancellationToken) ?? throw new BusinessRuleException(StockAdjustmentQueries.GoneText);
            if (stored.Status != AdjustmentStatus.Draft || stored.Kind != found.Kind)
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

            if (line.LotId is { } id)
            {
                line.LotNumber = lots[id].LotNumber;
                line.ExpiryDate = lots[id].ExpiryDate;
            }
        }
    }
}
