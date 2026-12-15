using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.UseCases.Purchasing;

/// <summary>The Purchase Orders screen's reads, with Purchase Orders' View right.</summary>
public interface IPurchaseOrderQueries
{
    Task<IReadOnlyList<PurchaseOrderSummary>> ListAsync(CancellationToken cancellationToken);

    Task<PurchaseOrderDetail> GetAsync(int id, CancellationToken cancellationToken);

    Task<PurchasingChoices> GetChoicesAsync(CancellationToken cancellationToken);

    /// <summary>Reorder Stock: the items due, each with its suggestion.</summary>
    Task<IReadOnlyList<ReorderLine>> ReorderAsync(CancellationToken cancellationToken);
}

/// <summary>A purchase order's steps (docs/adr/0024): Edit's to raise, place and close; Approve's, not the raiser's, to decide.</summary>
public interface IPurchaseOrderEditor
{
    /// <summary>Saves a draft or a declined order as typed, or an approved one's confirmed prices; its id.</summary>
    Task<int> SaveAsync(PurchaseOrderSaveRequest request, CancellationToken cancellationToken);

    /// <summary>Saves it as typed and submits it for approval, numbering it PO-YYYY-#### the first time; its id.</summary>
    Task<int> SubmitAsync(PurchaseOrderSaveRequest request, CancellationToken cancellationToken);

    Task ApproveAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    Task DeclineAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>Placed with the supplier: goods can come against it, and their catalog takes its prices.</summary>
    Task PlaceAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>
    /// Complete Order: ends a placed order, with why when some of it is still to come (completed short), and lets go of the
    /// lines typed on its Receive tab. One that has come in full completes by itself as it's received.
    /// </summary>
    Task CompleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>Reopens a completed order: goods can come against it again, and what's still to come is on order again.</summary>
    Task ReopenAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>Cancels an order nothing has come against.</summary>
    Task CancelAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a draft never submitted, or, an administrator's alone, a numbered order at any step that no receipt has
    /// been posted against, with the lines typed on its Receive tab. Its number isn't used again. Refused when it's been
    /// saved since <see cref="PurchaseOrderStep.OpenedSavedAt"/>: a buyer may have placed it meanwhile.
    /// </summary>
    Task DeleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>Make Purchase Orders: a draft per supplier with its lines; their ids.</summary>
    Task<IReadOnlyList<int>> MakeOrdersAsync(MakeOrdersRequest request, CancellationToken cancellationToken);
}

/// <summary>What waits for the signed-in user to approve.</summary>
public interface IApprovalQueries
{
    Task<ApprovalsWaiting> GetWaitingAsync(CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPurchaseOrderQueries"/>
internal sealed class PurchaseOrderQueries(
    IPurchaseOrderRepository orders, IRequisitionRepository requisitions, IItemRepository items, IUnitOfMeasureRepository units, ISupplierRepository suppliers,
    ILocationRepository locations, IStoresSettingsRepository settings, IStockReads stock, IUserRepository users, ICurrentUser current) : IPurchaseOrderQueries
{
    public const string GoneText = "That purchase order isn't there any more. It may have been deleted on another PC.";

    public async Task<IReadOnlyList<PurchaseOrderSummary>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PurchaseOrders);
        var names = (await suppliers.ListAsync(cancellationToken)).ToDictionary(s => s.Id, s => s.Name);
        // An order still being typed is at today's rate, as its form shows it; from Submit, at the rate it kept.
        var rate = (await settings.GetAsync(cancellationToken)).TaxRate;
        return [.. (await orders.ListAsync(cancellationToken)).Select(o => new PurchaseOrderSummary(
            o.Id, o.Number, o.Status, o.OrderedOn, o.SupplierId, names.GetValueOrDefault(o.SupplierId, "?"), o.ExpectedOn,
            PurchaseOrderTotals.Of(o.Lines.Select(PricedLine.Of), PurchaseOrderRules.CanEditLines(o.Status) ? rate : o.TaxRate).Total,
            o.CreatedByUserId, o.UpdatedAt, PurchaseOrderRules.ReceivedPercent(o.Lines.Select(l => (l.StandardQuantity, l.ReceivedStandardQuantity)))))];
    }

    public async Task<PurchaseOrderDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PurchaseOrders);
        var order = await orders.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        var createdBy = (await users.FindAsync(order.CreatedByUserId, cancellationToken))?.FullName;
        var approvedBy = order.ApprovedByUserId is { } by ? (await users.FindAsync(by, cancellationToken))?.FullName : null;
        return PurchaseOrderMapping.Detail(order, createdBy, approvedBy);
    }

    public async Task<PurchasingChoices> GetChoicesAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PurchaseOrders);
        var all = await items.ListAsync(cancellationToken);
        var allSuppliers = await suppliers.ListAsync(cancellationToken);
        List<CatalogPrice> prices = [];
        foreach (var supplier in allSuppliers)
        {
            foreach (var (entry, item) in await items.CatalogOfAsync(supplier.Id, cancellationToken))
            {
                prices.Add(new CatalogPrice(supplier.Id, item.Id, entry.LastPrice, entry.PackFactor ?? item.PurchasingFactor ?? 1m, entry.SupplierCode));
            }
        }

        return new(
            [.. all.Select(i => new ReceivingItemChoice(
                i.Id, i.Code, i.Name, i.IsActive, i.TracksExpiry, i.ShelfLifeDays, i.DefaultLocationId, i.DefaultSublocation,
                i.StandardUnitId, i.PurchasingUnitId, i.PurchasingFactor, i.IssuingUnitId, i.IssuingFactor))],
            [.. (await units.GetAllAsync(cancellationToken)).Select(u => new UnitOfMeasureDetail(u.Id, u.Name, u.Abbreviation))],
            [.. allSuppliers.Select(s => new Choice(s.Id, s.Name, s.IsActive))],
            prices,
            [.. (await locations.GetAllAsync(cancellationToken)).Select(LocationDetails.Of)],
            [.. allSuppliers.Where(s => s.IsVatRegistered).Select(s => s.Id)],
            [.. (await orders.LastOrderedLinesAsync(cancellationToken))
                .Select(l => new LastOrderedPrice(l.ItemId, UnitConversionRules.Rescale(l.UnitPrice, l.UomFactor, 1m)))],
            (await settings.GetAsync(cancellationToken)).TaxRate);
    }

    public async Task<IReadOnlyList<ReorderLine>> ReorderAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PurchaseOrders);
        var onHand = await stock.OnHandAsync(cancellationToken);
        var onOrder = await orders.OnOrderAsync(cancellationToken);
        var committed = await requisitions.CommittedAsync(cancellationToken);
        var unitNames = (await units.GetAllAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.Abbreviation);
        var supplierNames = (await suppliers.ListAsync(cancellationToken)).Where(s => s.IsActive).ToDictionary(s => s.Id, s => s.Name);
        List<ReorderLine> due = [];
        foreach (var item in (await items.ListAsync(cancellationToken)).Where(i => i.IsActive && i.ReorderPoint is not null))
        {
            var (have, coming, promised) = (onHand.GetValueOrDefault(item.Id), onOrder.GetValueOrDefault(item.Id), committed.GetValueOrDefault(item.Id));
            if (!ReorderRules.IsDue(have, promised, coming, item.ReorderPoint))
            {
                continue;
            }

            var unitId = item.PurchasingUnitId ?? item.StandardUnitId;
            var factor = item.PurchasingFactor ?? 1m;
            var supplierId = new[] { item.PreferredSupplierId, item.LastSupplierId }.FirstOrDefault(id => id is { } s && supplierNames.ContainsKey(s));
            decimal? price = null;
            if (supplierId is { } supplier
                && (await items.CatalogOfAsync(supplier, cancellationToken)).FirstOrDefault(c => c.Item.Id == item.Id) is { Entry.LastPrice: { } last } catalog)
            {
                price = UnitConversionRules.Rescale(last, catalog.Entry.PackFactor ?? factor, factor);
            }

            due.Add(new ReorderLine(
                item.Id, item.Code, item.Name, have, coming, item.ReorderPoint!.Value, unitNames.GetValueOrDefault(item.StandardUnitId, string.Empty),
                unitId, unitNames.GetValueOrDefault(unitId, string.Empty), factor,
                ReorderRules.Suggest(have, promised, coming, item.ReorderPoint.Value, item.ReorderQuantity, factor),
                supplierId, supplierId is { } named ? supplierNames[named] : null, price));
        }

        return [.. due.OrderBy(d => d.Supplier ?? "￿", StringComparer.CurrentCultureIgnoreCase).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}

/// <inheritdoc cref="IPurchaseOrderEditor"/>
internal sealed class PurchaseOrderEditor(
    IUnitOfWork unitOfWork, IPurchaseOrderRepository orders, IReceiptRepository receipts, IItemRepository items, ISupplierRepository suppliers, ILocationRepository locations,
    IStoresSettingsRepository settings, IFormNumberSource numbers, ICurrentUser current, IChangeFeed changes, TimeProvider clock) : IPurchaseOrderEditor
{
    public async Task<int> SaveAsync(PurchaseOrderSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.PurchaseOrders);
        var id = await unitOfWork.RunAsync(async () => (await PrepareAsync(request, user.Id, cancellationToken)).Id, cancellationToken);
        changes.Published(ChangeArea.PurchaseOrders, id);
        return id;
    }

    public async Task<int> SubmitAsync(PurchaseOrderSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.PurchaseOrders);
        var id = await unitOfWork.RunAsync(
            async () =>
            {
                var order = await PrepareAsync(request, user.Id, cancellationToken);
                if (!PurchaseOrderRules.CanEditLines(order.Status))
                {
                    throw new BusinessRuleException($"{order.Number} is {Words(order.Status)}: it isn't submitted again.");
                }

                order.Number ??= await numbers.TakeNumberAsync(FormNumbers.PurchaseOrders, order.OrderedOn.Year, cancellationToken);
                order.Status = PurchaseOrderStatus.Submitted;
                order.Reason = null;
                return await orders.SaveAsync(order, cancellationToken);
            },
            cancellationToken);
        changes.Published(ChangeArea.PurchaseOrders, id);
        return id;
    }

    public Task ApproveAsync(PurchaseOrderStep step, CancellationToken cancellationToken) =>
        DecideAsync(step, order =>
        {
            foreach (var line in order.Lines)
            {
                line.ApprovedUnitPrice = PurchaseOrderTotals.NetUnitPrice(line);
            }

            order.Status = PurchaseOrderStatus.Approved;
            order.ApprovedByUserId = current.User.Id;
            order.ApprovedAt = clock.GetLocalNow().DateTime;
            order.Reason = null;
        }, cancellationToken);

    public Task DeclineAsync(PurchaseOrderStep step, CancellationToken cancellationToken) =>
        DecideAsync(step, order =>
        {
            order.Reason = TextRules.Required(step.Reason, PurchaseOrder.ReasonMaxLength, "why it's declined");
            order.Status = PurchaseOrderStatus.Declined;
        }, cancellationToken);

    public Task PlaceAsync(PurchaseOrderStep step, CancellationToken cancellationToken) =>
        StepAsync(step, [PurchaseOrderStatus.Approved], "approved", async order =>
        {
            order.Status = PurchaseOrderStatus.Placed;

            // The supplier's catalog keeps each item's price before discount, from its last line not given free.
            foreach (var line in order.Lines.Where(l => PurchaseOrderTotals.NetUnitPrice(l) > 0m).GroupBy(l => l.ItemId).Select(g => g.MaxBy(l => l.SortOrder)!))
            {
                await items.SetLastPriceAsync(line.ItemId, order.SupplierId, line.UnitPrice, line.UomFactor, line.IsTaxable, cancellationToken);
            }
        }, cancellationToken: cancellationToken);

    public async Task CompleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken)
    {
        IReadOnlyList<int> dropped = [];
        await StepAsync(step, [PurchaseOrderStatus.Placed, PurchaseOrderStatus.PartlyReceived], "placed", async order =>
        {
            if (PurchaseOrderRules.EndsShort(order.Lines))
            {
                order.Reason = TextRules.Required(step.Reason, PurchaseOrder.ReasonMaxLength, "why the rest won't come");
                order.Status = PurchaseOrderStatus.ClosedShort;
            }
            else
            {
                order.Reason = null;
                order.Status = PurchaseOrderStatus.Received;
            }

            dropped = await DropReceiveDraftAsync(order.Id, cancellationToken);
        }, cancellationToken: cancellationToken);
        PublishDropped(dropped);
    }

    public Task ReopenAsync(PurchaseOrderStep step, CancellationToken cancellationToken) =>
        StepAsync(step, [PurchaseOrderStatus.Received, PurchaseOrderStatus.ClosedShort], "completed", order =>
        {
            order.Status = PurchaseOrderRules.ReopenedStatus(order.Lines);
            order.Reason = null;
            return Task.CompletedTask;
        }, cancellationToken: cancellationToken);

    public async Task CancelAsync(PurchaseOrderStep step, CancellationToken cancellationToken)
    {
        IReadOnlyList<int> dropped = [];
        await StepAsync(
            step,
            [.. Enum.GetValues<PurchaseOrderStatus>().Where(PurchaseOrderRules.CanCancel)],
            "raised and nothing come against it",
            async order =>
            {
                if (order.Lines.Any(l => l.ReceivedStandardQuantity > 0m))
                {
                    throw new BusinessRuleException($"Goods have come against {order.Number}: complete it instead.");
                }

                order.Reason = TextRules.Required(step.Reason, PurchaseOrder.ReasonMaxLength, "why it's cancelled");
                order.Status = PurchaseOrderStatus.Cancelled;
                dropped = await DropReceiveDraftAsync(order.Id, cancellationToken);
            },
            cancellationToken: cancellationToken);
        PublishDropped(dropped);
    }

    // The draft receipts an order's step let go of, gone from Receiving's lists too.
    private void PublishDropped(IReadOnlyList<int> receiptIds)
    {
        foreach (var receiptId in receiptIds)
        {
            changes.Published(ChangeArea.Receiving, receiptId);
        }
    }

    public async Task DeleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken)
    {
        var id = step.Id;
        AccessRules.EnsureCanEdit(current.User, AccessArea.PurchaseOrders);
        var drafts = await unitOfWork.RunAsync(
            async () =>
            {
                // Locked first, as receiving on it is: a Receive posting on another PC ends before this looks, or finds it gone.
                await orders.LockAsync(id, cancellationToken);
                var stored = await orders.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(PurchaseOrderQueries.GoneText);
                SavedVersionRules.EnsureNotSavedSince(stored.Number ?? "the draft order", stored.UpdatedAt, step.OpenedSavedAt);
                if (stored.Number is not null)
                {
                    EnsureCanDeleteNumbered(stored, await receipts.OfOrderAsync(id, cancellationToken));
                }

                // The Receive tab's draft points at the order's lines: it goes first. A return needs something received,
                // so an order that can go has no return draft.
                var dropped = await DropReceiveDraftAsync(id, cancellationToken);
                await orders.DeleteAsync(id, cancellationToken);
                return dropped;
            },
            cancellationToken);
        changes.Published(ChangeArea.PurchaseOrders, id);
        PublishDropped(drafts);
    }

    // A numbered order goes only at an administrator's hand, and only while no receipt has been posted against it: a
    // posted form never changes (docs/adr/0024), and the order it names stays with it (docs/adr/0027).
    private void EnsureCanDeleteNumbered(PurchaseOrder order, IReadOnlyList<Receipt> receiptsOfOrder)
    {
        if (!current.User.IsAdministrator)
        {
            throw new BusinessRuleException($"{order.Number} has been submitted, so it's kept: cancel it instead. Only an administrator can delete it.");
        }

        if (receiptsOfOrder.Where(r => r.Status == ReceiptStatus.Posted).Select(r => r.Number).ToList() is { Count: > 0 } posted)
        {
            // What can still be done with it instead: Cancel only while nothing was accepted, and nothing once it's closed.
            var instead = order.Status switch
            {
                PurchaseOrderStatus.Placed when order.Lines.All(l => l.ReceivedStandardQuantity == 0m) => ": complete it or cancel it instead",
                PurchaseOrderStatus.Placed or PurchaseOrderStatus.PartlyReceived => ": complete it instead",
                _ => string.Empty,
            };
            throw new BusinessRuleException($"{string.Join(" and ", posted)} came against {order.Number}, so it's kept{instead}.");
        }
    }

    public async Task<IReadOnlyList<int>> MakeOrdersAsync(MakeOrdersRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.PurchaseOrders);
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var ids = await unitOfWork.RunAsync(
            async () =>
            {
                var rate = (await settings.GetAsync(cancellationToken)).TaxRate;
                List<int> made = [];
                foreach (var bySupplier in request.Lines.GroupBy(l => l.SupplierId))
                {
                    var taxed = (await suppliers.FindAsync(bySupplier.Key, cancellationToken))?.IsVatRegistered ?? false;
                    var order = new PurchaseOrder
                    {
                        Status = PurchaseOrderStatus.Draft,
                        OrderedOn = today,
                        SupplierId = bySupplier.Key,
                        CreatedByUserId = user.Id,
                        TaxRate = rate,
                        Lines = [.. bySupplier.Select(l => new PurchaseOrderLine
                        {
                            ItemId = l.ItemId, UnitId = l.UnitId, Quantity = l.Quantity, UnitPrice = l.UnitPrice, IsTaxable = taxed,
                        })],
                    };
                    PurchaseOrderRules.Normalize(order, await ReceivingItems.OfAsync(items, order.Lines.Select(l => l.ItemId), cancellationToken));
                    made.Add(await orders.SaveAsync(order, cancellationToken));
                }

                return made;
            },
            cancellationToken);
        foreach (var id in ids)
        {
            changes.Published(ChangeArea.PurchaseOrders, id);
        }

        return ids;
    }

    // Approve's and Decline's: the area's Approve right, a submitted order, and someone other than whoever raised it.
    private Task DecideAsync(PurchaseOrderStep step, Action<PurchaseOrder> decide, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanApprove(current.User, AccessArea.PurchaseOrders);
        return StepAsync(step, [PurchaseOrderStatus.Submitted], "submitted", order =>
        {
            ApprovalRules.EnsureNotRaiser(current.User.Id, order.CreatedByUserId, order.Number ?? "this order");
            decide(order);
            return Task.CompletedTask;
        }, checkEdit: false, cancellationToken);
    }

    // A step on a saved order in one of the steps it can be taken from, over the order as the form opened it.
    private async Task StepAsync(
        PurchaseOrderStep step, PurchaseOrderStatus[] from, string fromWords, Func<PurchaseOrder, Task> take, bool checkEdit = true, CancellationToken cancellationToken = default)
    {
        if (checkEdit)
        {
            AccessRules.EnsureCanEdit(current.User, AccessArea.PurchaseOrders);
        }

        await unitOfWork.RunAsync(
            async () =>
            {
                await orders.LockAsync(step.Id, cancellationToken);
                var order = await orders.FindAsync(step.Id, cancellationToken) ?? throw new BusinessRuleException(PurchaseOrderQueries.GoneText);
                SavedVersionRules.EnsureNotSavedSince(order.Number ?? "the draft order", order.UpdatedAt, step.OpenedSavedAt);
                if (!from.Contains(order.Status))
                {
                    throw new BusinessRuleException($"{order.Number ?? "The draft"} is {Words(order.Status)}, not {fromWords}.");
                }

                await take(order);
                await orders.SaveAsync(order, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.PurchaseOrders, step.Id);
    }

    // The order as typed, over the one saved: a draft or declined one takes its lines as typed, at Settings → Stock and Purchasing' VAT
    // rate; an approved one only its prices and discounts, which go back for approval when a line's price after discount is
    // above the one approved.
    private async Task<PurchaseOrder> PrepareAsync(PurchaseOrderSaveRequest request, int userId, CancellationToken cancellationToken)
    {
        var typed = PurchaseOrderMapping.Entity(request.Order);
        typed.TaxRate = (await settings.GetAsync(cancellationToken)).TaxRate;
        if (typed.Id == 0)
        {
            typed.Status = PurchaseOrderStatus.Draft;
            typed.CreatedByUserId = userId;
            await EnsureLocationAsync(typed.LocationId, null, cancellationToken);
            PurchaseOrderRules.Normalize(typed, await ReceivingItems.OfAsync(items, typed.Lines.Select(l => l.ItemId), cancellationToken));
            await orders.SaveAsync(typed, cancellationToken);
            return typed;
        }

        var stored = await orders.FindAsync(typed.Id, cancellationToken) ?? throw new BusinessRuleException(PurchaseOrderQueries.GoneText);
        SavedVersionRules.EnsureNotSavedSince(stored.Number ?? "the draft order", stored.UpdatedAt, request.OpenedSavedAt);
        await EnsureLocationAsync(typed.LocationId, stored.LocationId, cancellationToken);
        if (PurchaseOrderRules.CanEditLines(stored.Status))
        {
            // A line naming one that isn't this order's is a new line.
            foreach (var line in typed.Lines.Where(l => stored.Lines.All(s => s.Id != l.Id)))
            {
                line.Id = 0;
            }

            (typed.Status, typed.Number, typed.CreatedByUserId, typed.Reason) = (stored.Status, stored.Number, stored.CreatedByUserId, stored.Reason);
            PurchaseOrderRules.Normalize(typed, await ReceivingItems.OfAsync(items, typed.Lines.Select(l => l.ItemId), cancellationToken));
            await orders.SaveAsync(typed, cancellationToken);
            return typed;
        }

        if (!PurchaseOrderRules.CanConfirmPrices(stored.Status))
        {
            throw new BusinessRuleException($"{stored.Number} is {Words(stored.Status)}, so it doesn't change.");
        }

        for (var i = 0; i < stored.Lines.Count; i++)
        {
            var line = stored.Lines[i];
            if (typed.Lines.FirstOrDefault(l => l.Id == line.Id) is { } confirmed)
            {
                (line.UnitPrice, line.Discount, line.IsDiscountPercent) = (confirmed.UnitPrice, confirmed.Discount, confirmed.IsDiscountPercent);
                PurchaseOrderRules.NormalizePrice(line, $"Line {i + 1}");
            }
        }

        stored.ExpectedOn = typed.ExpectedOn;
        PurchaseOrderRules.EnsureExpectedAfterOrdered(stored);
        stored.LocationId = typed.LocationId;
        stored.Remarks = TextRules.Optional(typed.Remarks, PurchaseOrder.RemarksMaxLength, "the remarks");
        stored.SupplierReference = TextRules.Optional(typed.SupplierReference, PurchaseOrder.SupplierReferenceMaxLength, "the supplier's reference");
        if (PurchaseOrderRules.NeedsReapproval(stored.Lines))
        {
            (stored.Status, stored.ApprovedByUserId, stored.ApprovedAt) = (PurchaseOrderStatus.Submitted, null, null);
            stored.Reason = "A confirmed price after discount is above the one approved.";
        }

        await orders.SaveAsync(stored, cancellationToken);
        return stored;
    }

    // An order that won't take goods any more lets go of its Receive tab's draft.
    // The ids of the order's draft receipts, each deleted.
    private async Task<IReadOnlyList<int>> DropReceiveDraftAsync(int orderId, CancellationToken cancellationToken)
    {
        var drafts = (await receipts.OfOrderAsync(orderId, cancellationToken)).Where(r => r.Status == ReceiptStatus.Draft).Select(r => r.Id).ToList();
        foreach (var draft in drafts)
        {
            await receipts.DeleteAsync(draft, cancellationToken);
        }

        return drafts;
    }

    // A location to receive into is an active one, or the one the order already names.
    private async Task EnsureLocationAsync(int? locationId, int? storedLocationId, CancellationToken cancellationToken)
    {
        if (locationId is { } id && id != storedLocationId
            && !(await locations.GetAllAsync(cancellationToken)).Any(l => l.Id == id && l.IsActive))
        {
            throw new BusinessRuleException("That location isn't in use any more. Pick another to receive into.");
        }
    }

    internal static string Words(PurchaseOrderStatus status) => status switch
    {
        PurchaseOrderStatus.PartlyReceived => "partly received",
        PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort => "completed",
        _ => status.ToString().ToLowerInvariant(),
    };
}

/// <inheritdoc cref="IApprovalQueries"/>
internal sealed class ApprovalQueries(IPurchaseOrderRepository orders, IRequisitionRepository requisitions, IStockAdjustmentRepository adjustments, ICurrentUser current)
    : IApprovalQueries
{
    public async Task<ApprovalsWaiting> GetWaitingAsync(CancellationToken cancellationToken)
    {
        var user = current.User;
        var purchaseOrders = AccessRules.CanApprove(user, AccessArea.PurchaseOrders)
            ? (await orders.ListAsync(cancellationToken)).Count(o => o.Status == PurchaseOrderStatus.Submitted && o.CreatedByUserId != user.Id)
            : 0;
        var waitingRequisitions = AccessRules.CanApprove(user, AccessArea.Requisitions)
            ? (await requisitions.ListAsync(cancellationToken)).Count(r => r.Status == RequisitionStatus.Submitted && r.CreatedByUserId != user.Id)
            : 0;
        var waitingAdjustments = AccessRules.CanApprove(user, AccessArea.StockControl)
            ? (await adjustments.ListAsync(cancellationToken)).Where(a => a.Status == AdjustmentStatus.Submitted && a.CreatedByUserId != user.Id).ToList()
            : [];
        return new(
            purchaseOrders, waitingRequisitions, waitingAdjustments.Count(a => a.Kind == AdjustmentKind.Wastage), waitingAdjustments.Count(a => a.Kind == AdjustmentKind.Adjustment));
    }
}

/// <summary>A purchase order to and from what crosses the wire.</summary>
internal static class PurchaseOrderMapping
{
    public static PurchaseOrderDetail Detail(PurchaseOrder o, string? createdBy, string? approvedBy) => new(
        o.Id, o.Number, o.Status, o.OrderedOn, o.SupplierId, o.ExpectedOn, o.Remarks, o.Reason, o.CreatedByUserId, createdBy, approvedBy, o.ApprovedAt, o.UpdatedAt,
        [.. o.Lines.Select(l => new PurchaseOrderLineDetail(
            l.Id, l.ItemId, l.UnitId, l.Quantity, l.UnitPrice, l.ApprovedUnitPrice, l.UomFactor, l.StandardQuantity, l.ReceivedStandardQuantity,
            l.Discount, l.IsDiscountPercent, l.IsTaxable))],
        o.LocationId, o.SupplierReference, o.TaxRate);

    public static PurchaseOrder Entity(PurchaseOrderDetail d) => new()
    {
        Id = d.Id,
        OrderedOn = d.OrderedOn,
        SupplierId = d.SupplierId,
        ExpectedOn = d.ExpectedOn,
        LocationId = d.LocationId,
        SupplierReference = d.SupplierReference,
        Remarks = d.Remarks,
        Lines = [.. d.Lines.Select(l => new PurchaseOrderLine
        {
            Id = l.Id, ItemId = l.ItemId, UnitId = l.UnitId, Quantity = l.Quantity, UnitPrice = l.UnitPrice,
            Discount = l.Discount, IsDiscountPercent = l.IsDiscountPercent, IsTaxable = l.IsTaxable,
        })],
    };
}
