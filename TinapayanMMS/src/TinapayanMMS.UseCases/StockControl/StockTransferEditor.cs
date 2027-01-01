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

/// <summary>A stock transfer as its list shows it.</summary>
public sealed record StockTransferSummary(int Id, string? Number, ReceiptStatus Status, DateOnly TransferredOn, string? Remarks, DateTime? UpdatedAt);

/// <summary>A transfer's line: how much of an item, in standard units, from its place to another (docs/adr/0049).</summary>
public sealed record StockTransferLineDetail(
    int ItemId, int FromLocationId, string FromSublocation, int ToLocationId, string ToSublocation, decimal Quantity, int? TypedInUnitId = null);

/// <summary>A stock transfer as its form edits it; a draft has no number.</summary>
public sealed record StockTransferDetail(
    int Id, string? Number, ReceiptStatus Status, DateOnly TransferredOn, string? Remarks, string? PostedBy, DateTime? PostedAt, DateTime? UpdatedAt,
    IReadOnlyList<StockTransferLineDetail> Lines);

/// <param name="SaveKey">A new one's own, the same each time it's sent (docs/adr/0054).</param>
public sealed record StockTransferSaveRequest(StockTransferDetail Transfer, DateTime? OpenedSavedAt, Guid? SaveKey = null);

/// <summary>The transfers' reads, with Stock Control's View right.</summary>
public interface IStockTransferQueries
{
    Task<IReadOnlyList<StockTransferSummary>> ListAsync(CancellationToken cancellationToken);

    Task<StockTransferDetail> GetAsync(int id, CancellationToken cancellationToken);
}

/// <summary>A transfer's Save, Post and Delete, with Stock Control's Edit right.</summary>
public interface IStockTransferEditor
{
    Task<int> SaveAsync(StockTransferSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Saves and posts it: numbered ST-YYYY-####, each line's item moved to its new place (StockPoster). It never changes after.</summary>
    Task<int> PostAsync(StockTransferSaveRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IStockTransferQueries"/>
internal sealed class StockTransferQueries(IStockTransferRepository transfers, IUserRepository users, ICurrentUser current) : IStockTransferQueries
{
    public const string GoneText = "That transfer no longer exists. It may have been deleted on another computer.";

    public async Task<IReadOnlyList<StockTransferSummary>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.StockControl);
        return [.. (await transfers.ListAsync(cancellationToken)).Select(t => new StockTransferSummary(t.Id, t.Number, t.Status, t.TransferredOn, t.Remarks, t.UpdatedAt))];
    }

    public async Task<StockTransferDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.StockControl);
        var t = await transfers.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        var postedBy = t.PostedByUserId is { } by ? (await users.FindAsync(by, cancellationToken))?.FullName : null;
        return new(
            t.Id, t.Number, t.Status, t.TransferredOn, t.Remarks, postedBy, t.PostedAt, t.UpdatedAt,
            [.. t.Lines.Select(l => new StockTransferLineDetail(
                l.ItemId, l.FromLocationId, l.FromSublocation, l.ToLocationId, l.ToSublocation, l.Quantity))]);
    }
}

/// <inheritdoc cref="IStockTransferEditor"/>
internal sealed class StockTransferEditor(
    IUnitOfWork unitOfWork, IStockTransferRepository transfers, ILocationRepository locations, IItemRepository items, IFormNumberSource numbers, IStockPoster stock,
    ICurrentUser current, IChangeFeed changes, TimeProvider clock, SaveOnce once) : IStockTransferEditor
{
    public const string PostedText = "A posted transfer never changes. Move it back with another transfer.";

    public async Task<int> SaveAsync(StockTransferSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.StockControl);
        var id = await OnceAsync(ReceiptStatus.Draft, request, async () => (await PrepareAsync(request, user.Id, cancellationToken)).Id, cancellationToken);
        changes.Published(ChangeArea.StockControl, id);
        return id;
    }

    public async Task<int> PostAsync(StockTransferSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.StockControl);
        IReadOnlyList<int> itemIds = [];
        var id = await OnceAsync(
            ReceiptStatus.Posted, request,
            async () =>
            {
                var found = await PrepareAsync(request, user.Id, cancellationToken);
                found.Number = await numbers.TakeNumberAsync(FormNumbers.Transfers, found.TransferredOn.Year, cancellationToken);
                found.Status = ReceiptStatus.Posted;
                found.PostedByUserId = user.Id;
                found.PostedAt = clock.GetLocalNow().DateTime;
                await transfers.SaveAsync(found, cancellationToken);
                await stock.PostAsync([.. found.Lines.Select(l => StockControlRules.Posting(found, l))], user.Id, cancellationToken);
                itemIds = [.. found.Lines.Select(l => l.ItemId).Distinct()];
                return found.Id;
            },
            cancellationToken);
        changes.Published(ChangeArea.StockControl, id);
        changes.Published(ChangeArea.Stock, 0);
        foreach (var itemId in itemIds)
        {
            changes.Published(ChangeArea.Items, itemId);
        }

        return id;
    }

    // A new one is made once, however often its save is sent (docs/adr/0054).
    private Task<int> OnceAsync(ReceiptStatus left, StockTransferSaveRequest request, Func<Task<int>> save, CancellationToken cancellationToken) =>
        once.RunAsync(
            request.SaveKey, left, request, StockControlWireJson.Default.StockTransferSaveRequest, async id => (await transfers.FindAsync(id, cancellationToken))?.Status,
            save, cancellationToken);

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.StockControl);
        await unitOfWork.RunAsync(
            async () =>
            {
                var stored = await transfers.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(StockTransferQueries.GoneText);
                if (stored.Status != ReceiptStatus.Draft)
                {
                    throw new BusinessRuleException(PostedText);
                }

                await transfers.DeleteAsync(id, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.StockControl, id);
    }

    private async Task<StockTransfer> PrepareAsync(StockTransferSaveRequest request, int userId, CancellationToken cancellationToken)
    {
        var d = request.Transfer;
        var found = new StockTransfer
        {
            Id = d.Id,
            TransferredOn = d.TransferredOn,
            Remarks = TextRules.Optional(d.Remarks, StockTransfer.RemarksMaxLength, "the remarks"),
            CreatedByUserId = userId,
            Lines = [.. d.Lines.Select((l, i) => new StockTransferLine
            {
                SortOrder = i + 1, ItemId = l.ItemId, FromLocationId = l.FromLocationId, FromSublocation = l.FromSublocation ?? string.Empty,
                ToLocationId = l.ToLocationId, ToSublocation = l.ToSublocation ?? string.Empty, Quantity = l.Quantity,
            })],
        };
        if (found.Lines.Count == 0)
        {
            throw new BusinessRuleException("A transfer needs a line: the item that moves.");
        }

        await TypedIn.EnsureAsync(items, d.Lines.Select((l, i) => (i + 1, l.ItemId, l.TypedInUnitId)), cancellationToken);
        var active = (await locations.GetAllAsync(cancellationToken)).Where(l => l.IsActive).Select(l => l.Id).ToHashSet();
        foreach (var line in found.Lines)
        {
            if (StockControlRules.Check(line) is { } problem)
            {
                throw new BusinessRuleException(problem);
            }

            if (!active.Contains(line.ToLocationId))
            {
                throw new BusinessRuleException($"Line {line.SortOrder}: that location is not in use. Select another.");
            }
        }

        if (found.Id != 0)
        {
            var stored = await transfers.FindAsync(found.Id, cancellationToken) ?? throw new BusinessRuleException(StockTransferQueries.GoneText);
            if (stored.Status != ReceiptStatus.Draft)
            {
                throw new BusinessRuleException(PostedText);
            }

            SavedVersionRules.EnsureNotSavedSince("the draft transfer", stored.UpdatedAt, request.OpenedSavedAt);
            found.CreatedByUserId = stored.CreatedByUserId;
        }

        await transfers.SaveAsync(found, cancellationToken);
        return found;
    }
}
