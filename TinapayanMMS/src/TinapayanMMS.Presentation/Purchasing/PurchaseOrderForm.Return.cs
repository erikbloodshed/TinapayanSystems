using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>A lot of the order that can go back, as a Return row picks it: "RR-2026-0001 · Bread Flour · MILL-881 · Warehouse (75 kg)".</summary>
public sealed record ReturnLotChoice(ReturnableLot Lot, string Text);

/// <summary>A returned line as the Return tab shows it above the rows waiting, in their columns.</summary>
public sealed record ReturnedRowText(string Lot, string Quantity, string Unit);

/// <summary>
/// Returning on a purchase order's Return tab (docs/adr/0027), once something has come against it, as its Receive tab
/// receives: each row a lot one of the order's receipts brought in, at a place it's at, how much goes back, the day and
/// why (the row above's to start with). A row's Return posts that row alone, at once, as a numbered RTV, and takes it out
/// of stock; it moves up among the rows returned, with its check mark. Auto Fill adds a row for each lot with all of it
/// that can go back. Save keeps the rows waiting as the order's draft with the Receive tab's (IPurchaseOrderStockEditor).
/// They're in the form's undo with the rest of it, and need Receiving's Edit right.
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

    public ScreenCommand ReturnAutoFillCommand { get; private set; } = null!;

    public ScreenCommand RemoveReturnLineCommand { get; private set; } = null!;

    /// <summary>The rows waiting to go back, each a lot one of the order's receipts brought in.</summary>
    public ObservableCollection<PurchaseOrderReturnRow> ReturnLines { get; } = [];

    /// <summary>
    /// The Return tab's add rows and Insert Line's: empty, as the table's ten empty rows are drawn, each taking the day and the
    /// reason of the row above it, or today, as it's first typed into (StartReturnRow), as the Receive tab's do.
    /// </summary>
    public Func<PurchaseOrderReturnRow> NewReturnLine => () => WatchedReturn(new PurchaseOrderReturnRow(), started: false);

    private PurchaseOrderReturnRow? _selectedReturnLine;

    public PurchaseOrderReturnRow? SelectedReturnLine { get => _selectedReturnLine; set => RaiseAndSetIfChanged(ref _selectedReturnLine, value); }

    /// <summary>What the order's posted returns took back, oldest first.</summary>
    public IReadOnlyList<ReturnedOrderLine> Returned => _returned;

    /// <summary>The Return tab shows with the Receive tab: from the day the order's placed.</summary>
    public bool ShowsReturnTab => ShowsReceiveTab;

    /// <summary>Goods can go back on it now: something has come against it, for someone with Receiving's Edit right.</summary>
    public bool CanReturn => AreDetailsReady && EditingId != 0 && PurchaseOrderReturningRules.CanReturn(Status) && _user.CanEdit(AccessArea.Receiving);

    /// <summary>A row's Return: goods can go back on the order now, its own changes are saved, and the row is typed in full.</summary>
    public bool CanPostReturn(PurchaseOrderReturnRow row) => CanReturn && !OrderChanged && ReturnLines.Contains(row) && IsReady(row);

    // Whether a row is typed enough for the server to keep it: a lot of the order at a place it's at, and how much.
    private bool IsReady(PurchaseOrderReturnRow row) => ReturnLotOf(row) is not null && row.Quantity is > 0m;

    /// <summary>The order's lots a Return row can send back, each at a place it's at.</summary>
    public IReadOnlyList<ReturnLotChoice> ReturnLotChoices => _returnLotChoices;

    public ReturnLotChoice? ReturnLotOf(PurchaseOrderReturnRow row) =>
        _returnLotChoices.FirstOrDefault(c => c.Lot.ReceiptLineId == row.ReceiptLineId && c.Lot.LocationId == row.LocationId && c.Lot.Sublocation == row.Sublocation);

    /// <summary>A row going back's unit: its item's standard unit, which returns count in.</summary>
    public string ReturnUnitOf(PurchaseOrderReturnRow row) =>
        _returnable.FirstOrDefault(l => l.ReceiptLineId == row.ReceiptLineId) is { } lot ? StandardUnitOf(lot.ItemId) : string.Empty;

    /// <summary>A returned line's item, how much went back, its lot and where it went from, as its slip shows them.</summary>
    public (string Item, string Quantity, string Place) ReturnedTextOf(ReturnedOrderLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return (
            Choices.Items.FirstOrDefault(i => i.Id == line.ItemId)?.Name ?? "?",
            $"{line.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {StandardUnitOf(line.ItemId)}",
            PlaceText(line.LocationId, line.Sublocation));
    }

    /// <summary>A returned line in the Return tab's columns: the lot as a row picks it, how much, and its unit.</summary>
    public ReturnedRowText ReturnedRowOf(ReturnedOrderLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var receipt = _received.FirstOrDefault(r => r.ReceiptLineId == line.ReceiptLineId)?.Number;
        return new(
            string.Join(" · ", new[] { receipt, Choices.Items.FirstOrDefault(i => i.Id == line.ItemId)?.Name ?? "?", line.LotNumber, PlaceText(line.LocationId, line.Sublocation) }
                .Where(part => !string.IsNullOrEmpty(part))),
            line.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture),
            StandardUnitOf(line.ItemId));
    }

    /// <summary>A row's Return: that row alone posted at once as an RTV, on its day and for its reason, its lot taken out of stock.</summary>
    public async Task ReturnRowAsync(PurchaseOrderReturnRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (CanPostReturn(row))
        {
            await RunSafelyAsync(() => PostReturnRowAsync(row));
        }
    }

    // A row posted alone, on its own day for its own reason: the tab's other rows typed in full go with it and are kept as the
    // order's draft; one not typed in full stays on the form, unsaved, in its place, as what's typed on the Receive tab does.
    private async Task PostReturnRowAsync(PurchaseOrderReturnRow row)
    {
        var typed = ReceiveChanged ? CaptureReceive() : null;
        var rows = ReturnLines.Where(l => !l.IsBlank).ToList();
        var sent = rows.Where(r => r == row || IsReady(r)).ToList();
        var left = sent.Count < rows.Count ? new PurchaseOrderReturnSnapshot([.. rows.Where(r => r != row).Select(r => r.ToSnapshot())]) : null;
        var request = new PurchaseOrderStockRequest(EditingId, null, SavedVersionToSend, ReturnOf(sent), Posting: [sent.IndexOf(row)]);
        var number = await _stock.ReturnAsync(request, CancellationToken.None);
        await ShowSavedAsync(EditingId);
        KeepTyped(typed, left);
        SuccessMessage = $"{number} is posted: the goods are out of stock, back to the supplier.";
    }

    // What of an order line went back, in its own unit: "1 back".
    private string BackTextOf(PurchaseOrderLineRow row, decimal factor) =>
        _returned.Where(l => l.PurchaseOrderLineId == row.LineId && !l.IsVoided).Sum(l => l.Quantity) is > 0m and var back
            ? $", {(back / factor).ToString("#,0.####", CultureInfo.CurrentCulture)} back"
            : string.Empty;

    private string ReturnableText(ReturnableLot lot) =>
        $"{lot.ReceiptNumber} · {Choices.Items.FirstOrDefault(i => i.Id == lot.ItemId)?.Name ?? "?"} · {lot.LotNumber} · {PlaceText(lot.LocationId, lot.Sublocation)} "
        + $"({decimal.Min(lot.OnHand, lot.Left).ToString("#,0.####", CultureInfo.CurrentCulture)} {StandardUnitOf(lot.ItemId)})";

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

    // A row for each lot that can still go back from its place, with all of it that can, less what rows already send back
    // of it there, and never more of a receipt line than is left of it to go back (inFlow's Auto Fill returns the order).
    private void ReturnAutoFill()
    {
        var leftOfLine = new Dictionary<int, decimal>();
        foreach (var lot in _returnable)
        {
            var left = leftOfLine.TryGetValue(lot.ReceiptLineId, out var was)
                ? was
                : lot.Left - ReturnLines.Where(r => r.ReceiptLineId == lot.ReceiptLineId).Sum(r => r.Quantity ?? 0m);
            var here = lot.OnHand - ReturnLines
                .Where(r => r.ReceiptLineId == lot.ReceiptLineId && r.LocationId == lot.LocationId && r.Sublocation == lot.Sublocation)
                .Sum(r => r.Quantity ?? 0m);
            var take = decimal.Min(here, left);
            if (take > 0m)
            {
                var row = NewReturnRow();
                (row.ReceiptLineId, row.LocationId, row.Sublocation, row.Quantity) = (lot.ReceiptLineId, lot.LocationId, lot.Sublocation, take);
                ReturnLines.Add(WatchedReturn(row));
                left -= take;
            }

            leftOfLine[lot.ReceiptLineId] = left;
        }
    }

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

    // A lot picked, or another place of it, with no amount typed or more than can go back from there, starts with all
    // that can.
    private void OnReturnLineChanged(PurchaseOrderReturnRow row, PropertyChangedEventArgs e)
    {
        if (!IsBusyApplying
            && e.PropertyName is nameof(PurchaseOrderReturnRow.ReceiptLineId) or nameof(PurchaseOrderReturnRow.LocationId) or nameof(PurchaseOrderReturnRow.Sublocation)
            && ReturnLotOf(row) is { } picked
            && decimal.Min(picked.Lot.OnHand, picked.Lot.Left) is var most
            && (row.Quantity is null || row.Quantity > most))
        {
            row.Quantity = most;
        }

        History.RefreshDirty();
    }

    private PurchaseOrderReturnSnapshot? CaptureReturn() =>
        ShowsReturnTab ? new([.. ReturnLines.Select(l => l.ToSnapshot())]) : null;

    // The draft as saved, each line on its own day and for its own reason, or its return's when it was saved before rows had
    // their own.
    private PurchaseOrderReturnSnapshot? ReturnSnapshotOf(PurchaseOrderStock? stock) =>
        stock?.ReturnDraft is { } draft
            ? new([.. draft.Lines.Select(l => new PurchaseOrderReturnLineSnapshot(
                l.ReceiptLineId, l.LocationId, l.Sublocation, l.Quantity, l.ReturnedOn ?? draft.ReturnedOn, l.Reason ?? draft.Reason ?? string.Empty))])
            : ShowsReturnTab ? new([]) : null;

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
    private bool ReceiveChanged => _saved is { } saved && ReceiveSnapshotOf(saved, _savedStock) is { } was && CaptureReceive() is { } now && !now.SavesSameAs(was);

    private bool ReturnChanged => ReturnSnapshotOf(_savedStock) is { } was && CaptureReturn() is { } now && !now.SavesSameAs(was);

    private void ShowReturn(PurchaseOrderReturnSnapshot? s)
    {
        ReturnLines.Clear();
        foreach (var line in s?.Lines ?? [])
        {
            ReturnLines.Add(WatchedReturn(new PurchaseOrderReturnRow
            {
                ReceiptLineId = line.ReceiptLineId, LocationId = line.LocationId, Sublocation = line.Sublocation, Quantity = line.Quantity,
                ReturnedOn = line.ReturnedOn, Reason = line.Reason,
            }));
        }

        SelectedReturnLine = null;
    }

    private SupplierReturnDetail ReturnPart() => ReturnOf(ToSave(ReturnLines, static l => l.IsBlank));

    // Rows as a return draft, dated today with no reason of its own: each row goes back on its own day for its own reason, so
    // one with none is asked why rather than given another row's.
    private SupplierReturnDetail ReturnOf(IEnumerable<PurchaseOrderReturnRow> rows) => new(
        0, null, ReceiptStatus.Draft, _view.Today, _saved?.SupplierId ?? 0, null, null, null, null,
        [.. rows.Select(l => new SupplierReturnLineDetail(
            _returnable.FirstOrDefault(r => r.ReceiptLineId == l.ReceiptLineId)?.ItemId ?? 0, 0, l.LocationId, l.Sublocation, l.Quantity ?? 0m, l.ReceiptLineId,
            l.ReturnedOn, Kept(l.Reason)))],
        EditingId);

    // The tabs' drafts as typed, each sent only while it can be edited. Receive and Return send their own tab's alone, so a
    // row half typed on the other doesn't stop them; what's typed there stays on the form (KeepTyped).
    private PurchaseOrderStockRequest StockRequest(bool receiving = true, bool returning = true) => new(
        EditingId, CanReceive && receiving ? ReceiptPart() : null, SavedVersionToSend, CanReturn && returning ? ReturnPart() : null);

    private async Task SaveStockAsync()
    {
        // With no Expiry column, a waiting row of an item that expires with no shelf life can't be kept, nor typed to be.
        if (CanReceive && UndatedText(ToSave(ReceiveLines, static l => l.IsBlank).Where(l => !l.IsRejected)) is { } undated)
        {
            (SuccessMessage, ErrorMessage) = (null, undated);
            return;
        }

        await _stock.SaveAsync(StockRequest(), CancellationToken.None);
        await ShowSavedAsync(EditingId);
        SuccessMessage = "The lines to receive and return are saved.";
    }
}
