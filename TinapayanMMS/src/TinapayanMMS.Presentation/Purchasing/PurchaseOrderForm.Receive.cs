using System.Collections.ObjectModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Receiving;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>
/// Receiving on a purchase order (docs/adr/0027), once it's saved: an order line's Receive or Reject puts a line to receive
/// under it, filled in with what's still to come of it, where it goes and its expiry; Receive All one under each line with
/// some still to come. Save keeps them as the order's draft (IPurchaseOrderStockEditor), Post Receipt posts them all as one
/// numbered RR, the delivery. The Receive tab lists what has come, receipt by receipt. The lines are in the form's undo with
/// the rest of it, and need Receiving's Edit right.
/// </summary>
public sealed partial class PurchaseOrderForm
{
    private IReadOnlyList<ReceivedOrderLine> _received = [];

    public ScreenCommand AutoFillCommand { get; private set; } = null!;

    public ScreenCommand ReceiveCommand { get; private set; } = null!;

    /// <summary>The lines to receive now, each under the order line it brings in.</summary>
    public ObservableCollection<ReceiptLineRow> ReceiveLines { get; } = [];

    /// <summary>What the order's posted receipts brought in, oldest first.</summary>
    public IReadOnlyList<ReceivedOrderLine> Received => _received;

    private DateOnly _receivedOn;

    /// <summary>The day the goods to receive came, as the date field binds it.</summary>
    public DateOnly? ReceivedOnValue
    {
        get => _receivedOn;
        set
        {
            if (value is { } day && day != _receivedOn)
            {
                _receivedOn = day;
                RaisePropertyChanged();
            }
        }
    }

    private string _receiveReference = string.Empty;

    /// <summary>The supplier's delivery receipt or invoice number for the goods to receive.</summary>
    public string ReceiveReference { get => _receiveReference; set => RaiseAndSetIfChanged(ref _receiveReference, value ?? string.Empty); }

    /// <summary>The Receive tab shows what's come and what to receive: the order is saved, and not cancelled.</summary>
    public bool ShowsReceiveTab => ShowsReceived && EditingId != 0 && Number is not null;

    /// <summary>
    /// What the Receive and Return tabs say when they can't show anything yet (every order shows them, as inFlow does): a
    /// new order's wait for it to be saved; a cancelled one takes no goods. Null once it's open.
    /// </summary>
    public string? ReceiveNotYetText => ShowsReceiveTab
        ? null
        : Status == PurchaseOrderStatus.Cancelled ? "A cancelled order takes no goods." : "Goods come in here once the order is saved.";

    /// <summary>Goods can be received on it now: open, for someone with Receiving's Edit right.</summary>
    public bool CanReceive => AreDetailsReady && EditingId != 0 && PurchaseOrderRules.IsOpen(Status) && _user.CanEdit(AccessArea.Receiving);

    /// <summary>An order line's Receive and Reject: it's saved, and goods can come on the order now.</summary>
    public bool CanReceiveOn(PurchaseOrderLineRow line) => CanReceive && line is { LineId: not 0, Item: not null };

    /// <summary>
    /// The lines to receive under an order line, in the order they were put there; with none, those under no line of the
    /// order as it shows (its line taken away, or a draft from before that named none), to see and take away.
    /// </summary>
    public IEnumerable<ReceiptLineRow> ReceiveLinesOf(PurchaseOrderLineRow? line) =>
        line is null
            ? ReceiveLines.Where(r => !Lines.Any(l => l.LineId != 0 && l.LineId == r.OrderLineId))
            : ReceiveLines.Where(r => r.OrderLineId == line.LineId && line.LineId != 0);

    /// <summary>Whether an order line has anything under it to receive or send back.</summary>
    public bool HasStaged(PurchaseOrderLineRow line) => ReceiveLinesOf(line).Any() || ReturnLinesOf(line).Any();

    /// <summary>Whether lines to receive or send back are under no line of the order: they show in a box under the lines.</summary>
    public bool HasStagedOnNoLine => ReceiveLinesOf(null).Any() || ReturnLinesOf(null).Any();

    /// <summary>
    /// Receive on an order line, as one undo step: a line to receive under it, of what's still to come of it less what's
    /// already under it, into the order's place, with its item's suggested expiry. All come, it's left for the quantity.
    /// </summary>
    public void ReceiveOn(PurchaseOrderLineRow line) => AsUndoStep(() => PutUnder(line, rejected: false));

    /// <summary>Reject on an order line: the same, turned away on arrival, its reason to say; it stays to come on the order.</summary>
    public void RejectOn(PurchaseOrderLineRow line) => AsUndoStep(() => PutUnder(line, rejected: true));

    /// <summary>Takes a line to receive away from under its order line, as one undo step.</summary>
    public void RemoveReceive(ReceiptLineRow row) => AsUndoStep(() => ReceiveLines.Remove(row));

    /// <summary>The lines to receive, as the bar under the order's lines counts them: "2 lines to receive".</summary>
    public string ToReceiveText => ReceiveLines.Count(l => !l.IsBlank) is var n and > 0 ? $"{n} {(n == 1 ? "line" : "lines")} to receive" : string.Empty;

    private void PutUnder(PurchaseOrderLineRow line, bool rejected)
    {
        ArgumentNullException.ThrowIfNull(line);
        if (!CanReceiveOn(line))
        {
            return;
        }

        var row = WatchedReceive(new ReceiptLineRow());
        FillReceiveRow(row, line.LineId, LeftOf(line.LineId));
        row.IsRejected = rejected;
        ReceiveLines.Add(row);
    }

    /// <summary>The tab's caption: how much of the order has come, "Receive (40%)".</summary>
    public string ReceiveTabText =>
        _saved is { Lines.Count: > 0 } saved
            ? $"Receive ({PurchaseOrderRules.ReceivedPercent(saved.Lines.Select(l => (l.StandardQuantity, l.ReceivedStandardQuantity))).ToString(CultureInfo.CurrentCulture)}%)"
            : "Receive";

    private int _selectedTab;

    /// <summary>The tab showing: the order's lines (0), what's come (1), what's gone back (2).</summary>
    public int SelectedTab { get => _selectedTab; set => RaiseAndSetIfChanged(ref _selectedTab, value); }

    /// <summary>A line to receive's units: its item's own.</summary>
    public IReadOnlyList<UnitOfMeasureDetail> ReceiveUnitsFor(ReceiptLineRow row) => row.Item is not { } item
        ? []
        : [.. Choices.Units.Where(u => ReceiptLineRow.FactorOf(item, u.Id) is not null)];

    /// <summary>What a line to receive comes to in its item's standard unit: "50 kg".</summary>
    public string ReceiveStandardTextOf(ReceiptLineRow row) =>
        row is { Quantity: { } quantity, Factor: { } factor, Item: { } item }
            ? $"{UnitConversionRules.ToStandard(quantity, factor).ToString("#,0.####", CultureInfo.CurrentCulture)} {UnitText(item.StandardUnitId)}"
            : string.Empty;

    /// <summary>A received line's item, what came in its unit, and where it went, as the Received table shows them.</summary>
    public (string Item, string Quantity, string Place) ReceivedTextOf(ReceivedOrderLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var place = Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId)?.Name ?? "?";
        return (
            Choices.Items.FirstOrDefault(i => i.Id == line.ItemId)?.Name ?? "?",
            $"{line.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {UnitText(line.UnitId)}",
            line.Sublocation.Length == 0 ? place : $"{place} · {line.Sublocation}");
    }

    private string UnitText(int unitId) => Choices.Units.FirstOrDefault(u => u.Id == unitId)?.Abbreviation ?? string.Empty;

    private void InitReceive()
    {
        WatchForSave(ReceiveLines);
        AutoFillCommand = ScreenCommand.Of(() => AsUndoStep(AutoFill), () => CanReceive);
        ReceiveCommand = new ScreenCommand(
            () => RunWithConfirmationAsync($"{OverText()}Receive these into stock? A receiving report is posted for them, and never changes after.", ReceiveAsync),
            () => CanReceive && !OrderChanged && ReceiveLines.Any(l => !l.IsBlank));
    }

    private ReceiptLineRow WatchedReceive(ReceiptLineRow row)
    {
        row.PropertyChanged += (_, _) => History.RefreshDirty();
        return row;
    }

    // Whether everything ordered has come, as last saved: an open order reads All received until it's completed.
    private bool AllIn => _saved?.Lines.All(l => PurchaseOrderRules.Remaining(l.StandardQuantity, l.ReceivedStandardQuantity) == 0m) ?? false;

    // What's still to come of an order line, in its own unit, less what the other lines to receive bring in of it.
    private decimal LeftOf(int lineId) => PurchaseOrderReceivingRules.ToFill(ToCome(), Typed()).FirstOrDefault(f => f.LineId == lineId).Quantity;

    private IEnumerable<OrderLineToCome> ToCome() =>
        (_saved?.Lines ?? []).Select(l => new OrderLineToCome(l.Id, PurchaseOrderRules.Remaining(l.StandardQuantity, l.ReceivedStandardQuantity), l.UomFactor));

    private IEnumerable<(int, decimal)> Typed() =>
        ReceiveLines.Where(r => r.OrderLineId is not null && !r.IsRejected && r.Quantity is not null && r.Factor is not null)
            .Select(r => (r.OrderLineId!.Value, UnitConversionRules.ToStandard(r.Quantity!.Value, r.Factor!.Value)));

    // Receive's warning of what's over what was ordered: "More than was ordered: 1 sk of Flour (line 1). ".
    private string OverText()
    {
        var over = PurchaseOrderReceivingRules.Over(ToCome(), Typed())
            .Select(o => (Over: o, Line: Lines.FirstOrDefault(l => l.LineId == o.LineId)))
            .Select(x => $"{x.Over.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {x.Line?.Unit?.Abbreviation} of {x.Line?.Item?.Name} (line {Lines.IndexOf(x.Line!) + 1})")
            .ToList();
        return over.Count == 0 ? string.Empty : $"More than was ordered: {string.Join(", ", over)}. ";
    }

    private void AutoFill()
    {
        foreach (var (lineId, quantity) in PurchaseOrderReceivingRules.ToFill(ToCome(), Typed()))
        {
            var row = WatchedReceive(new ReceiptLineRow());
            FillReceiveRow(row, lineId, quantity);
            ReceiveLines.Add(row);
        }
    }

    private void FillReceiveRow(ReceiptLineRow row, int lineId, decimal quantity)
    {
        if (Lines.FirstOrDefault(l => l.LineId == lineId) is not { Item: { } item } line)
        {
            return;
        }

        row.OrderLineId = lineId;
        row.Item = item;
        row.Unit = line.Unit;
        row.Quantity = quantity > 0m ? quantity : null;
        row.Location = Location
            ?? (item.DefaultLocationId is { } home ? Choices.Locations.FirstOrDefault(l => l.Id == home) : null)
            ?? _user.StartingLocation(Choices.Locations);
        row.Sublocation = row.Location?.Id == item.DefaultLocationId ? item.DefaultSublocation : string.Empty;
        row.ExpiryDate = item.TracksExpiry ? StockRules.SuggestedExpiry(_receivedOn, item.ShelfLifeDays) : null;
    }

    private PurchaseOrderReceiveSnapshot? CaptureReceive() =>
        ShowsReceiveTab ? new(_receivedOn, ReceiveReference, [.. ReceiveLines.Where(l => !l.IsBlank).Select(l => l.ToSnapshot())]) : null;

    private PurchaseOrderReceiveSnapshot? ReceiveSnapshotOf(PurchaseOrderDetail detail, PurchaseOrderStock? stock) =>
        stock?.ReceiveDraft is { } draft
            ? new(draft.ReceivedOn, draft.Reference ?? string.Empty, [.. draft.Lines.Select(l => new ReceiptLineSnapshot(
                l.ItemId, l.UnitId, l.Quantity, l.LotNumber, l.ExpiryDate, l.LocationId, l.Sublocation, l.Temperature, l.IsRejected, l.RejectReason ?? string.Empty,
                l.PurchaseOrderLineId))])
            : detail.Id != 0 && PurchaseOrderRules.HasBeenPlaced(detail.Status) ? new(_view.Today, string.Empty, []) : null;

    private void ShowReceive(PurchaseOrderReceiveSnapshot? s)
    {
        _receivedOn = s?.ReceivedOn ?? _view.Today;
        RaisePropertyChanged(nameof(ReceivedOnValue));
        ReceiveReference = s?.Reference ?? string.Empty;
        ReceiveLines.Clear();
        foreach (var line in s?.Lines ?? [])
        {
            ReceiveLines.Add(WatchedReceive(new ReceiptLineRow
            {
                OrderLineId = line.OrderLineId,
                Item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId),
                Unit = Choices.Units.FirstOrDefault(u => u.Id == line.UnitId),
                Quantity = line.Quantity,
                LotNumber = line.LotNumber,
                ExpiryDate = line.ExpiryDate,
                Location = Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId),
                Sublocation = line.Sublocation,
                Temperature = line.Temperature,
                IsRejected = line.IsRejected,
                RejectReason = line.RejectReason,
            }));
        }

    }

    private void TakeReceiveLoad()
    {
        TakeReturnChoices();
        foreach (var row in ReceiveLines)
        {
            row.Item = row.Item is { } i ? Choices.Items.FirstOrDefault(x => x.Id == i.Id) : null;
            row.Unit = row.Unit is { } u ? Choices.Units.FirstOrDefault(x => x.Id == u.Id) : null;
            row.Location = row.Location is { } l ? Choices.Locations.FirstOrDefault(x => x.Id == l.Id) : null;
        }
    }

    private ReceiptDetail ReceiptPart() => new(
        0, null, ReceiptStatus.Draft, _receivedOn, _saved?.SupplierId ?? 0, Kept(ReceiveReference), null, null, null, null,
        [.. ReceiveLines.Where(l => !l.IsBlank).Select(l => new ReceiptLineDetail(
            l.Item?.Id ?? 0, l.Unit?.Id ?? 0, l.Quantity ?? 0m, l.LotNumber.Trim(), l.ExpiryDate, l.Location?.Id ?? 0, l.Sublocation.Trim(), l.Temperature,
            l.IsRejected, l.IsRejected ? Kept(l.RejectReason) : null, PurchaseOrderLineId: l.OrderLineId))],
        EditingId);

    private static string? Kept(string typed) => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();

    private async Task ReceiveAsync()
    {
        var typed = ReturnChanged ? CaptureReturn() : null;
        var number = await _stock.ReceiveAsync(StockRequest(returning: false), CancellationToken.None);
        await ShowSavedAsync(EditingId);
        KeepTyped(null, typed);
        SuccessMessage = AllIn
            ? $"{number} is posted: everything on {Number} has come. Complete Order completes it."
            : $"{number} is posted. The rest of {Number} is still to come: if it won't, complete the order.";
    }
}
