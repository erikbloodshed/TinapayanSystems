using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.Receiving;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>An order line a Receive row brings in, as its pick shows it: "1 · Bread Flour".</summary>
public sealed record OrderLineChoice(int LineId, string Text);

/// <summary>A received line as the Receive tab shows it above the rows waiting, in their columns.</summary>
public sealed record ReceivedRowText(string OrderLine, string Quantity, string Unit, string Location);

/// <summary>
/// Receiving on a purchase order's Receive tab (docs/adr/0027), as inFlow's: each row a lot that came, typed straight into
/// its table: the order line it brings in, how much, its lot, expiry and place, and the day it came (the row above's, or
/// today, to start with). A row's Receive posts that row alone, at once, as a numbered RR (IPurchaseOrderStockEditor), and
/// it moves up among the rows received, with its check mark; its Reject asks why and posts it turned away. Once the last of
/// the order has come, Receive asks to complete it. Auto Fill adds a row for each order line with some still to come, and
/// the Purchase tab's Receive Everything brings it all in at once. Save keeps the rows waiting as the order's draft. They're
/// in the form's undo with the rest of it, and need Receiving's Edit right. Settings → Stock and Purchasing can leave out the
/// Lot, Expiry, Sublocation and °C columns (ReceivingFields): a row then sends what it would start with, worked out as it's
/// sent (LotSent, ExpirySent, SublocationSent, TemperatureSent), not what was typed before the column went.
/// </summary>
public sealed partial class PurchaseOrderForm
{
    private IReadOnlyList<ReceivedOrderLine> _received = [];

    // Set while a row is filled from its order line, so the filling isn't taken for the user picking it again.
    private bool _fillingReceive;

    public ScreenCommand AutoFillCommand { get; private set; } = null!;

    public ScreenCommand RemoveReceiveLineCommand { get; private set; } = null!;

    /// <summary>
    /// The Purchase tab's Receive Everything: all that's still to come, as ordered, into the order's place, today, as one RR,
    /// and the order completed. Not while rows wait on the Receive tab.
    /// </summary>
    public ScreenCommand ReceiveEverythingCommand { get; private set; } = null!;

    /// <summary>The rows waiting to be received, each naming the order line it brings in.</summary>
    public ObservableCollection<ReceiptLineRow> ReceiveLines { get; } = [];

    /// <summary>
    /// The Receive tab's add rows and Insert Line's: empty, as the table's ten empty rows are drawn, each taking the day of the
    /// row above it, or today, as it's first typed into (StartReceiveRow). Made with the day, the ten made at once would all
    /// have today's, though the row above them was typed another.
    /// </summary>
    public Func<ReceiptLineRow> NewReceiveLine => () => WatchedReceive(new ReceiptLineRow(), started: false);

    private ReceiptLineRow? _selectedReceiveLine;

    public ReceiptLineRow? SelectedReceiveLine { get => _selectedReceiveLine; set => RaiseAndSetIfChanged(ref _selectedReceiveLine, value); }

    /// <summary>What the order's posted receipts brought in, oldest first.</summary>
    public IReadOnlyList<ReceivedOrderLine> Received => _received;

    private string _receiveReference = string.Empty;

    /// <summary>The supplier's delivery receipt or invoice number: each RR posted from now on carries it.</summary>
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

    /// <summary>
    /// A row's Receive: goods can come on the order now, its own changes are saved, and the row is typed in full. With no Expiry
    /// column, one with no expiry to send can still be tried: Receive says why it can't go.
    /// </summary>
    public bool CanPostReceive(ReceiptLineRow row) =>
        CanReceive && !OrderChanged && ReceiveLines.Contains(row) && (IsReady(row, rejecting: false) || (!Choices.ReceivesExpiry && IsReady(row, rejecting: true)));

    /// <summary>A row's Reject: the same, but what's turned away needs no expiry.</summary>
    public bool CanPostReject(ReceiptLineRow row) => CanReceive && !OrderChanged && ReceiveLines.Contains(row) && IsReady(row, rejecting: true);

    // Whether a row is typed enough for the server to keep it (ReceiptRules, PurchaseOrderReceivingRules): its order line, one
    // of its item's units, how much, where it goes, and the expiry of an item that expires unless it's turned away.
    private bool IsReady(ReceiptLineRow row, bool rejecting) =>
        OrderLineOf(row) is not null && row is { Item: { } item, Factor: not null, Quantity: > 0m, Location: not null }
        && (rejecting || !item.TracksExpiry || ExpirySent(row) is not null);

    // What a row sends of a lot's fields: each as typed, or, its column left out by Settings, what the row would start with,
    // worked out as it's sent: no lot (named after its RR and line), the expiry its item's shelf life gives from the day it
    // came, its item's sublocation at its item's location, and no temperature.
    private string LotSent(ReceiptLineRow row) => Choices.ReceivesLot ? row.LotNumber.Trim() : string.Empty;

    private DateOnly? ExpirySent(ReceiptLineRow row) =>
        Choices.ReceivesExpiry ? row.ExpiryDate
        : row.Item is { TracksExpiry: true } item ? StockRules.SuggestedExpiry(row.ReceivedOn ?? _view.Today, item.ShelfLifeDays)
        : null;

    private string SublocationSent(ReceiptLineRow row) => Choices.ReceivesSublocation ? row.Sublocation.Trim() : SublocationAt(row);

    private decimal? TemperatureSent(ReceiptLineRow row) => Choices.ReceivesTemperature ? row.Temperature : null;

    // With no Expiry column, why the first row received of an item that expires can't go: there's no shelf life to suggest
    // its expiry, nor a column to type it in. Null when every row has one, or the column shows.
    private string? UndatedText(IEnumerable<ReceiptLineRow> rows) =>
        !Choices.ReceivesExpiry && rows.FirstOrDefault(r => r.Item is { TracksExpiry: true } && ExpirySent(r) is null)?.Item is { } undated
            ? $"{undated.Name} expires, and has no shelf life to suggest when: give it one on Items, or turn on Expiry in Settings → Stock and Purchasing and type its lot's expiry."
            : null;

    /// <summary>The order's lines a row can bring in: "1 · Bread Flour".</summary>
    public IReadOnlyList<OrderLineChoice> OrderLineChoices =>
        [.. Lines.Select((l, i) => (Line: l, At: i + 1)).Where(l => l.Line.LineId != 0 && l.Line.Item is not null)
            .Select(l => new OrderLineChoice(l.Line.LineId, $"{l.At} · {l.Line.Item!.Name}"))];

    public OrderLineChoice? OrderLineOf(ReceiptLineRow row) => OrderLineChoices.FirstOrDefault(c => c.LineId == row.OrderLineId);

    /// <summary>How much of the order has come, under the Receive tab's rows: "Received 77% of the order".</summary>
    public string ReceivedOfOrderText => _saved is { Lines.Count: > 0 } saved ? $"Received {ReceivedPercent(saved).ToString(CultureInfo.CurrentCulture)}% of the order" : string.Empty;

    private static decimal ReceivedPercent(PurchaseOrderDetail saved) =>
        PurchaseOrderRules.ReceivedPercent(saved.Lines.Select(l => (l.StandardQuantity, l.ReceivedStandardQuantity)));

    private int _selectedTab;

    /// <summary>The tab showing: the order's lines (0), what's come (1), what's gone back (2).</summary>
    public int SelectedTab { get => _selectedTab; set => RaiseAndSetIfChanged(ref _selectedTab, value); }

    /// <summary>A row's units: its item's own.</summary>
    public IReadOnlyList<UnitOfMeasureDetail> ReceiveUnitsFor(ReceiptLineRow row) => row.Item is not { } item
        ? []
        : [.. Choices.Units.Where(u => ReceiptLineRow.FactorOf(item, u.Id) is not null)];

    /// <summary>What a row comes to in its item's standard unit, its quantity's tooltip: "50 kg".</summary>
    public string ReceiveStandardTextOf(ReceiptLineRow row) =>
        row is { Quantity: { } quantity, Factor: { } factor, Item: { } item }
            ? $"{UnitConversionRules.ToStandard(quantity, factor).ToString("#,0.####", CultureInfo.CurrentCulture)} {UnitText(item.StandardUnitId)}"
            : string.Empty;

    /// <summary>A received line's item, what came in its unit, and where it went, as its slip shows them.</summary>
    public (string Item, string Quantity, string Place) ReceivedTextOf(ReceivedOrderLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var place = Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId)?.Name ?? "?";
        return (
            Choices.Items.FirstOrDefault(i => i.Id == line.ItemId)?.Name ?? "?",
            $"{line.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {UnitText(line.UnitId)}",
            line.Sublocation.Length == 0 ? place : $"{place} · {line.Sublocation}");
    }

    /// <summary>A received line in the Receive tab's columns: the order line it brought in, how much, its unit and place.</summary>
    public ReceivedRowText ReceivedRowOf(ReceivedOrderLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new(
            OrderLineChoices.FirstOrDefault(c => c.LineId == line.PurchaseOrderLineId)?.Text ?? Choices.Items.FirstOrDefault(i => i.Id == line.ItemId)?.Name ?? "?",
            line.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture),
            UnitText(line.UnitId),
            Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId)?.Name ?? "?");
    }

    private string UnitText(int unitId) => Choices.Units.FirstOrDefault(u => u.Id == unitId)?.Abbreviation ?? string.Empty;

    /// <summary>
    /// A row's Receive: that row alone posted at once as an RR, dated the day it came, asking first only when it brings in
    /// more than is still to come. Once the last of the order has come and nothing else waits, it asks to complete the order.
    /// </summary>
    public async Task ReceiveRowAsync(ReceiptLineRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!CanPostReceive(row))
        {
            return;
        }

        if (UndatedText([row]) is { } undated)
        {
            (SuccessMessage, ErrorMessage) = (null, undated);
            return;
        }

        var wasAllIn = AllIn;
        AsUndoStep(() => (row.IsRejected, row.RejectReason) = (false, string.Empty));
        var over = OverText(TypedOf([row]));
        if (over.Length > 0)
        {
            await RunWithConfirmationAsync($"{over}Receive it into stock? A receiving report is posted for it, and never changes after.", () => PostReceiveRowAsync(row));
        }
        else
        {
            await RunSafelyAsync(() => PostReceiveRowAsync(row));
        }

        // Not while rows wait on the Receive tab, which completing lets go of, nor while anything typed is unsaved.
        if (!wasAllIn && AllIn && ReceiveLines.All(l => l.IsBlank) && CompleteCommand.CanExecute())
        {
            await RunWithConfirmationAsync($"Everything ordered on {Number} has come. Complete it now?", () => StepAsync(_editor.CompleteAsync, null, "completed"));
        }
    }

    /// <summary>A row's Reject: asks why it was turned away, then posts it, rejected, as an RR. It stays to come on the order.</summary>
    public async Task RejectRowAsync(ReceiptLineRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (CanPostReject(row)
            && await AskReason.Handle(new TextPromptRequest("Reject", "Reason", row.RejectReason, $"Why was {row.Item?.Name ?? "it"} turned away?")) is { } reason
            && reason.Trim().Length > 0)
        {
            AsUndoStep(() => (row.IsRejected, row.RejectReason) = (true, reason.Trim()));
            await RunSafelyAsync(() => PostReceiveRowAsync(row));
        }
    }

    // A row posted alone: the tab's other rows typed in full go with it and are kept as the order's draft, their own days with
    // them; one not typed in full can't be kept, so it stays on the form, unsaved, in its place, as what's typed on the
    // Return tab does.
    private async Task PostReceiveRowAsync(ReceiptLineRow row)
    {
        var typed = ReturnChanged ? CaptureReturn() : null;
        var rows = ReceiveLines.Where(l => !l.IsBlank).ToList();
        var sent = rows.Where(r => r == row || IsReady(r, r.IsRejected)).ToList();
        var left = sent.Count < rows.Count ? new PurchaseOrderReceiveSnapshot(ReceiveReference, [.. rows.Where(r => r != row).Select(r => r.ToSnapshot())]) : null;
        var request = new PurchaseOrderStockRequest(EditingId, ReceiptOf(sent), SavedVersionToSend, Posting: [sent.IndexOf(row)]);
        var number = await _stock.ReceiveAsync(request, CancellationToken.None);
        var rejected = row.IsRejected;
        await ShowSavedAsync(EditingId);
        KeepTyped(left, typed);
        SuccessMessage = rejected
            ? $"{number} is posted: it was turned away, and is still to come on {Number}."
            : AllIn ? $"{number} is posted: everything on {Number} has come." : $"{number} is posted.";
    }

    // Receive Everything asks first, once each row it would post can be: an item that expires and has no shelf life to
    // suggest when is received on the Receive tab instead, where its lot's expiry is typed.
    private Task ReceiveEverythingAskedAsync()
    {
        var rows = EverythingRows();
        if (rows.FirstOrDefault(r => r is { Item.TracksExpiry: true, ExpiryDate: null })?.Item is { } undated)
        {
            (SuccessMessage, ErrorMessage) = (null, $"{undated.Name} expires, and has no shelf life to suggest when: receive it on the Receive tab, typing its lot's expiry.");
            return Task.CompletedTask;
        }

        return RunWithConfirmationAsync(
            $"Receive everything still to come of {Number} into stock today, as ordered, and complete it? A receiving report is posted for it, and never changes after.",
            () => ReceiveEverythingAsync(rows));
    }

    // A row for all that's still to come of each line, dated today, as Receive Everything posts them.
    private List<ReceiptLineRow> EverythingRows() =>
        [.. PurchaseOrderReceivingRules.ToFill(ToCome(), []).Select(fill =>
        {
            var row = new ReceiptLineRow { ReceivedOn = _view.Today };
            FillReceiveRow(row, fill.LineId, fill.Quantity);
            return row;
        })];

    // Receive Everything: its rows posted as one RR that completes the order. The Receive tab's own rows are left alone:
    // there are none waiting.
    private async Task ReceiveEverythingAsync(List<ReceiptLineRow> rows)
    {
        var typed = ReturnChanged ? CaptureReturn() : null;
        var number = await _stock.ReceiveAsync(new PurchaseOrderStockRequest(EditingId, ReceiptOf(rows), SavedVersionToSend, Completes: true), CancellationToken.None);
        await ShowSavedAsync(EditingId);
        KeepTyped(null, typed);
        SuccessMessage = PurchaseOrderRules.IsCompleted(Status)
            ? $"{number} is posted: everything on {Number} came, and it's completed."
            : $"{number} is posted.";
    }

    private void InitReceive()
    {
        WatchForSave(ReceiveLines);
        AutoFillCommand = ScreenCommand.Of(() => AsUndoStep(AutoFill), () => CanReceive);
        RemoveReceiveLineCommand = ScreenCommand.Of(() => ReceiveLines.Remove(SelectedReceiveLine!), () => SelectedReceiveLine is not null && CanReceive);
        ReceiveEverythingCommand = new ScreenCommand(
            ReceiveEverythingAskedAsync, () => CanReceive && CanEdit && !OrderChanged && !AllIn && ReceiveLines.All(l => l.IsBlank));
    }

    private ReceiptLineRow WatchedReceive(ReceiptLineRow row, bool started = true)
    {
        row.PropertyChanged += (_, e) =>
        {
            if (!started && !IsBusyApplying)
            {
                started = true;
                StartReceiveRow(row, e.PropertyName);
            }

            OnReceiveLineChanged(row, e);
        };
        return row;
    }

    // A row first typed into takes the day of the row above it, or today, unless its day is what was typed.
    private void StartReceiveRow(ReceiptLineRow row, string? typed)
    {
        if (typed != nameof(ReceiptLineRow.ReceivedOn) && row.ReceivedOn is null)
        {
            var at = ReceiveLines.IndexOf(row);
            row.ReceivedOn = (at < 0 ? ReceiveLines : ReceiveLines.Take(at)).LastOrDefault(l => l != row && !l.IsBlank && l.ReceivedOn is not null)?.ReceivedOn
                ?? _view.Today;
        }
    }

    // An order line picked starts the row with its item and unit, what's still to come of it, where it's put away and its
    // expiry, as the user's own step.
    private void OnReceiveLineChanged(ReceiptLineRow row, PropertyChangedEventArgs e)
    {
        if (!IsBusyApplying && !_fillingReceive && e.PropertyName == nameof(ReceiptLineRow.OrderLineId) && row.OrderLineId is { } lineId)
        {
            FillReceiveRow(row, lineId, LeftOf(lineId, row));
        }

        History.RefreshDirty();
    }

    // The day a new row starts with: the row above's, or today (inFlow's Receive Date).
    private DateOnly LastReceivedOn() => ReceiveLines.LastOrDefault(l => !l.IsBlank)?.ReceivedOn ?? _view.Today;

    // Whether everything ordered has come, as last saved: an open order reads All received until it's completed.
    private bool AllIn => _saved?.Lines.All(l => PurchaseOrderRules.Remaining(l.StandardQuantity, l.ReceivedStandardQuantity) == 0m) ?? false;

    // What's still to come of an order line, in its own unit, less what the other rows bring in of it.
    private decimal LeftOf(int lineId, ReceiptLineRow? besides) =>
        PurchaseOrderReceivingRules.ToFill(ToCome(), TypedOf(ReceiveLines.Where(r => r != besides))).FirstOrDefault(f => f.LineId == lineId).Quantity;

    // What's still to come of an order line, in standard units, less what the other rows bring in of it.
    private decimal StandardLeftOf(int lineId, ReceiptLineRow besides) =>
        ToCome().FirstOrDefault(l => l.LineId == lineId).Remaining
        - TypedOf(ReceiveLines.Where(r => r != besides)).Where(t => t.Item1 == lineId).Sum(t => t.Item2);

    private IEnumerable<OrderLineToCome> ToCome() =>
        (_saved?.Lines ?? []).Select(l => new OrderLineToCome(l.Id, PurchaseOrderRules.Remaining(l.StandardQuantity, l.ReceivedStandardQuantity), l.UomFactor));

    private static IEnumerable<(int, decimal)> TypedOf(IEnumerable<ReceiptLineRow> rows) =>
        rows.Where(r => r.OrderLineId is not null && !r.IsRejected && r.Quantity is not null && r.Factor is not null)
            .Select(r => (r.OrderLineId!.Value, UnitConversionRules.ToStandard(r.Quantity!.Value, r.Factor!.Value)));

    // Receive's warning of what's over what was ordered: "More than was ordered: 1 sk of Flour (line 1). ".
    private string OverText(IEnumerable<(int, decimal)> typed)
    {
        var over = PurchaseOrderReceivingRules.Over(ToCome(), typed)
            .Select(o => (Over: o, Line: Lines.FirstOrDefault(l => l.LineId == o.LineId)))
            .Select(x => $"{x.Over.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {x.Line?.Unit?.Abbreviation} of {x.Line?.Item?.Name} (line {Lines.IndexOf(x.Line!) + 1})")
            .ToList();
        return over.Count == 0 ? string.Empty : $"More than was ordered: {string.Join(", ", over)}. ";
    }

    private void AutoFill()
    {
        foreach (var (lineId, quantity) in PurchaseOrderReceivingRules.ToFill(ToCome(), TypedOf(ReceiveLines)))
        {
            var row = WatchedReceive(new ReceiptLineRow { ReceivedOn = LastReceivedOn() });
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

        _fillingReceive = true;
        try
        {
            row.OrderLineId = lineId;
            row.Item = item;
            if (line.Unit is { } unit && ReceiptLineRow.FactorOf(item, unit.Id) is null && SavedFactorOf(line, item, unit.Id) is not null)
            {
                // A unit its item no longer has (docs/adr/0044): what comes is counted in the standard unit, what's left of
                // it as it's kept, not rounded in the order's unit and multiplied back (0.3333 kg isn't 333.25 g).
                row.Unit = Choices.Units.FirstOrDefault(u => u.Id == item.StandardUnitId);
                row.Quantity = quantity > 0m && StandardLeftOf(lineId, row) is > 0m and var left ? left : null;
            }
            else
            {
                row.Unit = line.Unit;
                row.Quantity = quantity > 0m ? quantity : null;
            }

            row.Location = Location
                ?? (item.DefaultLocationId is { } home ? Choices.Locations.FirstOrDefault(l => l.Id == home) : null)
                ?? _user.StartingLocation(Choices.Locations);
            row.Sublocation = SublocationAt(row);
            row.ExpiryDate = item.TracksExpiry ? StockRules.SuggestedExpiry(row.ReceivedOn ?? _view.Today, item.ShelfLifeDays) : null;
        }
        finally
        {
            _fillingReceive = false;
        }
    }

    // Where a row starts at its location: its item's own sublocation there, or none.
    private static string SublocationAt(ReceiptLineRow row) =>
        row.Item is { } item && row.Location?.Id == item.DefaultLocationId ? item.DefaultSublocation : string.Empty;

    private PurchaseOrderReceiveSnapshot? CaptureReceive() =>
        ShowsReceiveTab ? new(ReceiveReference, [.. ReceiveLines.Select(l => l.ToSnapshot())]) : null;

    // The draft as saved, each line on its own day, or its receipt's when it was saved before rows had their own.
    private static PurchaseOrderReceiveSnapshot? ReceiveSnapshotOf(PurchaseOrderDetail detail, PurchaseOrderStock? stock) =>
        stock?.ReceiveDraft is { } draft
            ? new(draft.Reference ?? string.Empty, [.. draft.Lines.Select(l => new ReceiptLineSnapshot(
                l.ItemId, l.UnitId, l.Quantity, l.LotNumber, l.ExpiryDate, l.LocationId, l.Sublocation, l.Temperature, l.IsRejected, l.RejectReason ?? string.Empty,
                l.PurchaseOrderLineId, l.ReceivedOn ?? draft.ReceivedOn))])
            : detail.Id != 0 && PurchaseOrderRules.HasBeenPlaced(detail.Status) ? new(string.Empty, []) : null;

    private void ShowReceive(PurchaseOrderReceiveSnapshot? s)
    {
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
                ReceivedOn = line.ReceivedOn,
            }));
        }

        SelectedReceiveLine = null;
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

    private ReceiptDetail ReceiptPart() => ReceiptOf(ToSave(ReceiveLines, static l => l.IsBlank));

    // Rows as a receipt draft, dated today: only a row with no day of its own takes it. A field whose column is left out sends
    // what the row would start with, so the draft keeps that too.
    private ReceiptDetail ReceiptOf(IEnumerable<ReceiptLineRow> rows) => new(
            0, null, ReceiptStatus.Draft, _view.Today, _saved?.SupplierId ?? 0, Kept(ReceiveReference), null, null, null, null,
            [.. rows.Select(l => new ReceiptLineDetail(
                l.Item?.Id ?? 0, l.Unit?.Id ?? 0, l.Quantity ?? 0m, LotSent(l), ExpirySent(l), l.Location?.Id ?? 0, SublocationSent(l), TemperatureSent(l),
                l.IsRejected, l.IsRejected ? Kept(l.RejectReason) : null, PurchaseOrderLineId: l.OrderLineId, ReceivedOn: l.ReceivedOn))],
            EditingId);

    private static string? Kept(string typed) => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();
}
