using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;

namespace TinapayanMMS.UseCases.Receiving;

/// <summary>
/// A receipt posted (docs/adr/0024, 0027): numbered, its accepted lines brought into stock each as a lot (one with no lot
/// number named after the receipt and line), its items' last supplier set; against an order, what came counted against
/// the order's lines, and the order partly received, even once all of it has come: only Complete Order completes it. An
/// order's Receive tab posts with it (docs/adr/0027).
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

            order.Status = PurchaseOrderRules.OpenStatus(order.Lines);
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
            l.ItemId, l.UnitId, l.Quantity, l.LotNumber, l.ExpiryDate, l.LocationId, l.Sublocation, l.Temperature, l.IsRejected, l.RejectReason, l.UomFactor, l.StandardQuantity, l.PurchaseOrderLineId, l.UnitPrice,
            l.ReceivedOn))],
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
            ReceivedOn = l.ReceivedOn,
        })],
    };
}
