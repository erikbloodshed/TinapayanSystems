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

/// <summary>A purchase order's steps (docs/adr/0024), with Purchase Orders' Edit right: no approval (docs/adr/0041).</summary>
public interface IPurchaseOrderEditor
{
    /// <summary>
    /// Saves it as typed, and its id. A new order is numbered PO-YYYY-#### and open: goods can come against it. It changes at
    /// every step but cancelled, a line goods came against keeping its item and unit and ordering no less than came; a
    /// completed one with more to come is open again, and what came takes its supplier and prices (docs/adr/0043). The
    /// supplier's catalog takes its prices.
    /// </summary>
    Task<int> SaveAsync(PurchaseOrderSaveRequest request, CancellationToken cancellationToken);

    /// <summary>
    /// Complete Order: ends a placed order, with why when some of it is still to come (completed short), and lets go of the
    /// lines typed on its Receive tab. One that has come in full completes by itself as it's received.
    /// </summary>
    Task CompleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>
    /// Reopens a completed order, undoing what came against it (docs/adr/0024, 0027): its posted returns go back into stock
    /// and its posted receipts' lots come out, each voided, and its lines show nothing received, all on order again. Refused,
    /// changing nothing, when some of what came has been used or moved since.
    /// </summary>
    Task ReopenAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>Cancels an order nothing has come against.</summary>
    Task CancelAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a draft from before orders were numbered on their first save, or, an administrator's alone, an order at any
    /// step that no receipt has been posted against, with the lines typed on its Receive tab. Its number isn't used again.
    /// Refused when it's been saved since <see cref="PurchaseOrderStep.OpenedSavedAt"/>.
    /// </summary>
    Task DeleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>Make Purchase Orders: an open order per supplier with its lines, each numbered; their ids.</summary>
    Task<IReadOnlyList<int>> MakeOrdersAsync(MakeOrdersRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPurchaseOrderQueries"/>
internal sealed class PurchaseOrderQueries(
    IPurchaseOrderRepository orders, IRequisitionRepository requisitions, IItemRepository items, IUnitOfMeasureRepository units, ISupplierRepository suppliers,
    ILocationRepository locations, ITaxingSchemeRepository schemes, IStockReads stock, IUserRepository users, IStoresSettingsRepository settings,
    ICurrentUser current) : IPurchaseOrderQueries
{
    public const string GoneText = "That purchase order isn't there any more. It may have been deleted on another PC.";

    public async Task<IReadOnlyList<PurchaseOrderSummary>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PurchaseOrders);
        var names = (await suppliers.ListAsync(cancellationToken)).ToDictionary(s => s.Id, s => s.Name);
        // At the rate it was last saved at: each save takes Settings' while its lines can change.
        return [.. (await orders.ListAsync(cancellationToken)).Select(o => new PurchaseOrderSummary(
            o.Id, o.Number, o.Status, o.OrderedOn, o.SupplierId, names.GetValueOrDefault(o.SupplierId, "?"), o.ExpectedOn,
            PurchaseOrderTotals.Of(o.Lines.Select(PricedLine.Of), o.TaxRate).Total,
            o.CreatedByUserId, o.UpdatedAt, PurchaseOrderRules.ReceivedPercent(o.Lines.Select(l => (l.StandardQuantity, l.ReceivedStandardQuantity)))))];
    }

    public async Task<PurchaseOrderDetail> GetAsync(int id, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PurchaseOrders);
        var order = await orders.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(GoneText);
        var createdBy = (await users.FindAsync(order.CreatedByUserId, cancellationToken))?.FullName;
        return PurchaseOrderMapping.Detail(order, createdBy);
    }

    public async Task<PurchasingChoices> GetChoicesAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PurchaseOrders);
        var all = await items.ListAsync(cancellationToken);
        var allSuppliers = await suppliers.ListAsync(cancellationToken);
        var prices = await CatalogPricesAsync(allSuppliers.Select(s => s.Id), cancellationToken);
        return new(
            [.. all.Select(i => new ReceivingItemChoice(
                i.Id, i.Code, i.Name, i.IsActive, i.TracksExpiry, i.ShelfLifeDays, i.DefaultLocationId, i.DefaultSublocation,
                i.StandardUnitId, i.PurchasingUnitId, i.PurchasingFactor, i.IssuingUnitId, i.IssuingFactor))],
            [.. (await units.GetAllAsync(cancellationToken)).Select(u => new UnitOfMeasureDetail(u.Id, u.Name, u.Abbreviation))],
            [.. allSuppliers.Select(s => new Choice(s.Id, s.Name, s.IsActive))],
            prices,
            [.. (await locations.GetAllAsync(cancellationToken)).Select(LocationDetails.Of)],
            [.. (await orders.LastOrderedLinesAsync(cancellationToken))
                .Select(l => new LastOrderedPrice(l.ItemId, UnitConversionRules.Rescale(l.UnitPrice, l.UomFactor, 1m)))],
            [.. (await schemes.GetAllAsync(cancellationToken)).Select(TaxingSchemeDetail.Of)],
            [.. allSuppliers.Where(s => s.TaxingSchemeId is not null).Select(s => new SupplierTaxingScheme(s.Id, s.TaxingSchemeId!.Value))],
            ReceivingFields.Of(await settings.GetAsync(cancellationToken)));
    }

    // Every supplier's catalog prices, each per its pack.
    private async Task<List<CatalogPrice>> CatalogPricesAsync(IEnumerable<int> supplierIds, CancellationToken cancellationToken)
    {
        List<CatalogPrice> prices = [];
        foreach (var supplierId in supplierIds)
        {
            foreach (var (entry, item) in await items.CatalogOfAsync(supplierId, cancellationToken))
            {
                prices.Add(new CatalogPrice(supplierId, item.Id, entry.LastPrice, entry.PackFactor ?? item.PurchasingFactor ?? 1m, entry.SupplierCode));
            }
        }

        return prices;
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
    ITaxingSchemeRepository schemes, IFormNumberSource numbers, ISupplierReturnRepository supplierReturns, IStockPoster stock, ICurrentUser current,
    IChangeFeed changes, TimeProvider clock) : IPurchaseOrderEditor
{
    public async Task<int> SaveAsync(PurchaseOrderSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.PurchaseOrders);
        Prepared? prepared = null;
        var id = await unitOfWork.RunAsync(
            async () =>
            {
                prepared = await PrepareAsync(request, user.Id, cancellationToken);
                await KeepCatalogPricesAsync(prepared.Order.SupplierId, prepared.Repriced, cancellationToken);
                return prepared.Order.Id;
            },
            cancellationToken);
        // The order's tabs show its returns to the supplier; its receipts that kept up with it are Receiving's, as the drafts
        // let go of are.
        changes.Published(ChangeArea.PurchaseOrders, id);
        PublishDropped([.. prepared!.Trimmed.Union(prepared.KeptUp)]);
        if (prepared.MovedWhatCame)
        {
            // A lot's supplier shows on the stock screens.
            changes.Published(ChangeArea.Stock, 0);
        }

        foreach (var itemId in prepared.ItemsMoved)
        {
            changes.Published(ChangeArea.Items, itemId);
        }

        return id;
    }

    // The supplier's catalog keeps each item's price before discount, from the last of the lines typed or repriced on this
    // save, not given free: a save that changes nothing of a line's price leaves the catalog to the orders since.
    private async Task KeepCatalogPricesAsync(int supplierId, IEnumerable<PurchaseOrderLine> repriced, CancellationToken cancellationToken)
    {
        foreach (var line in repriced.Where(l => PurchaseOrderTotals.NetUnitPrice(l) > 0m).GroupBy(l => l.ItemId).Select(g => g.MaxBy(l => l.SortOrder)!))
        {
            await items.SetLastPriceAsync(line.ItemId, supplierId, line.UnitPrice, line.UomFactor, cancellationToken);
        }
    }

    // The lines of a save whose price is new: a new line, or another item, unit or price, or the order's supplier changed.
    private static List<PurchaseOrderLine> Repriced(IReadOnlyList<PurchaseOrderLine> saved, int savedSupplierId, PurchaseOrder typed) =>
        [.. typed.Lines.Where(l => typed.SupplierId != savedSupplierId || saved.FirstOrDefault(s => s.Id == l.Id) is not { } was
            || (was.ItemId, was.UnitId, was.UnitPrice) != (l.ItemId, l.UnitId, l.UnitPrice))];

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

    public async Task ReopenAsync(PurchaseOrderStep step, CancellationToken cancellationToken)
    {
        // It undoes receipts and returns: what posting them takes, besides the order's own Edit right.
        AccessRules.EnsureCanEdit(current.User, AccessArea.Receiving);
        Voided voided = new([], []);
        await StepAsync(step, [PurchaseOrderStatus.Received, PurchaseOrderStatus.ClosedShort], "completed", async order =>
        {
            voided = await VoidStockAsync(order, current.User.Id, cancellationToken);
            foreach (var line in order.Lines)
            {
                line.ReceivedStandardQuantity = 0m;
                line.ReturnedStandardQuantity = 0m;
            }

            order.Status = PurchaseOrderRules.OpenStatus(order.Lines);
            order.Reason = null;
        }, cancellationToken: cancellationToken);
        PublishDropped(voided.Receipts);
        if (voided.ItemIds.Count > 0)
        {
            changes.Published(ChangeArea.Stock, 0);
            foreach (var itemId in voided.ItemIds)
            {
                changes.Published(ChangeArea.Items, itemId);
            }
        }
    }

    // What reopening an order let go of: its receipts, drafts among them, and the items whose stock moved.
    private sealed record Voided(IReadOnlyList<int> Receipts, IReadOnlyList<int> ItemIds);

    // Reopen's undoing (docs/adr/0024): each line of the order's posted returns goes back in, then each accepted line of its
    // posted receipts comes out, so a lot that went back and came in nets out. StockPoster refuses stock below 0, so what's
    // been used or moved since keeps it from happening. Each is voided; the lines typed on the tabs are let go of.
    private async Task<Voided> VoidStockAsync(PurchaseOrder order, int userId, CancellationToken cancellationToken)
    {
        var receiptsOfOrder = await receipts.OfOrderAsync(order.Id, cancellationToken);
        var returnsOfOrder = await supplierReturns.OfOrderAsync(order.Id, cancellationToken);
        var postedReceipts = receiptsOfOrder.Where(r => r.Status == ReceiptStatus.Posted).ToList();
        var postedReturns = returnsOfOrder.Where(r => r.Status == ReceiptStatus.Posted).ToList();
        var remarks = $"Voided: {order.Number} reopened";
        List<StockPosting> postings =
        [
            .. postedReturns.SelectMany(r => r.Lines.Select(l => new StockPosting(
                StockMovementType.SupplierReturn, l.ItemId, l.LotId, l.Quantity, null, new StockPlace(l.LocationId, l.Sublocation),
                FormNumbers.SupplierReturns, r.Id, r.Number!, Remarks: remarks))),
            .. postedReceipts.SelectMany(r => r.Lines.Where(l => !l.IsRejected && l.LotId is not null).Select(l => new StockPosting(
                StockMovementType.Receipt, l.ItemId, l.LotId!.Value, l.StandardQuantity, new StockPlace(l.LocationId, l.Sublocation), null,
                FormNumbers.Receipts, r.Id, r.Number!, Remarks: remarks))),
        ];
        try
        {
            await stock.PostAsync(postings, userId, cancellationToken);
        }
        catch (BusinessRuleException e)
        {
            throw new BusinessRuleException($"{order.Number} can't be reopened: some of what came on it has been used or moved since. {e.Message}");
        }

        foreach (var receipt in postedReceipts)
        {
            await receipts.VoidAsync(receipt.Id, userId, cancellationToken);
        }

        foreach (var supplierReturn in postedReturns)
        {
            await supplierReturns.VoidAsync(supplierReturn.Id, userId, cancellationToken);
        }

        foreach (var draft in returnsOfOrder.Where(r => r.Status == ReceiptStatus.Draft))
        {
            await supplierReturns.DeleteAsync(draft.Id, cancellationToken);
        }

        var dropped = await DropReceiveDraftAsync(order.Id, cancellationToken);
        return new(
            [.. postedReceipts.Select(r => r.Id).Concat(dropped)],
            [.. postings.Select(p => p.ItemId).Distinct()]);
    }

    public async Task CancelAsync(PurchaseOrderStep step, CancellationToken cancellationToken)
    {
        IReadOnlyList<int> dropped = [];
        await StepAsync(
            step,
            [.. Enum.GetValues<PurchaseOrderStatus>().Where(PurchaseOrderRules.CanCancel)],
            "open with nothing come against it",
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

    // The draft receipts an order's step let go of, told to every PC.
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
                EnsureCanDelete(stored, await receipts.OfOrderAsync(id, cancellationToken));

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

    // A numbered order goes only at an administrator's hand; and any only while no receipt has been posted against it: a
    // posted form never changes (docs/adr/0024), and the order it names stays with it (docs/adr/0027).
    private void EnsureCanDelete(PurchaseOrder order, IReadOnlyList<Receipt> receiptsOfOrder)
    {
        if (order.Number is not null && !current.User.IsAdministrator)
        {
            throw new BusinessRuleException($"{order.Number} is numbered, so it's kept: cancel it instead. Only an administrator can delete it.");
        }

        if (receiptsOfOrder.Where(r => r.Status != ReceiptStatus.Draft).Select(r => r.Number).ToList() is { Count: > 0 } posted)
        {
            // What can still be done with it instead: Cancel only while nothing was accepted, and nothing once it's closed.
            var instead = order.Status switch
            {
                PurchaseOrderStatus.Placed when order.Lines.All(l => l.ReceivedStandardQuantity == 0m) => ": complete it or cancel it instead",
                PurchaseOrderStatus.Placed or PurchaseOrderStatus.PartlyReceived => ": complete it instead",
                _ => string.Empty,
            };
            throw new BusinessRuleException($"{string.Join(" and ", posted)} came against {order.Number ?? "the order"}, so it's kept{instead}.");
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
                var all = await schemes.GetAllAsync(cancellationToken);
                List<int> made = [];
                foreach (var bySupplier in request.Lines.GroupBy(l => l.SupplierId))
                {
                    var scheme = await SupplierSchemeAsync(bySupplier.Key, all, cancellationToken);
                    var order = new PurchaseOrder
                    {
                        Number = await numbers.TakeNumberAsync(FormNumbers.PurchaseOrders, today.Year, cancellationToken),
                        Status = PurchaseOrderStatus.Placed,
                        OrderedOn = today,
                        SupplierId = bySupplier.Key,
                        CreatedByUserId = user.Id,
                        TaxingSchemeId = scheme?.Id,
                        TaxName = scheme?.TaxName ?? string.Empty,
                        TaxRate = scheme?.Rate ?? 0m,
                        Lines = [.. bySupplier.Select(l => new PurchaseOrderLine
                        {
                            ItemId = l.ItemId, UnitId = l.UnitId, Quantity = l.Quantity, UnitPrice = l.UnitPrice,
                        })],
                    };
                    PurchaseOrderRules.Normalize(order, await ReceivingItems.OfAsync(items, order.Lines.Select(l => l.ItemId), cancellationToken));
                    made.Add(await orders.SaveAsync(order, cancellationToken));
                    await KeepCatalogPricesAsync(order.SupplierId, order.Lines, cancellationToken);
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

    // The scheme an order for a supplier takes when none is picked (Reorder Stock's, say): theirs while it's in use, else No Tax.
    // The scheme a supplier's orders start on, if it's in use; with none, the order names no scheme and is taxed nothing. The
    // seeded No Tax isn't looked for: Settings can delete it, or give it a rate.
    private async Task<TaxingScheme?> SupplierSchemeAsync(int supplierId, IReadOnlyList<TaxingScheme> all, CancellationToken cancellationToken)
    {
        var supplier = await suppliers.FindAsync(supplierId, cancellationToken);
        return all.FirstOrDefault(t => t.Id == supplier?.TaxingSchemeId && t.IsActive);
    }

    // A step on a saved order in one of the steps it can be taken from, over the order as the form opened it.
    private async Task StepAsync(
        PurchaseOrderStep step, PurchaseOrderStatus[] from, string fromWords, Func<PurchaseOrder, Task> take, CancellationToken cancellationToken = default)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.PurchaseOrders);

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

    // The saved lines that keep the factor they were saved at, by id: every one of a settled order; of an open one, a line
    // in a unit its item no longer has that it was kept in before its standard unit changed (docs/adr/0044).
    private async Task<Dictionary<int, (int ItemId, int UnitId, decimal Factor)>> KeptFactorsAsync(
        PurchaseOrder stored, bool settled, IReadOnlyDictionary<int, ReceivingItem> lineItems, CancellationToken cancellationToken)
    {
        var saved = stored.Lines.ToDictionary(l => l.Id, l => (l.ItemId, l.UnitId, Factor: l.UomFactor));
        if (settled)
        {
            return saved;
        }

        var dropped = saved.Where(l => lineItems.TryGetValue(l.Value.ItemId, out var item) && !item.FactorsByUnit.ContainsKey(l.Value.UnitId)).ToList();
        if (dropped.Count == 0)
        {
            return [];
        }

        var former = await items.FormerStandardUnitsAsync(dropped.Select(l => l.Value.ItemId), cancellationToken);
        return dropped.Where(l => former.Contains((l.Value.ItemId, l.Value.UnitId))).ToDictionary(l => l.Key, l => l.Value);
    }

    // The order as typed, over the one saved: a new one numbered and open; a saved one at any step but cancelled takes its
    // lines, supplier, dates and taxing scheme as typed, the lines goods came against kept (docs/adr/0043), and its receipts
    // let go of lines taken away or now of another item; what came keeps up with it. The order, and the receipts changed.
    private async Task<Prepared> PrepareAsync(PurchaseOrderSaveRequest request, int userId, CancellationToken cancellationToken)
    {
        var typed = PurchaseOrderMapping.Entity(request.Order);
        if (typed.Id == 0)
        {
            typed.Status = PurchaseOrderStatus.Placed;
            typed.CreatedByUserId = userId;
            await EnsureLocationAsync(typed.LocationId, null, cancellationToken);
            await TakeSchemeAsync(typed, null, cancellationToken);
            PurchaseOrderRules.Normalize(typed, await ReceivingItems.OfAsync(items, typed.Lines.Select(l => l.ItemId), cancellationToken));
            typed.Number = await numbers.TakeNumberAsync(FormNumbers.PurchaseOrders, typed.OrderedOn.Year, cancellationToken);
            await orders.SaveAsync(typed, cancellationToken);
            return new(typed, [], typed.Lines, [], [], false);
        }

        await orders.LockAsync(typed.Id, cancellationToken);
        var stored = await orders.FindAsync(typed.Id, cancellationToken) ?? throw new BusinessRuleException(PurchaseOrderQueries.GoneText);
        SavedVersionRules.EnsureNotSavedSince(stored.Number ?? "the draft order", stored.UpdatedAt, request.OpenedSavedAt);
        if (!PurchaseOrderRules.CanEdit(stored.Status))
        {
            throw new BusinessRuleException($"{stored.Number ?? "The draft"} is {Words(stored.Status)}, so it doesn't change.");
        }

        await EnsureLocationAsync(typed.LocationId, stored.LocationId, cancellationToken);
        var ofOrder = await receipts.OfOrderAsync(stored.Id, cancellationToken);
        // What came: its posted receipts, and those Reopen voided, which still settle the order (its tax and units) and
        // move with its supplier, but hold none of its lines (docs/adr/0043).
        var came = ofOrder.Where(r => r.Status != ReceiptStatus.Draft).ToList();
        foreach (var line in typed.Lines)
        {
            // A line naming one that isn't this order's is a new line; one that is keeps what came against it.
            if (stored.Lines.FirstOrDefault(s => s.Id == line.Id) is { } was)
            {
                (line.ReceivedStandardQuantity, line.ReturnedStandardQuantity) = (was.ReceivedStandardQuantity, was.ReturnedStandardQuantity);
            }
            else
            {
                line.Id = 0;
            }
        }

        (typed.Number, typed.CreatedByUserId) = (stored.Number, stored.CreatedByUserId);
        // Once goods have come, or once it's completed, the order is settled as it was saved: it keeps the tax it was saved
        // at until another scheme is picked, and each saved line still in its unit the factor it was saved at, whatever the
        // item's units are now, so a correction doesn't move what's ordered, or still to come, under it. An open order
        // nothing has come against takes its scheme's rate and the item's units as they are, as it always has, but a line in
        // its item's old standard unit (docs/adr/0044), which keeps the factor it was converted to; a line in any other unit
        // its item no longer has is refused, as ever.
        var settled = came.Count > 0 || stored.Status != PurchaseOrderStatus.Placed;
        if (!settled || typed.TaxingSchemeId != stored.TaxingSchemeId)
        {
            await TakeSchemeAsync(typed, stored.TaxingSchemeId, cancellationToken);
        }
        else
        {
            (typed.TaxName, typed.TaxRate) = (stored.TaxName, stored.TaxRate);
        }

        var lineItems = await ReceivingItems.OfAsync(items, typed.Lines.Concat(stored.Lines).Select(l => l.ItemId), cancellationToken);
        PurchaseOrderRules.Normalize(typed, lineItems, await KeptFactorsAsync(stored, settled, lineItems, cancellationToken));
        var keepUp = EnsureWhatCameKept(stored, typed, came, lineItems);
        typed.Status = PurchaseOrderRules.AfterEdit(stored.Status, stored.Lines, typed.Lines);
        typed.Reason = typed.Status == PurchaseOrderStatus.ClosedShort ? stored.Reason : null;
        typed.Number ??= await numbers.TakeNumberAsync(FormNumbers.PurchaseOrders, typed.OrderedOn.Year, cancellationToken);
        // A completed order is history: correcting it leaves the supplier's catalog to the orders since.
        List<PurchaseOrderLine> repriced = PurchaseOrderRules.IsCompleted(stored.Status) ? [] : Repriced(stored.Lines, stored.SupplierId, typed);
        var trimmed = await LetGoOfLinesAsync(ofOrder, typed.Lines.Where(l => l.Id != 0).ToDictionary(l => l.Id, l => l.ItemId), cancellationToken);
        await orders.SaveAsync(typed, cancellationToken);
        var (keptUp, itemsMoved) = await KeepUpWhatCameAsync(stored.SupplierId, typed, ofOrder, keepUp, cancellationToken);
        return new(typed, trimmed, repriced, keptUp, itemsMoved, keepUp.MovesSupplier);
    }

    // What came on the order stays as it came (docs/adr/0043): the lines a posted receipt names, rejected or not (what Reopen
    // voided counts for nothing), and its date no later than the first day goods came. What the save changes of it, worked
    // out before anything is written: another supplier or price for it rewrites its receipts and returns, which takes what
    // posting them takes, Receiving's Edit right, besides the order's own, as Reopen does.
    private KeepUp EnsureWhatCameKept(PurchaseOrder stored, PurchaseOrder typed, List<Receipt> came, IReadOnlyDictionary<int, ReceivingItem> lineItems)
    {
        PurchaseOrderRules.EnsureWhatCameKept(
            stored, typed, came.Where(r => r.Status == ReceiptStatus.Posted).SelectMany(r => r.Lines).Select(l => l.PurchaseOrderLineId).OfType<int>().ToHashSet(), lineItems);
        PurchaseOrderRules.EnsureOrderedBeforeGoodsCame(
            stored, typed, came.Where(r => r.Status == ReceiptStatus.Posted).SelectMany(r => r.Lines.Select(l => (DateOnly?)(l.ReceivedOn ?? r.ReceivedOn))).Min());
        var keepUp = KeepUp.Of(stored, typed, came);
        if (keepUp.ChangesWhatCame && !AccessRules.CanEdit(current.User, AccessArea.Receiving))
        {
            throw new NoRightException(
                $"Goods have come on {stored.Number}, so another supplier or price changes its RRs too, and you don't have the right to change Receiving. An administrator can give it in Settings → Users.");
        }

        return keepUp;
    }

    // What a save changes of what came on the order (docs/adr/0043): another supplier for its posted or voided receipts, their
    // returns and lots; and the price of each posted receipt line whose order line's price or discount the save changed, at its
    // order line's price after discount, in its own unit. A receipt line of a line whose price stayed keeps the price it came
    // at.
    private sealed record KeepUp(bool MovesSupplier, IReadOnlyList<(int ReceiptId, int LineId, decimal UnitPrice)> Prices)
    {
        public bool ChangesWhatCame => MovesSupplier || Prices.Count > 0;

        public static KeepUp Of(PurchaseOrder stored, PurchaseOrder typed, List<Receipt> came)
        {
            var repricedIds = typed.Lines
                .Where(l => stored.Lines.FirstOrDefault(s => s.Id == l.Id) is { } was
                    && (was.UnitPrice, was.Discount, was.IsDiscountPercent) != (l.UnitPrice, l.Discount, l.IsDiscountPercent))
                .Select(l => l.Id)
                .ToHashSet();
            List<(int ReceiptId, int LineId, decimal UnitPrice)> prices = [];
            foreach (var receipt in came.Where(r => r.Status == ReceiptStatus.Posted))
            {
                foreach (var line in receipt.Lines)
                {
                    if (line.PurchaseOrderLineId is { } lineId && repricedIds.Contains(lineId)
                        && PurchaseOrderReceivingRules.UnitPriceOf(typed.Lines.First(o => o.Id == lineId), line.UomFactor) is var price && price != line.UnitPrice)
                    {
                        prices.Add((receipt.Id, line.Id, price));
                    }
                }
            }

            return new(typed.SupplierId != stored.SupplierId && came.Count > 0, prices);
        }
    }

    // What came keeps up with its order (docs/adr/0043), as <paramref name="keepUp"/> worked it out: another supplier takes its
    // receipts and returns, drafts among them, the lots only it brought in and its items' last supplier; each posted receipt
    // line repriced takes its new price. The receipts changed, and the items whose last supplier moved.
    private async Task<(IReadOnlyList<int> Receipts, IReadOnlyList<int> ItemsMoved)> KeepUpWhatCameAsync(
        int storedSupplierId, PurchaseOrder saved, IReadOnlyList<Receipt> ofOrder, KeepUp keepUp, CancellationToken cancellationToken)
    {
        HashSet<int> changed = [];
        IReadOnlyList<int> itemsMoved = [];
        // A return is only of what a receipt brought: an order with none has none to move.
        if (saved.SupplierId != storedSupplierId && ofOrder.Count > 0)
        {
            changed.UnionWith(ofOrder.Select(r => r.Id));
            itemsMoved = await orders.MoveToSupplierAsync(saved.Id, storedSupplierId, saved.SupplierId, cancellationToken);
        }

        if (keepUp.Prices.Count > 0)
        {
            await receipts.SetLinePricesAsync([.. keepUp.Prices.Select(p => (p.LineId, p.UnitPrice))], cancellationToken);
            changed.UnionWith(keepUp.Prices.Select(p => p.ReceiptId));
        }

        return ([.. changed], itemsMoved);
    }

    // A save's order, the receipts that let go of its lines, its lines whose price is new, for the supplier's catalog, the
    // receipts that kept up with it, the items whose last supplier moved with it, and whether what came moved to another
    // supplier.
    private sealed record Prepared(
        PurchaseOrder Order, IReadOnlyList<int> Trimmed, IReadOnlyList<PurchaseOrderLine> Repriced, IReadOnlyList<int> KeptUp, IReadOnlyList<int> ItemsMoved,
        bool MovedWhatCame);

    // The order's receipts let go of each of its lines taken away, or now of another item (each would keep it from going):
    // its Receive tab's draft drops the lines naming one, a draft left with none going, and a receipt Reopen voided no
    // longer names it (docs/adr/0043). A posted receipt's line stays (EnsureWhatCameKept). The ids of the receipts changed.
    private async Task<IReadOnlyList<int>> LetGoOfLinesAsync(IReadOnlyList<Receipt> ofOrder, Dictionary<int, int> keptLineItems, CancellationToken cancellationToken)
    {
        // A receipt line keeps the order line it names while the order keeps it, of the line's item.
        bool Keeps(ReceiptLine l) => l.PurchaseOrderLineId is not { } id || (keptLineItems.TryGetValue(id, out var item) && item == l.ItemId);
        List<int> changed = [];
        foreach (var draft in ofOrder.Where(r => r.Status == ReceiptStatus.Draft))
        {
            // A line naming an order line taken away, or now of another item, goes.
            var kept = draft.Lines.Where(Keeps).ToList();
            if (kept.Count == draft.Lines.Count)
            {
                continue;
            }

            if (kept.Count == 0)
            {
                await receipts.DeleteAsync(draft.Id, cancellationToken);
            }
            else
            {
                draft.Lines = kept;
                await receipts.SaveAsync(draft, cancellationToken);
            }

            changed.Add(draft.Id);
        }

        // A voided receipt's line lets go of it, keeping what came, and its lot, as voided: the order line goes, or takes
        // another item, as it couldn't while it held it.
        var released = ofOrder.Where(r => r.Status == ReceiptStatus.Voided).SelectMany(r => r.Lines).Where(l => !Keeps(l))
            .Select(l => l.PurchaseOrderLineId!.Value).Distinct().ToList();
        if (released.Count > 0)
        {
            changed.AddRange(await receipts.ReleaseOrderLinesAsync(released, cancellationToken));
        }

        return changed;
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

    // An order whose lines can change takes its taxing scheme's tax name and rate: one in use, or the one it already names;
    // with none picked, the supplier's, else none, at 0%.
    private async Task TakeSchemeAsync(PurchaseOrder typed, int? storedSchemeId, CancellationToken cancellationToken)
    {
        var all = await schemes.GetAllAsync(cancellationToken);
        var scheme = typed.TaxingSchemeId is { } id
            ? all.FirstOrDefault(t => t.Id == id && (t.IsActive || t.Id == storedSchemeId))
                ?? throw new BusinessRuleException("That taxing scheme isn't in use any more. Pick another.")
            : await SupplierSchemeAsync(typed.SupplierId, all, cancellationToken);
        (typed.TaxingSchemeId, typed.TaxName, typed.TaxRate) = (scheme?.Id, scheme?.TaxName ?? string.Empty, scheme?.Rate ?? 0m);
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
        PurchaseOrderStatus.Placed => "open",
        PurchaseOrderStatus.PartlyReceived => "partly received",
        PurchaseOrderStatus.Received or PurchaseOrderStatus.ClosedShort => "completed",
        _ => status.ToString().ToLowerInvariant(),
    };
}

/// <summary>A purchase order to and from what crosses the wire.</summary>
internal static class PurchaseOrderMapping
{
    public static PurchaseOrderDetail Detail(PurchaseOrder o, string? createdBy) => new(
        o.Id, o.Number, o.Status, o.OrderedOn, o.SupplierId, o.ExpectedOn, o.Remarks, o.Reason, o.CreatedByUserId, createdBy, o.UpdatedAt,
        [.. o.Lines.Select(l => new PurchaseOrderLineDetail(
            l.Id, l.ItemId, l.UnitId, l.Quantity, l.UnitPrice, l.UomFactor, l.StandardQuantity, l.ReceivedStandardQuantity,
            l.Discount, l.IsDiscountPercent))],
        o.LocationId, o.SupplierReference, o.TaxRate, o.TaxingSchemeId, o.TaxName);

    public static PurchaseOrder Entity(PurchaseOrderDetail d) => new()
    {
        Id = d.Id,
        OrderedOn = d.OrderedOn,
        SupplierId = d.SupplierId,
        ExpectedOn = d.ExpectedOn,
        LocationId = d.LocationId,
        SupplierReference = d.SupplierReference,
        Remarks = d.Remarks,
        TaxingSchemeId = d.TaxingSchemeId,
        Lines = [.. d.Lines.Select(l => new PurchaseOrderLine
        {
            Id = l.Id, ItemId = l.ItemId, UnitId = l.UnitId, Quantity = l.Quantity, UnitPrice = l.UnitPrice,
            Discount = l.Discount, IsDiscountPercent = l.IsDiscountPercent,
        })],
    };
}
