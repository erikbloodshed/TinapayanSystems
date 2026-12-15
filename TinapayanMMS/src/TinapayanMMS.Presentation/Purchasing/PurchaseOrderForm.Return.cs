using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>A lot of the order that can go back, as a Return line picks it: "RR-2026-0001 · Bread Flour · MILL-881 · Warehouse (75 kg)".</summary>
public sealed record ReturnLotChoice(ReturnableLot Lot, string Text);

/// <summary>
/// Returning on a purchase order (docs/adr/0027), once something has come against it: an order line's Return puts a line
/// to send back under it, a lot one of the order's receipts brought in for that line, at a place it's at, all of it that
/// can go. Save keeps them as the order's draft with the lines to receive (IPurchaseOrderStockEditor), Post Return posts
/// them as one numbered RTV. The Return tab lists what went back, return by return. They're in the form's undo with the
/// rest of it, and need Receiving's Edit right.
/// </summary>
public sealed partial class PurchaseOrderForm
{
    private IReadOnlyList<ReturnedOrderLine> _returned = [];

    private IReadOnlyList<ReturnableLot> _returnable = [];

    private IReadOnlyList<ReturnLotChoice> _returnLotChoices = [];

    // The tabs as last read, to tell what's been typed on each since.
    private PurchaseOrderStock? _savedStock;

    // Whether an administrator may delete it (docs/adr/0027): nothing came against it. Before it's placed nothing can
    // have; once it has been, its receipts are read with it (LoadDetails) and none shows on its Receive tab.
    private bool NothingHasCome =>
        AreDetailsReady && _saved is { } saved && saved.Lines.All(l => l.ReceivedStandardQuantity == 0m)
        && (!PurchaseOrderRules.HasBeenPlaced(saved.Status) || _savedStock is { Received.Count: 0 });

    /// <summary>Whether the signed-in user is an administrator, who sees Delete at every step (docs/adr/0027).</summary>
    public bool IsAdministrator => _user.IsAdministrator;

    /// <summary>What a Delete sends: the order as this form opened it, so one saved since is refused.</summary>
    internal PurchaseOrderStep DeleteStep => new(EditingId, SavedVersionToSend);

    public ScreenCommand ReturnCommand { get; private set; } = null!;

    /// <summary>The lines to send back now, each under the order line that brought its lot in.</summary>
    public ObservableCollection<PurchaseOrderReturnRow> ReturnLines { get; } = [];

    /// <summary>What the order's posted returns took back, oldest first.</summary>
    public IReadOnlyList<ReturnedOrderLine> Returned => _returned;

    private DateOnly _returnedOn;

    /// <summary>The day the goods go back, as the date field binds it.</summary>
    public DateOnly? ReturnedOnValue
    {
        get => _returnedOn;
        set
        {
            if (value is { } day && day != _returnedOn)
            {
                _returnedOn = day;
                RaisePropertyChanged();
            }
        }
    }

    private string _returnReason = string.Empty;

    /// <summary>Why the goods go back, for the supplier: needed to Return.</summary>
    public string ReturnReason { get => _returnReason; set => RaiseAndSetIfChanged(ref _returnReason, value ?? string.Empty); }

    /// <summary>The Return tab shows with the Receive tab: from the day the order's placed.</summary>
    public bool ShowsReturnTab => ShowsReceiveTab;

    /// <summary>Goods can go back on it now: something has come against it, for someone with Receiving's Edit right.</summary>
    public bool CanReturn => AreDetailsReady && EditingId != 0 && PurchaseOrderReturningRules.CanReturn(Status) && _user.CanEdit(AccessArea.Receiving);

    /// <summary>The order's lots a Return line can send back, each at a place it's at.</summary>
    public IReadOnlyList<ReturnLotChoice> ReturnLotChoices => _returnLotChoices;

    /// <summary>The lots an order line brought in that can go back, each at a place it's at; with none, every lot.</summary>
    public IReadOnlyList<ReturnLotChoice> ReturnLotChoicesOf(PurchaseOrderLineRow? line) =>
        line is null ? _returnLotChoices : [.. _returnLotChoices.Where(c => c.Lot.PurchaseOrderLineId == line.LineId)];

    /// <summary>An order line's Return: something it brought in is still at a place it can go back from.</summary>
    public bool CanReturnOn(PurchaseOrderLineRow line) => CanReturn && line.LineId != 0 && NextLotOf(line) is not null;

    /// <summary>
    /// The lines to send back under an order line, in the order they were put there; with none, those whose lot is under
    /// no line (none picked, or one that can no longer go back), to pick again or take away.
    /// </summary>
    public IEnumerable<PurchaseOrderReturnRow> ReturnLinesOf(PurchaseOrderLineRow? line) =>
        ReturnLines.Where(r => OrderLineOf(r) is { } id ? line is not null && id == line.LineId : line is null);

    private int? OrderLineOf(PurchaseOrderReturnRow row) =>
        _returnable.FirstOrDefault(l => l.ReceiptLineId == row.ReceiptLineId)?.PurchaseOrderLineId is { } id && Lines.Any(l => l.LineId == id) ? id : null;

    /// <summary>
    /// Return on an order line, as one undo step: a line to send back under it, the first of its lots with some that can still
    /// go back from its place, less what's already under it to go, all of what's left.
    /// </summary>
    public void ReturnOn(PurchaseOrderLineRow line) => AsUndoStep(() =>
    {
        if (CanReturn && NextLotOf(line) is { } next)
        {
            ReturnLines.Add(WatchedReturn(new PurchaseOrderReturnRow
            {
                ReceiptLineId = next.Lot.ReceiptLineId, LocationId = next.Lot.LocationId, Sublocation = next.Lot.Sublocation, Quantity = next.Left,
            }));
        }
    });

    /// <summary>Takes a line to send back away from under its order line, as one undo step.</summary>
    public void RemoveReturn(PurchaseOrderReturnRow row) => AsUndoStep(() => ReturnLines.Remove(row));

    /// <summary>The lines to send back, as the bar under the order's lines counts them: "1 line to return".</summary>
    public string ToReturnText => ReturnLines.Count(l => !l.IsBlank) is var n and > 0 ? $"{n} {(n == 1 ? "line" : "lines")} to return" : string.Empty;

    // The first of an order line's lots, at a place, with some left to go back after what's already under it to go.
    private (ReturnableLot Lot, decimal Left)? NextLotOf(PurchaseOrderLineRow line) =>
        _returnable.Where(l => l.PurchaseOrderLineId == line.LineId)
            .Select(l => (Lot: l, Left: Math.Min(l.OnHand, l.Left) - ReturnLines
                .Where(r => r.ReceiptLineId == l.ReceiptLineId && r.LocationId == l.LocationId && r.Sublocation == l.Sublocation)
                .Sum(r => r.Quantity ?? 0m)))
            .Where(x => x.Left > 0m)
            .Select(x => ((ReturnableLot, decimal)?)x)
            .FirstOrDefault();

    public ReturnLotChoice? ReturnLotOf(PurchaseOrderReturnRow row) =>
        _returnLotChoices.FirstOrDefault(c => c.Lot.ReceiptLineId == row.ReceiptLineId && c.Lot.LocationId == row.LocationId && c.Lot.Sublocation == row.Sublocation);

    /// <summary>A line going back's unit: its item's standard unit, which returns count in.</summary>
    public string ReturnUnitOf(PurchaseOrderReturnRow row) =>
        _returnable.FirstOrDefault(l => l.ReceiptLineId == row.ReceiptLineId) is { } lot ? StandardUnitOf(lot.ItemId) : string.Empty;

    /// <summary>A returned line's item, how much went back, its lot and where it went from, as the Returned table shows them.</summary>
    public (string Item, string Quantity, string Place) ReturnedTextOf(ReturnedOrderLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return (
            Choices.Items.FirstOrDefault(i => i.Id == line.ItemId)?.Name ?? "?",
            $"{line.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {StandardUnitOf(line.ItemId)}",
            PlaceText(line.LocationId, line.Sublocation));
    }

    // What of an order line went back, in its own unit: "1 back".
    private string BackTextOf(PurchaseOrderLineRow row, decimal factor) =>
        _returned.Where(l => l.PurchaseOrderLineId == row.LineId && !l.IsVoided).Sum(l => l.Quantity) is > 0m and var back
            ? $", {(back / factor).ToString("#,0.####", CultureInfo.CurrentCulture)} back"
            : string.Empty;

    private string ReturnableText(ReturnableLot lot) =>
        $"{lot.ReceiptNumber} · {Choices.Items.FirstOrDefault(i => i.Id == lot.ItemId)?.Name ?? "?"} · {lot.LotNumber} · {PlaceText(lot.LocationId, lot.Sublocation)} "
        + $"({Math.Min(lot.OnHand, lot.Left).ToString("#,0.####", CultureInfo.CurrentCulture)} {StandardUnitOf(lot.ItemId)})";

    private string StandardUnitOf(int itemId) => Choices.Items.FirstOrDefault(i => i.Id == itemId) is { } item ? UnitText(item.StandardUnitId) : string.Empty;

    private string PlaceText(int locationId, string sublocation)
    {
        var place = Choices.Locations.FirstOrDefault(l => l.Id == locationId)?.Name ?? "?";
        return sublocation.Length == 0 ? place : $"{place} · {sublocation}";
    }

    private void InitReturn()
    {
        WatchForSave(ReturnLines);
        ReturnCommand = new ScreenCommand(
            () => RunWithConfirmationAsync("Send these back to the supplier? A return (RTV) is posted for them and takes them out of stock, and never changes after.", ReturnAsync),
            () => CanReturn && !OrderChanged && ReturnLines.Any(l => !l.IsBlank));
    }

    private PurchaseOrderReturnRow WatchedReturn(PurchaseOrderReturnRow row)
    {
        row.PropertyChanged += (_, e) => OnReturnLineChanged(row, e);
        return row;
    }

    // A lot picked, or another place of it, with no amount typed or more than can go back from there, starts with all
    // that can.
    private void OnReturnLineChanged(PurchaseOrderReturnRow row, PropertyChangedEventArgs e)
    {
        if (!IsBusyApplying
            && e.PropertyName is nameof(PurchaseOrderReturnRow.ReceiptLineId) or nameof(PurchaseOrderReturnRow.LocationId) or nameof(PurchaseOrderReturnRow.Sublocation)
            && ReturnLotOf(row) is { } picked
            && Math.Min(picked.Lot.OnHand, picked.Lot.Left) is var most
            && (row.Quantity is null || row.Quantity > most))
        {
            row.Quantity = most;
        }

        History.RefreshDirty();
    }

    private PurchaseOrderReturnSnapshot? CaptureReturn() =>
        ShowsReturnTab ? new(_returnedOn, ReturnReason, [.. ReturnLines.Where(l => !l.IsBlank).Select(l => l.ToSnapshot())]) : null;

    private PurchaseOrderReturnSnapshot? ReturnSnapshotOf(PurchaseOrderStock? stock) =>
        stock?.ReturnDraft is { } draft
            ? new(draft.ReturnedOn, draft.Reason ?? string.Empty, [.. draft.Lines.Select(l => new PurchaseOrderReturnLineSnapshot(l.ReceiptLineId, l.LocationId, l.Sublocation, l.Quantity))])
            : ShowsReturnTab ? new(_view.Today, string.Empty, []) : null;

    private void TakeStock(PurchaseOrderStock? stock)
    {
        _savedStock = stock;
        _received = stock?.Received ?? [];
        _returned = stock?.Returned ?? [];
        _returnable = stock?.Returnable ?? [];
        TakeReturnChoices();
    }

    // The lots' texts name items and places: made again as the choices load.
    private void TakeReturnChoices()
    {
        _returnLotChoices = [.. _returnable.Select(l => new ReturnLotChoice(l, ReturnableText(l)))];
        RaisePropertyChanged(nameof(ReturnLotChoices));
    }

    // What was typed on the other tab, put back once the order's read again after a Receive or Return, still to save.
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
    private bool ReceiveChanged => _saved is { } saved && ReceiveSnapshotOf(saved, _savedStock) is { } was && CaptureReceive() is { } now && !now.ShowsSameAs(was);

    private bool ReturnChanged => ReturnSnapshotOf(_savedStock) is { } was && CaptureReturn() is { } now && !now.ShowsSameAs(was);

    private void ShowReturn(PurchaseOrderReturnSnapshot? s)
    {
        _returnedOn = s?.ReturnedOn ?? _view.Today;
        RaisePropertyChanged(nameof(ReturnedOnValue));
        ReturnReason = s?.Reason ?? string.Empty;
        ReturnLines.Clear();
        foreach (var line in s?.Lines ?? [])
        {
            ReturnLines.Add(WatchedReturn(new PurchaseOrderReturnRow
            {
                ReceiptLineId = line.ReceiptLineId, LocationId = line.LocationId, Sublocation = line.Sublocation, Quantity = line.Quantity,
            }));
        }

    }

    private SupplierReturnDetail ReturnPart() => new(
        0, null, ReceiptStatus.Draft, _returnedOn, _saved?.SupplierId ?? 0, Kept(ReturnReason), null, null, null,
        [.. ReturnLines.Where(l => !l.IsBlank).Select(l => new SupplierReturnLineDetail(
            _returnable.FirstOrDefault(r => r.ReceiptLineId == l.ReceiptLineId)?.ItemId ?? 0, 0, l.LocationId, l.Sublocation, l.Quantity ?? 0m, l.ReceiptLineId))],
        EditingId);

    // The tabs' drafts as typed, each sent only while it can be edited. Receive and Return send their own tab's alone, so a
    // line half typed on the other doesn't stop them; what's typed there stays on the form (KeepTyped).
    private PurchaseOrderStockRequest StockRequest(bool receiving = true, bool returning = true) => new(
        EditingId, CanReceive && receiving ? ReceiptPart() : null, SavedVersionToSend, CanReturn && returning ? ReturnPart() : null);

    private async Task SaveStockAsync()
    {
        await _stock.SaveAsync(StockRequest(), CancellationToken.None);
        await ShowSavedAsync(EditingId);
        SuccessMessage = "The lines to receive and return are saved.";
    }

    private async Task ReturnAsync()
    {
        var typed = ReceiveChanged ? CaptureReceive() : null;
        var number = await _stock.ReturnAsync(StockRequest(receiving: false), CancellationToken.None);
        await ShowSavedAsync(EditingId);
        KeepTyped(typed, null);
        SuccessMessage = $"{number} is posted: the goods are out of stock, back to the supplier.";
    }
}
