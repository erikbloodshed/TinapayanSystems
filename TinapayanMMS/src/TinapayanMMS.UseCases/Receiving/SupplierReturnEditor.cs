using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.UseCases.Receiving;

/// <summary>A return to the supplier as the Returns to Supplier screen lists it.</summary>
public sealed record SupplierReturnSummary(int Id, string? Number, ReceiptStatus Status, DateOnly ReturnedOn, int SupplierId, string Supplier, DateTime? UpdatedAt);

/// <summary>
/// A return's line: a lot of an item at a place, and how much of it goes back, in standard units; on a return made on a
/// purchase order, the receipt line whose goods go back.
/// </summary>
public sealed record SupplierReturnLineDetail(int ItemId, int LotId, int LocationId, string Sublocation, decimal Quantity, int? ReceiptLineId = null);

/// <summary>A return to the supplier as its form edits it; one made on a purchase order names it.</summary>
public sealed record SupplierReturnDetail(
    int Id, string? Number, ReceiptStatus Status, DateOnly ReturnedOn, int SupplierId, string? Reason, string? PostedBy, DateTime? PostedAt, DateTime? UpdatedAt,
    IReadOnlyList<SupplierReturnLineDetail> Lines, int? PurchaseOrderId = null, string? PurchaseOrderNumber = null);

public sealed record SupplierReturnSaveRequest(SupplierReturnDetail Return, DateTime? OpenedSavedAt);

/// <summary>What a return's form picks from: the items, their units, the suppliers, and every lot with stock at its place.</summary>
public sealed record SupplierReturnChoices(
    IReadOnlyList<ReceivingItemChoice> Items, IReadOnlyList<UnitOfMeasureDetail> Units, IReadOnlyList<Choice> Suppliers, IReadOnlyList<LotAtPlace> Lots);

/// <summary>The Returns to Supplier screen's reads, with Receiving's View right.</summary>
public interface ISupplierReturnQueries
{
    Task<IReadOnlyList<SupplierReturnSummary>> ListAsync(CancellationToken cancellationToken);

    Task<SupplierReturnDetail> GetAsync(int id, CancellationToken cancellationToken);

    Task<SupplierReturnChoices> GetChoicesAsync(CancellationToken cancellationToken);
}

/// <summary>A return to the supplier's Save, Post and Delete, with Receiving's Edit right.</summary>
public interface ISupplierReturnEditor
{
    Task<int> SaveAsync(SupplierReturnSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Saves and posts it: numbered RTV-YYYY-####, its lines taken out of stock (StockPoster). It never changes after.</summary>
    Task<int> PostAsync(SupplierReturnSaveRequest request, CancellationToken cancellationToken);

    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="ISupplierReturnQueries"/>
internal sealed class SupplierReturnQueries(
    ISupplierReturnRepository returns, IItemRepository items, IUnitOfMeasureRepository units, ISupplierRepository suppliers, IStockReads stock,
    IUserRepository users, IPurchaseOrderRepository orders, ICurrentUser current) : ISupplierReturnQueries
{
    public const string GoneText = "That return isn't there any more. It may have been deleted on another PC.";

    public async Task<IReadOnlyList<SupplierReturnSummary>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Receiving);
        var names = (await suppliers.ListAsync(cancellationToken)).ToDictionary(s => s.Id, s => s.Name);
        return [.. (await returns.ListAsync(cancellationToken)).Where(r => r.Status == ReceiptStatus.Posted || r.PurchaseOrderId is null).Select(r =>
            new SupplierReturnSummary(r.Id, r.Number, r.Status, r.ReturnedOn, r.SupplierId, names.GetValueOrDefault(r.SupplierId, "?"), r.UpdatedAt))];
    }

    public async Task<SupplierReturnDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Receiving);
        var found = await returns.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        var postedBy = found.PostedByUserId is { } by ? (await users.FindAsync(by, cancellationToken))?.FullName : null;
        var order = found.PurchaseOrderId is { } orderId ? await orders.FindAsync(orderId, cancellationToken) : null;
        return new(
            found.Id, found.Number, found.Status, found.ReturnedOn, found.SupplierId, found.Reason, postedBy, found.PostedAt, found.UpdatedAt,
            [.. found.Lines.Select(l => new SupplierReturnLineDetail(l.ItemId, l.LotId, l.LocationId, l.Sublocation, l.Quantity, l.ReceiptLineId))],
            found.PurchaseOrderId, order?.Number);
    }

    public async Task<SupplierReturnChoices> GetChoicesAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Receiving);
        return new(
            [.. (await items.ListAsync(cancellationToken)).Select(i => new ReceivingItemChoice(
                i.Id, i.Code, i.Name, i.IsActive, i.TracksExpiry, i.ShelfLifeDays, i.DefaultLocationId, i.DefaultSublocation,
                i.StandardUnitId, i.PurchasingUnitId, i.PurchasingFactor, i.IssuingUnitId, i.IssuingFactor))],
            [.. (await units.GetAllAsync(cancellationToken)).Select(u => new UnitOfMeasureDetail(u.Id, u.Name, u.Abbreviation))],
            [.. (await suppliers.ListAsync(cancellationToken)).Select(s => new Choice(s.Id, s.Name, s.IsActive))],
            await stock.AllLotsAsync(cancellationToken));
    }
}

/// <inheritdoc cref="ISupplierReturnEditor"/>
internal sealed class SupplierReturnEditor(
    IUnitOfWork unitOfWork, ISupplierReturnRepository returns, IReceiptRepository receipts, IFormNumberSource numbers, IStockPoster stock,
    ICurrentUser current, IChangeFeed changes, TimeProvider clock) : ISupplierReturnEditor
{
    public const string PostedText = "A posted return never changes. Put a mistake right with an adjustment.";

    public const string OnTheOrderText = "Goods sent back from a purchase order go on its Return tab. Open the order to return them.";

    public async Task<int> SaveAsync(SupplierReturnSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Receiving);
        var id = await unitOfWork.RunAsync(async () => (await PrepareAsync(request, user.Id, cancellationToken)).Id, cancellationToken);
        changes.Published(ChangeArea.Receiving, id);
        return id;
    }

    public async Task<int> PostAsync(SupplierReturnSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Receiving);
        var (id, itemIds) = await unitOfWork.RunAsync(
            async () =>
            {
                var found = await PrepareAsync(request, user.Id, cancellationToken);
                found.Number = await numbers.TakeNumberAsync(FormNumbers.SupplierReturns, found.ReturnedOn.Year, cancellationToken);
                found.Status = ReceiptStatus.Posted;
                found.PostedByUserId = user.Id;
                found.PostedAt = clock.GetLocalNow().DateTime;
                await returns.SaveAsync(found, cancellationToken);
                await stock.PostAsync(
                    [.. found.Lines.Select(l => new StockPosting(
                        StockMovementType.SupplierReturn, l.ItemId, l.LotId, l.Quantity, new StockPlace(l.LocationId, l.Sublocation), null,
                        FormNumbers.SupplierReturns, found.Id, found.Number, Remarks: found.Reason))],
                    user.Id,
                    cancellationToken);
                return (found.Id, found.Lines.Select(l => l.ItemId).Distinct().ToList());
            },
            cancellationToken);
        changes.Published(ChangeArea.Receiving, id);
        changes.Published(ChangeArea.Stock, 0);
        foreach (var itemId in itemIds)
        {
            changes.Published(ChangeArea.Items, itemId);
        }

        return id;
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Receiving);
        await unitOfWork.RunAsync(
            async () =>
            {
                var stored = await returns.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(SupplierReturnQueries.GoneText);
                if (stored.Status != ReceiptStatus.Draft)
                {
                    throw new BusinessRuleException(PostedText);
                }

                if (stored.PurchaseOrderId is not null)
                {
                    throw new BusinessRuleException(OnTheOrderText);
                }

                await returns.DeleteAsync(id, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.Receiving, id);
    }

    private async Task<SupplierReturn> PrepareAsync(SupplierReturnSaveRequest request, int userId, CancellationToken cancellationToken)
    {
        var d = request.Return;
        var found = new SupplierReturn
        {
            Id = d.Id,
            ReturnedOn = d.ReturnedOn,
            SupplierId = d.SupplierId,
            Reason = TextRules.Required(d.Reason, SupplierReturn.ReasonMaxLength, "why it goes back"),
            CreatedByUserId = userId,
            Lines = [.. d.Lines.Select((l, i) => new SupplierReturnLine
            {
                SortOrder = i + 1, ItemId = l.ItemId, LotId = l.LotId, LocationId = l.LocationId, Sublocation = l.Sublocation ?? string.Empty, Quantity = l.Quantity,
            })],
        };
        if (found.SupplierId <= 0)
        {
            throw new BusinessRuleException("Pick the supplier it goes back to.");
        }

        if (found.Lines.Count == 0)
        {
            throw new BusinessRuleException("A return needs a line: the lot that goes back.");
        }

        foreach (var line in found.Lines)
        {
            if (line.ItemId <= 0 || line.LotId <= 0 || line.LocationId <= 0)
            {
                throw new BusinessRuleException($"Line {line.SortOrder}: pick the item and the lot, at its place.");
            }

            if (line.Quantity <= 0m || line.Quantity > ItemRules.MaxQuantity)
            {
                throw new BusinessRuleException($"Line {line.SortOrder}: type how much goes back, above 0.");
            }

            line.Quantity = Math.Round(line.Quantity, UnitConversionRules.Decimals, MidpointRounding.AwayFromZero);
        }

        // A lot that came in only on purchase orders goes back on its order, so the order counts what went back.
        var onOrders = await receipts.LotsOnlyFromOrdersAsync([.. found.Lines.Select(l => l.LotId).Distinct()], cancellationToken);
        if (found.Lines.FirstOrDefault(l => onOrders.ContainsKey(l.LotId)) is { } ordered)
        {
            throw new BusinessRuleException(
                $"Line {ordered.SortOrder}: that lot came on {onOrders[ordered.LotId]}. Send it back on the order's Return tab.");
        }

        if (found.Id != 0)
        {
            var stored = await returns.FindAsync(found.Id, cancellationToken) ?? throw new BusinessRuleException(SupplierReturnQueries.GoneText);
            if (stored.Status != ReceiptStatus.Draft)
            {
                throw new BusinessRuleException(PostedText);
            }

            if (stored.PurchaseOrderId is not null)
            {
                throw new BusinessRuleException(OnTheOrderText);
            }

            SavedVersionRules.EnsureNotSavedSince("the draft return", stored.UpdatedAt, request.OpenedSavedAt);
            found.CreatedByUserId = stored.CreatedByUserId;
        }

        await returns.SaveAsync(found, cancellationToken);
        return found;
    }
}
