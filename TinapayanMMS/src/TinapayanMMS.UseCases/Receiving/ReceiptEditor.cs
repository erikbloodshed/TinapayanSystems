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

/// <summary>The Receiving screen's reads, with Receiving's View right.</summary>
public interface IReceiptQueries
{
    Task<IReadOnlyList<ReceiptSummary>> ListAsync(CancellationToken cancellationToken);

    Task<ReceiptDetail> GetAsync(int id, CancellationToken cancellationToken);

    Task<ReceivingChoices> GetChoicesAsync(CancellationToken cancellationToken);
}

/// <summary>A receiving report's Save, Post and Delete, with Receiving's Edit right (docs/adr/0024).</summary>
public interface IReceiptEditor
{
    /// <summary>Saves a draft; its id.</summary>
    Task<int> SaveAsync(ReceiptSaveRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Saves the receipt as typed and posts it, in one transaction: numbered RR-YYYY-####, its accepted lines brought into
    /// stock each in a lot of its own (StockPoster), their items' last supplier set. It never changes after. Its id.
    /// </summary>
    Task<int> PostAsync(ReceiptSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Deletes a draft; a posted receipt is never deleted.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IReceiptQueries"/>
internal sealed class ReceiptQueries(
    IReceiptRepository receipts, IItemRepository items, IUnitOfMeasureRepository units, ILocationRepository locations, ISupplierRepository suppliers,
    IPurchaseOrderRepository orders, IUserRepository users, ICurrentUser current) : IReceiptQueries
{
    public const string GoneText = "That receipt isn't there any more. It may have been deleted on another PC.";

    public async Task<IReadOnlyList<ReceiptSummary>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Receiving);
        var names = (await suppliers.ListAsync(cancellationToken)).ToDictionary(s => s.Id, s => s.Name);
        // An order's draft is its Receive tab's, not a report of its own until it's posted.
        return [.. (await receipts.ListAsync(cancellationToken)).Where(r => r.Status == ReceiptStatus.Posted || r.PurchaseOrderId is null).Select(r =>
            new ReceiptSummary(r.Id, r.Number, r.Status, r.ReceivedOn, r.SupplierId, names.GetValueOrDefault(r.SupplierId, "?"), r.Reference, r.UpdatedAt))];
    }

    public async Task<ReceiptDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Receiving);
        var receipt = await receipts.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        var postedBy = receipt.PostedByUserId is { } userId ? (await users.FindAsync(userId, cancellationToken))?.FullName : null;
        var order = receipt.PurchaseOrderId is { } orderId ? (await orders.FindAsync(orderId, cancellationToken))?.Number : null;
        return ReceiptMapping.Detail(receipt, postedBy) with { PurchaseOrderNumber = order };
    }

    public async Task<ReceivingChoices> GetChoicesAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.Receiving);
        return new(
            [.. (await items.ListAsync(cancellationToken)).Select(i => new ReceivingItemChoice(
                i.Id, i.Code, i.Name, i.IsActive, i.TracksExpiry, i.ShelfLifeDays, i.DefaultLocationId, i.DefaultSublocation,
                i.StandardUnitId, i.PurchasingUnitId, i.PurchasingFactor, i.IssuingUnitId, i.IssuingFactor))],
            [.. (await units.GetAllAsync(cancellationToken)).Select(u => new UnitOfMeasureDetail(u.Id, u.Name, u.Abbreviation))],
            [.. (await locations.GetAllAsync(cancellationToken)).Select(LocationDetails.Of)],
            [.. (await suppliers.ListAsync(cancellationToken)).Select(s => new Choice(s.Id, s.Name, s.IsActive))]);
    }
}

/// <inheritdoc cref="IReceiptEditor"/>
internal sealed class ReceiptEditor(
    IUnitOfWork unitOfWork, IReceiptRepository receipts, IItemRepository items, ReceiptPosting posting, ICurrentUser current, IChangeFeed changes)
    : IReceiptEditor
{
    public const string PostedText = "A posted receipt never changes. Put a mistake right with a return to the supplier or an adjustment.";

    /// <summary>What a receipt against a purchase order is refused here: it's received on the order (docs/adr/0027).</summary>
    public const string OnTheOrderText = "Goods against a purchase order are received on its Receive tab. Open the order to receive them.";

    public async Task<int> SaveAsync(ReceiptSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Receiving);
        var id = await unitOfWork.RunAsync(async () => (await PrepareAsync(request, user.Id, cancellationToken)).Id, cancellationToken);
        changes.Published(ChangeArea.Receiving, id);
        return id;
    }

    public async Task<int> PostAsync(ReceiptSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.Receiving);
        var (id, itemIds) = await unitOfWork.RunAsync(
            async () =>
            {
                var receipt = await PrepareAsync(request, user.Id, cancellationToken);
                var itemIds = await posting.PostAsync(receipt, null, user.Id, cancellationToken);
                return (receipt.Id, itemIds);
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
                var stored = await receipts.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(ReceiptQueries.GoneText);
                if (stored.Status != ReceiptStatus.Draft)
                {
                    throw new BusinessRuleException(PostedText);
                }

                if (stored.PurchaseOrderId is not null)
                {
                    throw new BusinessRuleException(OnTheOrderText);
                }

                await receipts.DeleteAsync(id, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.Receiving, id);
    }

    // The receipt as typed, checked against the one saved (a draft, as the form opened it) and saved as a draft.
    private async Task<Receipt> PrepareAsync(ReceiptSaveRequest request, int userId, CancellationToken cancellationToken)
    {
        var receipt = ReceiptMapping.Entity(request.Receipt);
        if (receipt.PurchaseOrderId is not null || receipt.Lines.Any(l => l.PurchaseOrderLineId is not null))
        {
            throw new BusinessRuleException(OnTheOrderText);
        }

        receipt.Status = ReceiptStatus.Draft;
        receipt.Number = null;
        receipt.CreatedByUserId = userId;
        if (receipt.Id != 0)
        {
            var stored = await receipts.FindAsync(receipt.Id, cancellationToken) ?? throw new BusinessRuleException(ReceiptQueries.GoneText);
            if (stored.Status != ReceiptStatus.Draft)
            {
                throw new BusinessRuleException(PostedText);
            }

            if (stored.PurchaseOrderId is not null)
            {
                throw new BusinessRuleException(OnTheOrderText);
            }

            SavedVersionRules.EnsureNotSavedSince(ReceiptMapping.Title(stored), stored.UpdatedAt, request.OpenedSavedAt);
            receipt.CreatedByUserId = stored.CreatedByUserId;
        }

        ReceiptRules.Normalize(receipt, await ReceivingItems.OfAsync(items, receipt.Lines.Select(l => l.ItemId), cancellationToken));
        await receipts.SaveAsync(receipt, cancellationToken);
        return receipt;
    }
}

/// <summary>
/// A receipt posted (docs/adr/0024, 0027): numbered, its accepted lines brought into stock each as a lot (one with no lot
/// number named after the receipt and line), its items' last supplier set; against an order, what came counted against
/// the order's lines, and the order partly received or received. Receiving's Post and an order's Receive share it.
/// </summary>
internal sealed class ReceiptPosting(IReceiptRepository receipts, IPurchaseOrderRepository orders, IFormNumberSource numbers, IStockPoster stock, TimeProvider clock)
{
    /// <summary>Posts <paramref name="receipt"/>, saved as a draft; the items that came in.</summary>
    public async Task<IReadOnlyList<int>> PostAsync(Receipt receipt, PurchaseOrder? order, int userId, CancellationToken cancellationToken)
    {
        receipt.Number = await numbers.TakeNumberAsync(FormNumbers.Receipts, receipt.ReceivedOn.Year, cancellationToken);
        receipt.Status = ReceiptStatus.Posted;
        receipt.PostedByUserId = userId;
        receipt.PostedAt = clock.GetLocalNow().DateTime;
        await receipts.SaveAsync(receipt, cancellationToken);

        var accepted = receipt.Lines.Where(l => !l.IsRejected).ToList();
        List<StockPosting> postings = [];
        foreach (var line in accepted)
        {
            if (line.LotNumber.Length == 0)
            {
                line.LotNumber = $"{receipt.Number}/{line.SortOrder}";
            }

            line.LotId = await stock.LotForAsync(line.ItemId, line.LotNumber, line.ExpiryDate, receipt.ReceivedOn, receipt.SupplierId, cancellationToken);
            postings.Add(new StockPosting(
                StockMovementType.Receipt, line.ItemId, line.LotId.Value, line.StandardQuantity, null, new StockPlace(line.LocationId, line.Sublocation),
                FormNumbers.Receipts, receipt.Id, receipt.Number));
        }

        await receipts.SetLineLotsAsync([.. accepted.Select(l => (l.Id, l.LotId!.Value, l.LotNumber))], cancellationToken);
        await stock.PostAsync(postings, userId, cancellationToken);
        await receipts.SetLastSupplierAsync(accepted.Select(l => l.ItemId), receipt.SupplierId, cancellationToken);
        if (order is not null)
        {
            foreach (var line in accepted.Where(l => l.PurchaseOrderLineId is not null))
            {
                order.Lines.Single(l => l.Id == line.PurchaseOrderLineId).ReceivedStandardQuantity += line.StandardQuantity;
            }

            order.Status = PurchaseOrderRules.StatusAfterReceiving(order.Lines);
            await orders.SaveAsync(order, cancellationToken);
        }

        return [.. accepted.Select(l => l.ItemId).Distinct()];
    }
}

/// <summary>What a form's lines need of their items (ReceiptRules, PurchaseOrderRules): their names, expiry, and units' factors.</summary>
internal static class ReceivingItems
{
    public static async Task<IReadOnlyDictionary<int, ReceivingItem>> OfAsync(IItemRepository items, IEnumerable<int> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.ToHashSet();
        var all = (await items.ListAsync(cancellationToken)).Where(i => wanted.Contains(i.Id));
        return all.ToDictionary(i => i.Id, i => new ReceivingItem(i.Id, i.Name, i.TracksExpiry, FactorsOf(i), string.Empty));
    }

    /// <summary>The item's units, each with how many standard units one is.</summary>
    public static Dictionary<int, decimal> FactorsOf(Item i)
    {
        var factors = new Dictionary<int, decimal> { [i.StandardUnitId] = 1m };
        if (i.PurchasingUnitId is { } purchasing && i.PurchasingFactor is { } pf)
        {
            factors[purchasing] = pf;
        }

        if (i.IssuingUnitId is { } issuing && i.IssuingFactor is { } isf)
        {
            factors[issuing] = isf;
        }

        return factors;
    }
}

/// <summary>A receipt to and from what crosses the wire.</summary>
internal static class ReceiptMapping
{
    public static string Title(Receipt receipt) => receipt.Number ?? $"the draft receipt of {receipt.ReceivedOn:MMM d}";

    public static ReceiptDetail Detail(Receipt r, string? postedBy) => new(
        r.Id, r.Number, r.Status, r.ReceivedOn, r.SupplierId, r.Reference, r.Remarks, postedBy, r.PostedAt, r.UpdatedAt,
        [.. r.Lines.Select(l => new ReceiptLineDetail(
            l.ItemId, l.UnitId, l.Quantity, l.LotNumber, l.ExpiryDate, l.LocationId, l.Sublocation, l.Temperature, l.IsRejected, l.RejectReason, l.UomFactor, l.StandardQuantity, l.PurchaseOrderLineId, l.UnitPrice))],
        r.PurchaseOrderId);

    public static Receipt Entity(ReceiptDetail d) => new()
    {
        Id = d.Id,
        ReceivedOn = d.ReceivedOn,
        SupplierId = d.SupplierId,
        PurchaseOrderId = d.PurchaseOrderId,
        Reference = d.Reference,
        Remarks = d.Remarks,
        Lines = [.. d.Lines.Select(l => new ReceiptLine
        {
            ItemId = l.ItemId,
            PurchaseOrderLineId = l.PurchaseOrderLineId,
            UnitId = l.UnitId,
            Quantity = l.Quantity,
            LotNumber = l.LotNumber ?? string.Empty,
            ExpiryDate = l.ExpiryDate,
            LocationId = l.LocationId,
            Sublocation = l.Sublocation ?? string.Empty,
            Temperature = l.Temperature,
            IsRejected = l.IsRejected,
            RejectReason = l.RejectReason,
        })],
    };
}
