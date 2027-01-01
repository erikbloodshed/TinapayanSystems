using System.Globalization;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.ApplicationCore.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Sms;

/// <summary>What an import did: the orders it added and updated, those it marked not accepted as SMS cancelled them, and what needs a person.</summary>
public sealed record SmsImport(int Added, int Updated, int Cancelled, IReadOnlyList<string> NeedsAttention)
{
    public static SmsImport None { get; } = new(0, 0, 0, []);

    public bool ChangedAny => Added + Updated + Cancelled > 0;
}

/// <summary>
/// Takes TinapayanSMS's sales orders into the Order Register (2026-12-07), as Sales Orders from the store
/// <see cref="StoreName"/>, matched by their SO number. Asks SMS for what changed since the last import on this PC, a little
/// before it (<see cref="Overlap"/>, as orders saved at once on two PCs can commit out of order), so an order can come
/// twice: one already taken unchanged is left alone. Only the lines Production makes come, those with a TinapayanRMS
/// product, summed by product; an order with none isn't taken. A confirmed order is added as Received, and follows SMS
/// while it's still being checked; one SMS cancels is marked not accepted, with SMS's reason. Once Production has answered
/// one, a later change in SMS isn't applied over its answer: it's named in <see cref="SmsImport.NeedsAttention"/>, for a
/// person to deal with. An order the Order Register refuses is named too, and kept by its number, to be asked for again at
/// each import until it's taken, or SMS cancels or completes it; the import moves on past it. What needs a person is said
/// once for each change of an order in SMS, not at every sync. A class rather than static *Rules, as RmsSync is, since it
/// holds what it reads through.
/// </summary>
public sealed class SmsOrderImport(ISmsOrderSource sms, IProductionOrderRepository orders, IStoreRepository stores, IViewStateStore viewState)
{
    /// <summary>The store the orders come in under, added the first time one comes.</summary>
    public const string StoreName = "TinapayanSMS";

    /// <summary>What a cancelled order's reason starts with.</summary>
    public const string CancelledPrefix = "Cancelled in TinapayanSMS";

    public const int DefaultPageSize = 200;

    public static readonly TimeSpan Overlap = TimeSpan.FromMinutes(5);

    /// <summary>How many orders to ask SMS for at a time; the tests ask for a few.</summary>
    public int PageSize { get; init; } = DefaultPageSize;

    /// <summary>Imports what changed, or nothing when the link to SMS is off (<see cref="SmsSettings.IsOn"/>).</summary>
    public async Task<SmsImport> ImportAsync(CancellationToken cancellationToken)
    {
        if (!SmsSettings.ReadFrom(viewState).IsOn)
        {
            return SmsImport.None;
        }

        var since = SmsSettings.ReadSince(viewState);
        var storeId = await StoreIdAsync(cancellationToken);
        var taken = (await orders.GetSummariesAsync(cancellationToken))
            .Where(o => o.StoreName == StoreName)
            .ToDictionary(o => o.OrderNumber, o => o.Id, StringComparer.OrdinalIgnoreCase);
        var tally = new Tally(viewState.ReadList(SmsSettings.ToldKey) ?? [], viewState.ReadList(SmsSettings.RetryKey) ?? []);
        var reached = since;
        var askFrom = since - Overlap;
        while (true)
        {
            var page = await sms.GetChangedSinceAsync(askFrom, PageSize, cancellationToken);
            foreach (var order in page.Orders)
            {
                await TryTakeAsync(order, storeId, taken, tally, cancellationToken);
            }

            // SMS gives back the time it was asked from when nothing changed, which is before where this import began.
            if (page.NextSince > reached || reached is null)
            {
                reached = page.NextSince;
            }

            if (!page.HasMore || page.NextSince is not { } next)
            {
                break;
            }

            // SMS gives the orders changed after a time, so the next page is asked for from just before this one's last
            // change, or another saved in the same microsecond past the page's end would be missed. Only when a whole page
            // changed at that one time would that ask for the same page again: then from after it.
            askFrom = askFrom is null || next.AddTicks(-1) > askFrom ? next.AddTicks(-1) : next;
        }

        foreach (var number in tally.RefusedBefore.Where(n => !tally.Seen.Contains(n)).ToList())
        {
            if (await sms.GetOrderAsync(number, cancellationToken) is { } order)
            {
                await TryTakeAsync(order, storeId, taken, tally, cancellationToken);
            }
        }

        SmsSettings.WriteSince(viewState, reached);
        viewState.WriteList(SmsSettings.RetryKey, [.. tally.Refused]);
        viewState.WriteList(SmsSettings.ToldKey, [.. tally.StillTold]);
        return new SmsImport(tally.Added, tally.Updated, tally.Cancelled, tally.NeedsAttention);
    }

    /// <summary>Takes <paramref name="order"/>, once for each change of it in this import; a refusal is kept, to be tried again.</summary>
    private async Task TryTakeAsync(SmsOrder order, int storeId, Dictionary<string, int> taken, Tally tally, CancellationToken cancellationToken)
    {
        tally.Seen.Add(order.Number);
        if (!tally.Done.Add(KeyOf(order)))
        {
            return;
        }

        try
        {
            await TakeAsync(order, storeId, taken, tally, cancellationToken);
            tally.Refused.Remove(order.Number);
        }
        catch (BusinessRuleException ex)
        {
            tally.Refused.Add(order.Number);
            tally.Tell(order, $"{order.Number} could not be taken into the Order Register: {ex.Message} It is tried again at each sync.");
        }
    }

    /// <summary>An order as it stood at one change in SMS.</summary>
    private static string KeyOf(SmsOrder order) => order.Number + " " + order.ChangedAt.ToString("O", CultureInfo.InvariantCulture);

    private async Task TakeAsync(SmsOrder order, int storeId, Dictionary<string, int> taken, Tally tally, CancellationToken cancellationToken)
    {
        var existing = taken.TryGetValue(order.Number, out var id) ? await orders.GetAsync(id, cancellationToken) : null;
        if (order.Status == "Cancelled")
        {
            if (existing is null || existing.Status is OrderStatus.NotAccepted or OrderStatus.Replaced)
            {
                return;
            }

            if (!OrderStatusRules.CanEdit(existing.Status))
            {
                tally.Tell(
                    order,
                    $"{order.Number} was cancelled in TinapayanSMS after Production accepted it: remove it from the schedule manually.");
                return;
            }

            existing.Status = OrderStatus.NotAccepted;
            existing.NotAcceptedReason = Clip(
                string.IsNullOrWhiteSpace(order.CancelReason) ? $"{CancelledPrefix}." : $"{CancelledPrefix}: {order.CancelReason.Trim()}",
                ProductionOrder.TextMaxLength);
            await orders.SaveAsync(existing, cancellationToken);
            tally.Cancelled++;
            return;
        }

        if (order.Status != "Confirmed")
        {
            // Completed: made and gone, so nothing's left for Production to do with it.
            return;
        }

        var wanted = OrderOf(order, storeId);
        if (existing is null)
        {
            if (wanted.Lines.Count == 0)
            {
                return;
            }

            taken[order.Number] = await orders.SaveAsync(wanted, cancellationToken);
            tally.Added++;
            return;
        }

        if (SameAs(existing, wanted))
        {
            return;
        }

        if (!OrderStatusRules.CanEdit(existing.Status))
        {
            tally.Tell(order, string.Create(
                CultureInfo.CurrentCulture,
                $"{order.Number} changed in TinapayanSMS after Production answered it ({OrderStatusRules.Describe(existing.Status)}): compare the two and change it here manually."));
            return;
        }

        existing.CustomerName = wanted.CustomerName;
        existing.NeededOn = wanted.NeededOn;
        existing.NeededAt = wanted.NeededAt;
        existing.Fulfillment = wanted.Fulfillment;
        existing.Notes = wanted.Notes;
        existing.Lines = wanted.Lines;
        await orders.SaveAsync(existing, cancellationToken);
        tally.Updated++;
    }

    /// <summary>The order as the register would hold it, new and Received.</summary>
    public static ProductionOrder OrderOf(SmsOrder order, int storeId) => new()
    {
        Kind = OrderKind.SalesOrder,
        StoreId = storeId,
        OrderNumber = order.Number,
        CustomerName = Clip(order.CustomerName, ProductionOrder.NameMaxLength),
        ReceivedAt = order.ConfirmedAt ?? order.ChangedAt,
        NeededOn = order.NeededOn,
        NeededAt = order.NeededAt,
        Fulfillment = Enum.TryParse<Fulfillment>(order.Fulfillment, out var fulfillment) ? fulfillment : Fulfillment.Pickup,
        Status = OrderStatus.Received,
        Notes = NotesOf(order),
        Lines =
        [
            .. order.Lines
                .Where(l => l.RmsProductId is not null)
                .GroupBy(l => l.RmsProductId!.Value)
                .Select((g, i) => new ProductionOrderLine
                {
                    SortOrder = i, ProductId = g.Key, ProductName = Clip(g.First().ProductName, Pack.NameMaxLength), Quantity = g.Sum(l => l.Quantity),
                }),
        ],
    };

    private static string? NotesOf(SmsOrder order)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(order.CustomerReference))
        {
            parts.Add($"Customer's ref. {order.CustomerReference.Trim()}.");
        }

        if (!string.IsNullOrWhiteSpace(order.Notes))
        {
            parts.Add(order.Notes.Trim());
        }

        var purchased = order.Lines.Where(l => l.RmsProductId is null).Select(l => l.ProductName).ToList();
        if (purchased.Count > 0)
        {
            parts.Add($"Not made in-house: {string.Join(", ", purchased)}.");
        }

        return parts.Count == 0 ? null : Clip(string.Join(" ", parts), ProductionOrder.TextMaxLength);
    }

    private static bool SameAs(ProductionOrder held, ProductionOrder wanted) =>
        held.CustomerName == wanted.CustomerName
        && held.NeededOn == wanted.NeededOn
        && held.NeededAt == wanted.NeededAt
        && held.Fulfillment == wanted.Fulfillment
        && held.Notes == wanted.Notes
        && held.Lines.OrderBy(l => l.SortOrder).Select(l => (l.ProductId, l.Quantity))
            .SequenceEqual(wanted.Lines.Select(l => (l.ProductId, l.Quantity)));

    private async Task<int> StoreIdAsync(CancellationToken cancellationToken) =>
        (await stores.GetAllAsync(cancellationToken)).FirstOrDefault(s => s.Name == StoreName) is { } store
            ? store.Id
            : await stores.SaveAsync(new Store { Name = StoreName }, cancellationToken);

    private static string Clip(string text, int max) => text.Length <= max ? text : text[..max];

    /// <param name="told">What the imports before said needs a person, by <see cref="KeyOf"/>.</param>
    /// <param name="refusedBefore">The numbers of the orders the Order Register refused before.</param>
    private sealed class Tally(IEnumerable<string> told, IEnumerable<string> refusedBefore)
    {
        private readonly HashSet<string> _told = [.. told];

        public int Added { get; set; }

        public int Updated { get; set; }

        public int Cancelled { get; set; }

        public List<string> NeedsAttention { get; } = [];

        public HashSet<string> RefusedBefore { get; } = new(refusedBefore, StringComparer.OrdinalIgnoreCase);

        /// <summary>The orders refused this time, to be asked for again at the next import.</summary>
        public HashSet<string> Refused { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The numbers of the orders SMS gave this time.</summary>
        public HashSet<string> Seen { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>The changes of orders taken this time, by <see cref="KeyOf"/>, as one can come on two pages.</summary>
        public HashSet<string> Done { get; } = [];

        /// <summary>
        /// What was told this time or before and could come again, kept for the next import: one that no longer comes,
        /// asked for from past it, is let go.
        /// </summary>
        public HashSet<string> StillTold { get; } = [];

        /// <summary>Names <paramref name="order"/> as needing a person, unless that change of it has been named already.</summary>
        public void Tell(SmsOrder order, string text)
        {
            var key = KeyOf(order);
            if (StillTold.Add(key) && !_told.Contains(key))
            {
                NeedsAttention.Add(text);
            }
        }
    }
}
