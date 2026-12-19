using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Purchasing;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>What of the order can go back, as a Return row picks it: "1 · Bread Flour · Warehouse (75 kg)".</summary>
public sealed record ReturnStockChoice(ReturnableStock Stock, string Text);

/// <summary>
/// What went back to the supplier from a purchase order, on its Return tab (docs/adr/0045), as its Receive tab holds what
/// came: one table of rows, each one of the order's received lines, from a place its item is at, how much went back,
/// the day and why (the row above's to start with). Save settles stock with it: a row added takes the goods out of stock, one
/// taken off or lowered puts them back. There is no Return button and no return form: the order's own number carries every
/// movement. Auto Fill adds a row for each received line with all of it that can go back. The rows are in the form's undo with the rest
/// of it, and need Receiving's Edit right.
/// </summary>
public sealed partial class PurchaseOrderForm
{
    private IReadOnlyList<ReturnableStock> _returnable = [];

    private IReadOnlyList<ReturnStockChoice> _returnChoices = [];

    // The tabs as last read, to tell what's been typed on each since.
    private PurchaseOrderStock? _savedStock;

    // Whether an administrator may delete it (docs/adr/0045): nothing came in on it.
    private bool NothingHasCome =>
        AreDetailsReady && _saved is { } saved && saved.Lines.All(l => l.ReceivedStandardQuantity == 0m)
        && (!PurchaseOrderRules.HasBeenPlaced(saved.Status) || _savedStock is { Received.Count: 0 });

    /// <summary>Whether the signed-in user is an administrator, who sees Delete at every step (docs/adr/0027).</summary>
    public bool IsAdministrator => _user.IsAdministrator;

    /// <summary>What a Delete sends: the order as this form opened it, so one saved since is refused.</summary>
    internal PurchaseOrderStep DeleteStep => new(EditingId, SavedVersionToSend);

    public ScreenCommand ReturnAutoFillCommand { get; private set; } = null!;

    public ScreenCommand RemoveReturnLineCommand { get; private set; } = null!;

    /// <summary>What the order says went back, each row naming the received line it sends back of.</summary>
    public ObservableCollection<PurchaseOrderReturnRow> ReturnLines { get; } = [];

    /// <summary>
    /// The Return tab's add rows and Insert Line's: empty, as the table's ten empty rows are drawn, each taking the day and the
    /// reason of the row above it, or today, as it's first typed into (StartReturnRow), as the Receive tab's do.
    /// </summary>
    public Func<PurchaseOrderReturnRow> NewReturnLine => () => WatchedReturn(new PurchaseOrderReturnRow(), started: false);

    private PurchaseOrderReturnRow? _selectedReturnLine;

    public PurchaseOrderReturnRow? SelectedReturnLine { get => _selectedReturnLine; set => RaiseAndSetIfChanged(ref _selectedReturnLine, value); }

    /// <summary>The Return tab shows with the Receive tab: from the day the order's placed.</summary>
    public bool ShowsReturnTab => ShowsReceiveTab;

    /// <summary>Goods can go back on it now: something has come against it, for someone with Receiving's Edit right.</summary>
    public bool CanReturn => AreDetailsReady && EditingId != 0 && PurchaseOrderReturningRules.CanReturn(Status) && _user.CanEdit(AccessArea.Receiving);

    // Whether a row is typed enough for the server to keep it: a received line of the order, a place its item is at, and how much.
    private bool IsReady(PurchaseOrderReturnRow row) => ReturnStockOf(row) is not null && row.Quantity is > 0m;

    /// <summary>What of the order a Return row can send back: each received line at each place its item is at.</summary>
    public IReadOnlyList<ReturnStockChoice> ReturnStockChoices => _returnChoices;

    public ReturnStockChoice? ReturnStockOf(PurchaseOrderReturnRow row) =>
        _returnChoices.FirstOrDefault(c => c.Stock.ReceivedLineId == row.ReceivedLineId && c.Stock.LocationId == row.LocationId && c.Stock.Sublocation == row.Sublocation);

    /// <summary>A row going back's unit: its item's standard unit, which returns count in.</summary>
    public string ReturnUnitOf(PurchaseOrderReturnRow row) =>
        _returnable.FirstOrDefault(l => l.ReceivedLineId == row.ReceivedLineId) is { } stock ? StandardUnitOf(stock.ItemId) : string.Empty;

    /// <summary>A returned row's item, how much went back, and where it went from, as its slip shows them.</summary>
    public (string Item, string Quantity, string Place) ReturnedTextOf(PurchaseOrderReturnRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var stock = _returnable.FirstOrDefault(l => l.ReceivedLineId == row.ReceivedLineId);
        return (
            stock is null ? "?" : Choices.Items.FirstOrDefault(i => i.Id == stock.ItemId)?.Name ?? "?",
            $"{(row.Quantity ?? 0m).ToString("#,0.####", CultureInfo.CurrentCulture)} {ReturnUnitOf(row)}",
            PlaceText(row.LocationId, row.Sublocation));
    }

    /// <summary>The days goods went back from the order, newest first: Print gives a slip for each (docs/adr/0045).</summary>
    public IReadOnlyList<DateOnly> ReturnedDays =>
        ReturnChanged ? [] : [.. (_savedStock?.Returned ?? []).Select(l => l.ReturnedOn).Distinct().OrderDescending()];

    // What of an order line went back, in its own unit: "1 back".
    private string BackTextOf(PurchaseOrderLineRow row, decimal factor) =>
        (_savedStock?.Returned ?? []).Where(l => LineOfReceived(l.ReceivedLineId) == row.LineId).Sum(l => l.Quantity) is > 0m and var back
            ? $", {(back / factor).ToString("#,0.####", CultureInfo.CurrentCulture)} back"
            : string.Empty;

    // The order line a received line brought in, as last saved.
    private int LineOfReceived(int receivedLineId) =>
        (_savedStock?.Received ?? []).FirstOrDefault(r => r.Id == receivedLineId)?.PurchaseOrderLineId ?? 0;

    private string ReturnableText(ReturnableStock stock) =>
        $"{stock.At} · {Choices.Items.FirstOrDefault(i => i.Id == stock.ItemId)?.Name ?? "?"} · {PlaceText(stock.LocationId, stock.Sublocation)} "
        + $"({stock.OnHand.ToString("#,0.####", CultureInfo.CurrentCulture)} {StandardUnitOf(stock.ItemId)})";

    private string StandardUnitOf(int itemId) => Choices.Items.FirstOrDefault(i => i.Id == itemId) is { } item ? UnitText(item.StandardUnitId) : string.Empty;

    private string PlaceText(int locationId, string sublocation)
    {
        var place = Choices.Locations.FirstOrDefault(l => l.Id == locationId)?.Name ?? "?";
        return sublocation.Length == 0 ? place : $"{place} · {sublocation}";
    }

    private void InitReturn()
    {
        WatchForSave(ReturnLines);
        ReturnAutoFillCommand = ScreenCommand.Of(() => AsUndoStep(ReturnAutoFill), () => CanReturn);
        RemoveReturnLineCommand = ScreenCommand.Of(() => ReturnLines.Remove(SelectedReturnLine!), () => SelectedReturnLine is not null && CanReturn);
    }

    // A row on the day and for the reason of the row above (inFlow's), or today.
    private PurchaseOrderReturnRow NewReturnRow() =>
        ReturnLines.LastOrDefault(l => !l.IsBlank) is { } above
            ? new() { ReturnedOn = above.ReturnedOn, Reason = above.Reason }
            : new() { ReturnedOn = _view.Today };

    // A row for each received line that can still go back from a place, with all of it that can, less what the tab's rows
    // already send back of its item there, and never more of a received line than came in on it (inFlow's Auto Fill
    // returns the order). Each received line takes first from the place it came into, then from wherever else its item is.
    private void ReturnAutoFill()
    {
        var cameInto = (_savedStock?.Received ?? []).ToDictionary(r => r.Id, r => (r.LocationId, Sublocation: r.Sublocation ?? string.Empty));
        bool CameInto(ReturnableStock stock) => cameInto.TryGetValue(stock.ReceivedLineId, out var place)
            && place.LocationId == stock.LocationId && string.Equals(place.Sublocation, stock.Sublocation, StringComparison.OrdinalIgnoreCase);

        var leftOfLine = new Dictionary<int, decimal>();
        foreach (var stock in _returnable.OrderBy(s => s.At).ThenBy(s => !CameInto(s)))
        {
            var left = leftOfLine.TryGetValue(stock.ReceivedLineId, out var was)
                ? was
                : stock.Came - ReturnLines.Where(r => r.ReceivedLineId == stock.ReceivedLineId).Sum(r => r.Quantity ?? 0m);
            // What's sent back from the place counts the rows added here already: an item at a place is one stock.
            var here = stock.OnHand - SentBackFrom(stock);
            var take = decimal.Min(here, left);
            if (take > 0m)
            {
                var row = NewReturnRow();
                (row.ReceivedLineId, row.LocationId, row.Sublocation, row.Quantity) = (stock.ReceivedLineId, stock.LocationId, stock.Sublocation, take);
                ReturnLines.Add(WatchedReturn(row));
                left -= take;
            }

            leftOfLine[stock.ReceivedLineId] = left;
        }
    }

    // The places the Return tab sends back more of an item from than is there, where the shop allows negative stock: the
    // warning that goes before the question (StockRules.BelowZeroWarning), empty where nothing does or the shop doesn't
    // allow it, as the server then refuses the save anyway (docs/adr/0022). An item at a place is one stock, whichever
    // Receive row a row hangs off, so it's warned of once.
    private string BelowZeroWarning()
    {
        if (!Choices.AllowsNegativeStock)
        {
            return string.Empty;
        }

        var below = _returnable
            .GroupBy(l => (l.ItemId, l.LocationId, Sublocation: l.Sublocation.ToUpperInvariant()))
            .Select(g => g.First())
            .Select(stock => (Stock: stock, Taking: SentBackFrom(stock)))
            .Where(p => p.Taking > p.Stock.OnHand)
            .Select(p => StockRules.BelowZeroLine(
                Choices.Items.FirstOrDefault(i => i.Id == p.Stock.ItemId)?.Name ?? "?",
                PlaceText(p.Stock.LocationId, p.Stock.Sublocation),
                p.Stock.OnHand,
                p.Taking,
                StandardUnitOf(p.Stock.ItemId)))
            .ToList();
        return StockRules.BelowZeroWarning(below);
    }

    // What the tab's rows ask of an item at a place over what's saved of them, whichever Receive row each hangs off: two
    // deliveries of one item are one and the same stock there, so a row of either takes from what both can send back. A
    // row saved is already out of the stock on hand, so only what it asks for over that counts again.
    private decimal SentBackFrom(ReturnableStock stock) => ReturnLines
        .Where(r => ItemOfReceived(r.ReceivedLineId) == stock.ItemId && r.LocationId == stock.LocationId
            && string.Equals(r.Sublocation, stock.Sublocation, StringComparison.OrdinalIgnoreCase))
        .Sum(r => (r.Quantity ?? 0m) - SavedQuantityOf(r));

    // How much of a row is in stock's hands already: 0 for a row typed since, and for one saved whose place has changed,
    // whose goods go back where they are now, and come back where they were.
    private decimal SavedQuantityOf(PurchaseOrderReturnRow row) =>
        (_savedStock?.Returned ?? []).FirstOrDefault(r => r.Id == row.Id && r.LocationId == row.LocationId
            && string.Equals(r.Sublocation ?? string.Empty, row.Sublocation, StringComparison.OrdinalIgnoreCase))?.Quantity ?? 0m;

    private int ItemOfReceived(int? receivedLineId) =>
        _returnable.FirstOrDefault(r => r.ReceivedLineId == receivedLineId)?.ItemId ?? 0;

    private PurchaseOrderReturnRow WatchedReturn(PurchaseOrderReturnRow row, bool started = true)
    {
        row.PropertyChanged += (_, e) =>
        {
            if (!started && !IsBusyApplying)
            {
                started = true;
                StartReturnRow(row, e.PropertyName);
            }

            OnReturnLineChanged(row, e);
        };
        return row;
    }

    // A row first typed into takes the day and the reason of the row above it (or today, and none), but for what was typed.
    private void StartReturnRow(PurchaseOrderReturnRow row, string? typed)
    {
        var at = ReturnLines.IndexOf(row);
        var above = (at < 0 ? ReturnLines : ReturnLines.Take(at)).LastOrDefault(l => l != row && !l.IsBlank);
        if (typed != nameof(PurchaseOrderReturnRow.ReturnedOn) && row.ReturnedOn is null)
        {
            row.ReturnedOn = above?.ReturnedOn ?? _view.Today;
        }

        if (typed != nameof(PurchaseOrderReturnRow.Reason) && row.Reason.Length == 0 && above is not null)
        {
            row.Reason = above.Reason;
        }
    }

    // A received line picked, or another place of its item, with no amount typed or more than can go back from there, starts with all
    // that can.
    private void OnReturnLineChanged(PurchaseOrderReturnRow row, PropertyChangedEventArgs e)
    {
        if (!IsBusyApplying
            && e.PropertyName is nameof(PurchaseOrderReturnRow.ReceivedLineId) or nameof(PurchaseOrderReturnRow.LocationId) or nameof(PurchaseOrderReturnRow.Sublocation)
            && ReturnStockOf(row) is { } picked
            && decimal.Min(picked.Stock.OnHand, picked.Stock.Came) is var most
            && (row.Quantity is null || row.Quantity > most))
        {
            row.Quantity = most;
        }

        History.RefreshDirty();
    }

    private PurchaseOrderReturnSnapshot? CaptureReturn() => ShowsReturnTab ? new([.. ReturnLines.Select(l => l.ToSnapshot())]) : null;

    // What went back from the order, as last saved.
    private PurchaseOrderReturnSnapshot? ReturnSnapshotOf(PurchaseOrderStock? stock) =>
        stock is { } settled
            ? new([.. settled.Returned.Select(l => new PurchaseOrderReturnLineSnapshot(
                l.Id, l.ReceivedLineId, l.LocationId, l.Sublocation ?? string.Empty, l.Quantity, l.ReturnedOn, l.Reason ?? string.Empty))])
            : ShowsReturnTab ? new([]) : null;

    private void TakeStock(PurchaseOrderStock? stock)
    {
        _savedStock = stock;
        _returnable = stock?.Returnable ?? [];
        TakeReturnChoices();
    }

    // The choices' texts name items and places: made again as the choices load.
    private void TakeReturnChoices()
    {
        _returnChoices = [.. _returnable.Select(l => new ReturnStockChoice(l, ReturnableText(l)))];
        RaisePropertyChanged(nameof(ReturnStockChoices));
    }

    // What was typed on the tabs, put back once the order's own save has read it again, still to save.
    private void KeepTyped(PurchaseOrderReceiveSnapshot? receive, PurchaseOrderReturnSnapshot? back)
    {
        if (receive is not null && CanReceive)
        {
            ApplyRestore(() => ShowReceive(receive));
        }

        if (back is not null && CanReturn)
        {
            ApplyRestore(() => ShowReturn(back));
        }

        History.RefreshDirty();
    }

    // Whether a tab's lines have been typed on since they were last read or saved.
    private bool ReceiveChanged => _saved is { } saved && ReceiveSnapshotOf(saved, _savedStock) is { } was && CaptureReceive() is { } now && !now.SavesSameAs(was);

    private bool ReturnChanged => ReturnSnapshotOf(_savedStock) is { } was && CaptureReturn() is { } now && !now.SavesSameAs(was);

    private void ShowReturn(PurchaseOrderReturnSnapshot? s)
    {
        ReturnLines.Clear();
        foreach (var line in s?.Lines ?? [])
        {
            ReturnLines.Add(WatchedReturn(new PurchaseOrderReturnRow
            {
                Id = line.Id,
                ReceivedLineId = line.ReceivedLineId,
                LocationId = line.LocationId,
                Sublocation = line.Sublocation,
                Quantity = line.Quantity,
                ReturnedOn = line.ReturnedOn,
                Reason = line.Reason,
            }));
        }

        SelectedReturnLine = null;
    }

    // The tab's rows as Save sends them.
    private IReadOnlyList<ReturnedLineDetail> ReturnedPart() =>
        [.. ToSave(ReturnLines, static l => l.IsBlank).Select(l => new ReturnedLineDetail(
            l.Id, l.ReceivedLineId ?? 0, l.LocationId, l.Sublocation, l.Quantity ?? 0m, l.ReturnedOn ?? _view.Today, Kept(l.Reason)))];

    // The tabs as typed, each sent only while it can be changed.
    private PurchaseOrderStockRequest StockRequest(bool completes = false) => new(
        EditingId, CanReceive ? ReceivedPart() : null, SavedVersionToSend, CanReturn ? ReturnedPart() : null, completes);

    // Save settles the tabs with stock (docs/adr/0045), warning first of what comes to more than was ordered.
    private async Task SaveStockAsync(bool completes = false)
    {
        var over = CanReceive && !completes ? OverText(TypedOf(ToSave(ReceiveLines, static l => l.IsBlank))) ?? string.Empty : string.Empty;
        var below = CanReturn ? BelowZeroWarning() : string.Empty;
        if (over.Length > 0 || below.Length > 0)
        {
            await RunWithConfirmationAsync($"{below}{over}Save it into stock?", () => SendStockAsync(completes));
            return;
        }

        await RunSafelyAsync(() => SendStockAsync(completes));
    }

    private async Task SendStockAsync(bool completes)
    {
        await _stock.SaveAsync(StockRequest(completes), CancellationToken.None);
        await ShowSavedAsync(EditingId);
        SuccessMessage = $"What came in on {Number} and what went back are saved.";
    }
}
