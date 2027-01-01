using System.Globalization;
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
using TinapayanMMS.UseCases.Saving;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Wire;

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
    /// Complete Order: ends a placed order, with why when some of it is still to come (completed short). One that has come
    /// in full is completed by Receive Everything as it comes.
    /// </summary>
    Task CompleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>
    /// Reopens a completed order so more can come against it (docs/adr/0045): what came stays received and in stock, and the
    /// rest is on order again. Undoing a delivery is taking its lines off the Receive tab and saving. A cancelled order is
    /// reopened too, as inFlow's is: open again, as it was before it was cancelled.
    /// </summary>
    Task ReopenAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>Cancels an order nothing has come against.</summary>
    Task CancelAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes a draft from before orders were numbered on their first save, or, an administrator's alone, an order at any
    /// step that nothing has come against. Its number isn't used again.
    /// Refused when it's been saved since <see cref="PurchaseOrderStep.OpenedSavedAt"/>.
    /// </summary>
    Task DeleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken);

    /// <summary>Make Purchase Orders: an open order per supplier with its lines, each numbered; their ids.</summary>
    Task<IReadOnlyList<int>> MakeOrdersAsync(MakeOrdersRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IPurchaseOrderQueries"/>
internal sealed class PurchaseOrderQueries(
    IPurchaseOrderRepository orders, IItemRepository items, IUnitOfMeasureRepository units, ISupplierRepository suppliers,
    ILocationRepository locations, ITaxingSchemeRepository schemes, IStockReads stock, IUserRepository users, IStoresSettingsRepository settings,
    ICategoryRepository categories, ICurrentUser current) : IPurchaseOrderQueries
{
    public const string GoneText = "That purchase order no longer exists. It may have been deleted on another computer.";

    public async Task<IReadOnlyList<PurchaseOrderSummary>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PurchaseOrders);
        var names = (await suppliers.ListAsync(cancellationToken)).ToDictionary(s => s.Id, s => s.Name);
        return [.. (await orders.ListAsync(cancellationToken)).Select(listed =>
        {
            var o = listed.Order;
            return new PurchaseOrderSummary(
                o.Id, o.Number, o.Status, o.OrderedOn, o.SupplierId, names.GetValueOrDefault(o.SupplierId, "?"), o.ExpectedOn,
                o.CreatedByUserId, o.UpdatedAt, PurchaseOrderRules.ReceivedPercent([(listed.Ordered, listed.Came)]),
                AllIn: PurchaseOrderRules.Remaining(listed.Ordered, listed.Came) == 0m);
        })];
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
        var allSchemes = await schemes.GetAllAsync(cancellationToken);
        var (prices, starts) = await CatalogPricesAsync(all, allSuppliers, cancellationToken);
        var stores = await settings.GetAsync(cancellationToken);
        return new(
            [.. all.Select(ReceivingItems.ChoiceOf)],
            [.. (await units.GetAllAsync(cancellationToken)).Select(u => new UnitOfMeasureDetail(u.Id, u.Name, u.Abbreviation))],
            [.. allSuppliers.Select(s => new Choice(s.Id, s.Name, s.IsActive))],
            prices,
            [.. (await locations.GetAllAsync(cancellationToken)).Select(LocationDetails.Of)],
            await LastPricesAsync(cancellationToken),
            [.. allSchemes.Select(TaxingSchemeDetail.Of)],
            starts,
            ReceivingFields.Of(stores),
            stores.AllowsNegativeStock,
            await FiguresAsync(all, cancellationToken));
    }

    // Not rounded: a sack's price per gram would come back as another price of the sack. The form rounds what it makes of it.
    private async Task<IReadOnlyList<LastOrderedPrice>> LastPricesAsync(CancellationToken cancellationToken) =>
        [.. (await orders.LastOrderedLinesAsync(cancellationToken)).Select(l => new LastOrderedPrice(
            l.Line.ItemId, l.Line.UnitPrice / l.Line.UomFactor, l.VatType, l.TaxRate))];

    private async Task<IReadOnlyList<ItemFigures>> FiguresAsync(IReadOnlyList<Item> all, CancellationToken cancellationToken)
    {
        var categoryNames = (await categories.GetAllAsync(cancellationToken)).ToDictionary(c => c.Id, c => c.Name);
        var onHand = await stock.OnHandAsync(cancellationToken);
        var onOrder = await orders.OnOrderAsync(cancellationToken);
        return
        [
            .. all.Select(i => new ItemFigures(
                i.Id, i.CategoryId is { } category ? categoryNames.GetValueOrDefault(category) : null,
                onHand.GetValueOrDefault(i.Id), onOrder.GetValueOrDefault(i.Id), i.ReorderPoint)),
        ];
    }

    // Every supplier's catalog prices, each per its item's purchasing unit, and the taxing scheme and VAT the orders of each start with.
    private async Task<(List<CatalogPrice> Prices, List<SupplierTaxingScheme> Starts)> CatalogPricesAsync(
        IReadOnlyList<Item> allItems, IReadOnlyList<Supplier> allSuppliers, CancellationToken cancellationToken)
    {
        var factors = allItems.ToDictionary(i => i.Id, i => i.PurchasingFactor ?? 1m);
        List<CatalogPrice> prices =
        [
            // An item added since the items were read has no factor here, and isn't among the choices either.
            .. (await items.CatalogEntriesAsync(cancellationToken)).Where(c => factors.ContainsKey(c.ItemId))
                .Select(c => new CatalogPrice(c.SupplierId, c.ItemId, c.LastPrice, factors[c.ItemId])),
        ];

        var including = await orders.SuppliersIncludingTaxAsync(cancellationToken);
        return (prices, [.. allSuppliers.Select(s => new SupplierTaxingScheme(s.Id, s.TaxingSchemeId, including.Contains(s.Id) ? VatType.Inclusive : VatType.Exclusive))]);
    }

    public async Task<IReadOnlyList<ReorderLine>> ReorderAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanView(current.User, AccessArea.PurchaseOrders);
        var onHand = await stock.OnHandAsync(cancellationToken);
        var onOrder = await orders.OnOrderAsync(cancellationToken);
        var unitNames = (await units.GetAllAsync(cancellationToken)).ToDictionary(u => u.Id, u => u.Abbreviation);
        var supplierNames = (await suppliers.ListAsync(cancellationToken)).Where(s => s.IsActive).ToDictionary(s => s.Id, s => s.Name);
        var lastOrdered = (await orders.LastOrderedLinesAsync(cancellationToken)).ToDictionary(l => l.Line.ItemId);
        var lastPrices = (await items.CatalogEntriesAsync(cancellationToken)).ToDictionary(c => (c.SupplierId, c.ItemId), c => c.LastPrice);
        List<ReorderLine> due = [];
        // A non-stocked item (docs/adr/0047) has no stock to run low.
        foreach (var item in (await items.ListAsync(cancellationToken)).Where(i => i.IsActive && i.ReorderPoint is not null && ReceivingItems.IsStocked(i)))
        {
            var (have, coming) = (onHand.GetValueOrDefault(item.Id), onOrder.GetValueOrDefault(item.Id));
            if (!ReorderRules.IsDue(have, coming, item.ReorderPoint))
            {
                continue;
            }

            var unitId = item.PurchasingUnitId ?? item.StandardUnitId;
            var factor = item.PurchasingFactor ?? 1m;
            var supplierId = new[] { item.PreferredSupplierId, item.LastSupplierId }.FirstOrDefault(id => id is { } s && supplierNames.ContainsKey(s));
            decimal? price = null;
            if (supplierId is { } supplier)
            {
                if (lastPrices.GetValueOrDefault((supplier, item.Id)) is > 0m and var last)
                {
                    price = last;
                }
                else if (lastOrdered.GetValueOrDefault(item.Id) is { } ordered)
                {
                    // None of theirs yet, or an import's 0: what was paid as it was last ordered, from anyone, as an order's line starts.
                    price = VatRules.Paid(UnitConversionRules.Rescale(ordered.Line.UnitPrice, ordered.Line.UomFactor, factor), ordered.VatType, ordered.TaxRate);
                }
            }

            due.Add(new ReorderLine(
                item.Id, item.Name, have, coming, item.ReorderPoint!.Value, unitNames.GetValueOrDefault(item.StandardUnitId, string.Empty),
                unitId, unitNames.GetValueOrDefault(unitId, string.Empty), factor,
                ReorderRules.Suggest(have, coming, item.ReorderPoint.Value, item.ReorderQuantity, factor),
                supplierId, supplierId is { } named ? supplierNames[named] : null, price));
        }

        return [.. due.OrderBy(d => d.Supplier ?? "￿", StringComparer.CurrentCultureIgnoreCase).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}

/// <inheritdoc cref="IPurchaseOrderEditor"/>
internal sealed class PurchaseOrderEditor(
    IUnitOfWork unitOfWork, IPurchaseOrderRepository orders, IPurchaseOrderStockRepository stockLines, IItemRepository items, ISupplierRepository suppliers,
    ILocationRepository locations, ITaxingSchemeRepository schemes, IFormNumberSource numbers, ICurrentUser current, IChangeFeed changes,
    TimeProvider clock, IStockReturnRepository returns, SaveOnce once) : IPurchaseOrderEditor
{
    public async Task<int> SaveAsync(PurchaseOrderSaveRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.PurchaseOrders);
        Prepared? prepared = null;
        var id = await once.RunAsync(
            request.SaveKey, PurchaseOrderStatus.Placed, request, PurchasingWireJson.Default.PurchaseOrderSaveRequest,
            async made => StandingOf(await orders.FindAsync(made, cancellationToken)),
            async () =>
            {
                prepared = await PrepareAsync(request, user.Id, cancellationToken);
                return prepared.Order.Id;
            },
            cancellationToken);
        changes.Published(ChangeArea.PurchaseOrders, id);
        if (prepared is { MovedWhatCame: true })
        {
            // What came on it is priced or supplied otherwise now.
            changes.Published(ChangeArea.Stock, 0);
        }

        foreach (var itemId in prepared?.ItemsMoved ?? [])
        {
            changes.Published(ChangeArea.Items, itemId);
        }

        return id;
    }

    // A return to the supplier (docs/adr/0050) names the supplier the goods came from: the order keeps it while one does.
    private async Task EnsureSupplierKeptAsync(PurchaseOrder stored, PurchaseOrder typed, IReadOnlyList<ReceivedLine> came, CancellationToken cancellationToken)
    {
        if (typed.SupplierId == stored.SupplierId || came.Count == 0)
        {
            return;
        }

        var against = await returns.AgainstAsync(ReturnDirection.ToSupplier, [.. came.Select(c => c.Id)], cancellationToken);
        if (against.Count > 0)
        {
            throw new BusinessRuleException($"Some of what was received on {stored.Number} is on {against[0].Number}, a return to its supplier, so its supplier stays.");
        }
    }

    public async Task CompleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken) =>
        await StepAsync(step, [PurchaseOrderStatus.Placed, PurchaseOrderStatus.PartlyReceived], "placed", order =>
        {
            if (PurchaseOrderRules.EndsShort(order.Lines))
            {
                order.Reason = TextRules.Required(step.Reason, PurchaseOrder.ReasonMaxLength, "why the rest will not be received");
                order.Status = PurchaseOrderStatus.ClosedShort;
            }
            else
            {
                (order.Reason, order.Status) = (null, PurchaseOrderStatus.Received);
            }

            return Task.CompletedTask;
        }, cancellationToken: cancellationToken);

    public async Task ReopenAsync(PurchaseOrderStep step, CancellationToken cancellationToken) =>
        await StepAsync(step, [.. Enum.GetValues<PurchaseOrderStatus>().Where(PurchaseOrderRules.CanReopen)], "completed or cancelled", order =>
        {
            // What came stays received and in stock (docs/adr/0045): only the rest is on order again. A cancelled order had
            // nothing come against it, so it's open as it was, and why it was cancelled goes.
            order.Status = PurchaseOrderRules.OpenStatus(order.Lines);
            order.Reason = null;
            return Task.CompletedTask;
        }, cancellationToken: cancellationToken);

    public async Task CancelAsync(PurchaseOrderStep step, CancellationToken cancellationToken) =>
        await StepAsync(
            step,
            [.. Enum.GetValues<PurchaseOrderStatus>().Where(PurchaseOrderRules.CanCancel)],
            "open with nothing come against it",
            order =>
            {
                if (order.Lines.Any(l => l.ReceivedStandardQuantity > 0m))
                {
                    throw new BusinessRuleException($"Goods have been received against {order.Number}: complete it instead.");
                }

                order.Reason = TextRules.Required(step.Reason, PurchaseOrder.ReasonMaxLength, "why it is cancelled");
                order.Status = PurchaseOrderStatus.Cancelled;
                return Task.CompletedTask;
            },
            cancellationToken: cancellationToken);

    public async Task DeleteAsync(PurchaseOrderStep step, CancellationToken cancellationToken)
    {
        var id = step.Id;
        AccessRules.EnsureCanEdit(current.User, AccessArea.PurchaseOrders);
        await unitOfWork.RunAsync(
            async () =>
            {
                // Locked first, as receiving on it is: a save on another PC ends before this looks, or finds it gone.
                await orders.LockAsync(id, cancellationToken);
                var stored = await orders.FindAsync(id, cancellationToken) ?? throw new BusinessRuleException(PurchaseOrderQueries.GoneText);
                SavedVersionRules.EnsureNotSavedSince(stored.Number ?? "the draft order", stored.UpdatedAt, step.OpenedSavedAt);
                EnsureCanDelete(stored, await stockLines.ReceivedOfOrderAsync(id, cancellationToken));
                await orders.DeleteAsync(id, cancellationToken);
                return true;
            },
            cancellationToken);
        changes.Published(ChangeArea.PurchaseOrders, id);
    }

    // A numbered order goes only at an administrator's hand; and any only while nothing has come in on it: what came stays
    // with the order it came on (docs/adr/0045).
    private void EnsureCanDelete(PurchaseOrder order, IReadOnlyList<ReceivedLine> received)
    {
        if (order.Number is not null && !current.User.IsAdministrator)
        {
            throw new BusinessRuleException($"{order.Number} is numbered, so it is kept: cancel it instead. Only an administrator can delete it.");
        }

        if (received.Count > 0)
        {
            // What can still be done with it instead: Cancel only while nothing came, and nothing once it's completed.
            var instead = order.Status switch
            {
                PurchaseOrderStatus.Placed or PurchaseOrderStatus.PartlyReceived => ": complete it instead",
                _ => string.Empty,
            };
            throw new BusinessRuleException($"Goods were received on {order.Number ?? "the order"}, so it is kept{instead}.");
        }
    }

    // Reorder Stock has nowhere to type a price, so an item with none known isn't ordered as if it were free (docs/adr/0053).
    private async Task EnsurePricedAsync(MakeOrdersRequest request, CancellationToken cancellationToken)
    {
        var unpriced = request.Lines.Where(l => l.UnitPrice <= 0m).Select(l => l.ItemId).ToHashSet();
        if (unpriced.Count > 0)
        {
            var names = (await items.ListAsync(cancellationToken)).Where(i => unpriced.Contains(i.Id)).Select(i => i.Name).Order(StringComparer.CurrentCultureIgnoreCase);
            throw new BusinessRuleException($"No price is known for: {string.Join(", ", names)}. Clear what has none, and order it on a new purchase order, where you can type its price.");
        }
    }

    public const string OrderedSinceText = "Orders already created, without your last changes.";
    public const string OrdersMovedOnText = "Orders already created, then cancelled or deleted.";

    // An order goods came on, or one completed, still stands as it was made; one cancelled doesn't.
    private static PurchaseOrderStatus? StandingOf(PurchaseOrder? order) =>
        order is null ? null : order.Status == PurchaseOrderStatus.Cancelled ? PurchaseOrderStatus.Cancelled : PurchaseOrderStatus.Placed;

    private static List<int> IdsOf(string answer) =>
        [.. answer.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(id => int.Parse(id, CultureInfo.InvariantCulture))];

    // One gone since, and the rows it was made from are out of date: refused, so they're read again, rather than all made anew.
    private async Task<Standing> StandingOfAsync(string made, CancellationToken cancellationToken)
    {
        foreach (var id in IdsOf(made))
        {
            if (StandingOf(await orders.FindAsync(id, cancellationToken)) != PurchaseOrderStatus.Placed)
            {
                return Standing.MovedOn;
            }
        }

        return Standing.AsLeft;
    }

    public async Task<IReadOnlyList<int>> MakeOrdersAsync(MakeOrdersRequest request, CancellationToken cancellationToken)
    {
        var user = current.User;
        AccessRules.EnsureCanEdit(user, AccessArea.PurchaseOrders);
        await EnsurePricedAsync(request, cancellationToken);
        var today = DateOnly.FromDateTime(clock.GetLocalNow().DateTime);
        var answer = await once.RunAsync(
            request.SaveKey, "make", request, PurchasingWireJson.Default.MakeOrdersRequest, made => StandingOfAsync(made, cancellationToken),
            async () => string.Join(',', (await MakeAsync(request, user.Id, today, cancellationToken)).Select(id => id.ToString(CultureInfo.InvariantCulture))),
            new(OrderedSinceText, OrdersMovedOnText), cancellationToken);
        var ids = IdsOf(answer);
        foreach (var id in ids)
        {
            changes.Published(ChangeArea.PurchaseOrders, id);
        }

        return ids;
    }

    // An order a supplier, numbered; their ids.
    private async Task<List<int>> MakeAsync(MakeOrdersRequest request, int userId, DateOnly today, CancellationToken cancellationToken)
    {
        var all = await schemes.GetAllAsync(cancellationToken);
        List<int> made = [];
        foreach (var bySupplier in request.Lines.GroupBy(l => l.SupplierId))
        {
            var order = await StartedOrderAsync(bySupplier.Key, all, cancellationToken);
            order.Number = await numbers.TakeNumberAsync(FormNumbers.PurchaseOrders, today.Year, cancellationToken);
            order.OrderedOn = today;
            order.CreatedByUserId = userId;
            order.Lines = [.. bySupplier.Select(l => new PurchaseOrderLine
            {
                ItemId = l.ItemId, UnitId = l.UnitId, Quantity = l.Quantity,
                UnitPrice = VatRules.Convert(l.UnitPrice, VatType.Inclusive, order.VatType, order.TaxRate),
            })];
            PurchaseOrderRules.Normalize(order, await ReceivingItems.OfAsync(items, order.Lines.Select(l => l.ItemId), cancellationToken));
            made.Add(await orders.SaveAsync(order, cancellationToken));
        }

        return made;
    }

    // An open order for a supplier, on their taxing scheme, its prices standing to VAT as their last order's did (docs/adr/0051).
    private async Task<PurchaseOrder> StartedOrderAsync(int supplierId, IReadOnlyList<TaxingScheme> all, CancellationToken cancellationToken)
    {
        var scheme = await SupplierSchemeAsync(supplierId, all, cancellationToken);
        var including = await orders.SuppliersIncludingTaxAsync(cancellationToken);
        return new PurchaseOrder
        {
            Status = PurchaseOrderStatus.Placed,
            SupplierId = supplierId,
            TaxingSchemeId = scheme?.Id,
            TaxName = scheme?.TaxName ?? string.Empty,
            TaxRate = scheme?.Rate ?? 0m,
            PricesIncludeTax = VatRules.StartOf(scheme?.Rate ?? 0m, including.Contains(supplierId)) == VatType.Inclusive,
        };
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
            return await PrepareNewAsync(typed, request.Order.VatType ?? VatType.Exclusive, userId, cancellationToken);
        }

        await orders.LockAsync(typed.Id, cancellationToken);
        var stored = await orders.FindAsync(typed.Id, cancellationToken) ?? throw new BusinessRuleException(PurchaseOrderQueries.GoneText);
        SavedVersionRules.EnsureNotSavedSince(stored.Number ?? "the draft order", stored.UpdatedAt, request.OpenedSavedAt);
        if (!PurchaseOrderRules.CanEdit(stored.Status))
        {
            throw new BusinessRuleException($"{stored.Number ?? "The draft"} is {Words(stored.Status)}, so it does not change.");
        }

        await EnsureLocationAsync(typed.LocationId, stored.LocationId, cancellationToken);
        // What came in on it (docs/adr/0045), which settles the order: its tax, its units and its lines' prices.
        var came = await stockLines.ReceivedOfOrderAsync(stored.Id, cancellationToken);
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
        await EnsureSupplierKeptAsync(stored, typed, came, cancellationToken);

        await TakeTaxAsync(typed, request.Order.VatType, stored, settled, cancellationToken);
        var lineItems = await ReceivingItems.OfAsync(items, typed.Lines.Concat(stored.Lines).Select(l => l.ItemId), cancellationToken);
        PurchaseOrderRules.Normalize(typed, lineItems, await KeptFactorsAsync(stored, settled, lineItems, cancellationToken));
        var keepUp = EnsureWhatCameKept(stored, typed, came, lineItems);
        typed.Status = PurchaseOrderRules.AfterEdit(stored.Status, stored.Lines, typed.Lines);
        typed.Reason = typed.Status == PurchaseOrderStatus.ClosedShort ? stored.Reason : null;
        typed.Number ??= await numbers.TakeNumberAsync(FormNumbers.PurchaseOrders, typed.OrderedOn.Year, cancellationToken);
        await items.LockAsync(came.Select(l => l.ItemId), cancellationToken);
        await orders.SaveAsync(typed, cancellationToken);
        var itemsMoved = await KeepUpWhatCameAsync(stored.SupplierId, typed, keepUp, cancellationToken);
        var priced = await KeepSupplierPricesAsync(stored, typed, came, cancellationToken);
        return new(typed, [.. itemsMoved.Union(priced)], keepUp.MovesSupplier);
    }

    // A new order, numbered and open.
    private async Task<Prepared> PrepareNewAsync(PurchaseOrder typed, VatType vat, int userId, CancellationToken cancellationToken)
    {
        typed.Status = PurchaseOrderStatus.Placed;
        typed.CreatedByUserId = userId;
        await EnsureLocationAsync(typed.LocationId, null, cancellationToken);
        await TakeSchemeAsync(typed, vat, null, cancellationToken);
        PurchaseOrderRules.Normalize(typed, await ReceivingItems.OfAsync(items, typed.Lines.Select(l => l.ItemId), cancellationToken));
        typed.Number = await numbers.TakeNumberAsync(FormNumbers.PurchaseOrders, typed.OrderedOn.Year, cancellationToken);
        await orders.SaveAsync(typed, cancellationToken);
        return new(typed, [], false);
    }

    // What came on the order stays as it came (docs/adr/0043): the order lines its received lines name, and its date no
    // later than the first day goods came. What the save changes of it, worked out before anything is written: another
    // supplier or price for it rewrites those lines, which takes Receiving's Edit right besides the order's own.
    private KeepUp EnsureWhatCameKept(PurchaseOrder stored, PurchaseOrder typed, IReadOnlyList<ReceivedLine> came, IReadOnlyDictionary<int, ReceivingItem> lineItems)
    {
        PurchaseOrderRules.EnsureWhatCameKept(stored, typed, came.Select(l => l.PurchaseOrderLineId).ToHashSet(), lineItems);
        PurchaseOrderRules.EnsureOrderedBeforeGoodsCame(stored, typed, came.Count == 0 ? null : came.Min(l => l.ReceivedOn));
        var keepUp = KeepUp.Of(stored, typed, came);
        if (keepUp.ChangesWhatCame && !AccessRules.CanEdit(current.User, AccessArea.Receiving))
        {
            throw new NoRightException(
                $"Goods were received on {stored.Number}, so another supplier or price changes what was received too, and you do not have the right to change "
                + "Receiving. An administrator can give it in Settings → Users.");
        }

        return keepUp;
    }

    // What a save changes of what came on the order (docs/adr/0043): another supplier for its items' last supplier; and the price of each received line whose order line's price or discount the save changed, at its order
    // line's price after discount, in its own unit. A line of an order line whose price stayed keeps the price it came at.
    private sealed record KeepUp(bool MovesSupplier, IReadOnlyList<(int LineId, decimal UnitPrice)> Prices)
    {
        public bool ChangesWhatCame => MovesSupplier || Prices.Count > 0;

        public static KeepUp Of(PurchaseOrder stored, PurchaseOrder typed, IReadOnlyList<ReceivedLine> came)
        {
            var repricedIds = typed.Lines
                .Where(l => stored.Lines.FirstOrDefault(s => s.Id == l.Id) is { } was
                    && (was.UnitPrice, was.Discount, was.IsDiscountPercent) != (l.UnitPrice, l.Discount, l.IsDiscountPercent))
                .Select(l => l.Id)
                .ToHashSet();
            List<(int LineId, decimal UnitPrice)> prices = [];
            foreach (var line in came.Where(l => repricedIds.Contains(l.PurchaseOrderLineId)))
            {
                if (PurchaseOrderReceivingRules.UnitPriceOf(typed.Lines.First(o => o.Id == line.PurchaseOrderLineId), line.UomFactor) is var price
                    && price != line.UnitPrice)
                {
                    prices.Add((line.Id, price));
                }
            }

            return new(typed.SupplierId != stored.SupplierId && came.Count > 0, prices);
        }
    }

    // What came keeps up with its order (docs/adr/0043), as <paramref name="keepUp"/> worked it out: another supplier takes
    // its items' last supplier; each received line repriced takes its new price. The
    // items whose last supplier moved.
    private async Task<IReadOnlyList<int>> KeepUpWhatCameAsync(int storedSupplierId, PurchaseOrder saved, KeepUp keepUp, CancellationToken cancellationToken)
    {
        IReadOnlyList<int> itemsMoved = [];
        if (keepUp.MovesSupplier)
        {
            itemsMoved = await orders.MoveToSupplierAsync(saved.Id, storedSupplierId, saved.SupplierId, cancellationToken);
        }

        if (keepUp.Prices.Count > 0)
        {
            await stockLines.SetLinePricesAsync(keepUp.Prices, cancellationToken);
        }

        return itemsMoved;
    }

    // The suppliers' last prices follow a correction of an order goods came on (docs/adr/0053): of every item that came with
    // another supplier or VAT, else of those whose line was repriced. The items. An order nothing has come on prices nothing.
    private async Task<IReadOnlyList<int>> KeepSupplierPricesAsync(
        PurchaseOrder stored, PurchaseOrder saved, IReadOnlyList<ReceivedLine> came, CancellationToken cancellationToken)
    {
        var all = saved.SupplierId != stored.SupplierId || (saved.TaxRate, saved.PricesIncludeTax) != (stored.TaxRate, stored.PricesIncludeTax);
        var repriced = saved.Lines
            .Where(l => stored.Lines.FirstOrDefault(s => s.Id == l.Id) is { } was
                && (was.UnitPrice, was.UomFactor, was.Discount, was.IsDiscountPercent) != (l.UnitPrice, l.UomFactor, l.Discount, l.IsDiscountPercent))
            .Select(l => l.Id)
            .ToHashSet();
        List<int> priced = [.. came.Where(l => all || repriced.Contains(l.PurchaseOrderLineId)).Select(l => l.ItemId).Distinct()];
        foreach (var supplierId in new[] { stored.SupplierId, saved.SupplierId }.Distinct())
        {
            await items.PriceFromDeliveriesAsync(supplierId, priced, cancellationToken);
        }

        return priced;
    }

    // A save's order, the items whose last supplier or price moved with it, and whether what came moved to another supplier.
    private sealed record Prepared(PurchaseOrder Order, IReadOnlyList<int> ItemsMoved, bool MovedWhatCame);

    // A saved order's tax: as it was saved once it's settled, until another scheme is picked or VAT comes on or off it; its
    // prices can still be said to have the VAT in them or not. None sent for how they stand to VAT is as it was.
    private async Task TakeTaxAsync(PurchaseOrder typed, VatType? sent, PurchaseOrder stored, bool settled, CancellationToken cancellationToken)
    {
        var vat = sent ?? (stored.PricesIncludeTax ? VatType.Inclusive : VatType.Exclusive);
        var sameVat = sent is null || (vat == VatType.NoVat) == (stored.VatType == VatType.NoVat);
        if (settled && sameVat && typed.TaxingSchemeId == stored.TaxingSchemeId)
        {
            (typed.TaxName, typed.TaxRate, typed.PricesIncludeTax) = (stored.TaxName, stored.TaxRate, stored.TaxRate > 0m && vat == VatType.Inclusive);
            return;
        }

        await TakeSchemeAsync(typed, vat, stored.TaxingSchemeId, cancellationToken);
    }

    // An order whose lines can change takes its taxing scheme's tax name and rate: one in use, or the one it already names;
    // with none picked, the supplier's, else none, at 0%. No VAT (docs/adr/0051) lets go of a scheme with a rate.
    private async Task TakeSchemeAsync(PurchaseOrder typed, VatType vat, int? storedSchemeId, CancellationToken cancellationToken)
    {
        var all = await schemes.GetAllAsync(cancellationToken);
        var scheme = typed.TaxingSchemeId is { } id
            ? all.FirstOrDefault(t => t.Id == id && (t.IsActive || t.Id == storedSchemeId))
                ?? throw new BusinessRuleException("That taxing scheme is no longer in use. Select another.")
            : vat == VatType.NoVat ? null : await SupplierSchemeAsync(typed.SupplierId, all, cancellationToken);
        if (vat == VatType.NoVat && scheme is { Rate: > 0m })
        {
            scheme = null;
        }

        if (vat == VatType.Inclusive && scheme is null)
        {
            throw new BusinessRuleException("VAT-inclusive prices need a taxing scheme that says its rate. Select one.");
        }

        (typed.TaxingSchemeId, typed.TaxName, typed.TaxRate) = (scheme?.Id, scheme?.TaxName ?? string.Empty, scheme?.Rate ?? 0m);
        typed.PricesIncludeTax = typed.TaxRate > 0m && vat == VatType.Inclusive;
    }

    // A location to receive into is an active one, or the one the order already names.
    private async Task EnsureLocationAsync(int? locationId, int? storedLocationId, CancellationToken cancellationToken)
    {
        if (locationId is { } id && id != storedLocationId
            && !(await locations.GetAllAsync(cancellationToken)).Any(l => l.Id == id && l.IsActive))
        {
            throw new BusinessRuleException("That location is no longer in use. Select another to receive into.");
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
            l.Discount, l.IsDiscountPercent, l.ReturnedStandardQuantity))],
        o.LocationId, o.SupplierReference, o.TaxRate, o.TaxingSchemeId, o.TaxName, o.VatType);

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
