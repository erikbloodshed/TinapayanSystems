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

/// <summary>An order line as a Receive line picks it: "1 · Bread Flour".</summary>
public sealed record OrderLineChoice(int LineId, string Text);

/// <summary>
/// A purchase order's Receive tab (docs/adr/0027), from the day it's placed: what has come, receipt by receipt, and the
/// lines to receive now, each naming its order line. Auto Fill adds a line for each order line with what's still to come;
/// Save keeps them as the order's draft (IPurchaseOrderStockEditor), Receive posts them as a numbered RR. They're in the
/// form's undo with the rest of it, and need Receiving's Edit right.
/// </summary>
public sealed partial class PurchaseOrderForm
{
    private IReadOnlyList<ReceivedOrderLine> _received = [];

    // An order line picked by Auto Fill fills its own row: its pick isn't the user's to follow.
    private bool _fillingReceive;

    public ScreenCommand AutoFillCommand { get; private set; } = null!;

    public ScreenCommand ReceiveCommand { get; private set; } = null!;

    public ScreenCommand RemoveReceiveLineCommand { get; private set; } = null!;

    /// <summary>The lines to receive now, typed straight into their table.</summary>
    public ObservableCollection<ReceiptLineRow> ReceiveLines { get; } = [];

    public Func<ReceiptLineRow> NewReceiveLine => () => WatchedReceive(new ReceiptLineRow());

    private ReceiptLineRow? _selectedReceiveLine;

    public ReceiptLineRow? SelectedReceiveLine { get => _selectedReceiveLine; set => RaiseAndSetIfChanged(ref _selectedReceiveLine, value); }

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

    /// <summary>The Receive tab shows what's come and what to receive: the order is placed, or has been.</summary>
    public bool ShowsReceiveTab => ShowsReceived && EditingId != 0;

    /// <summary>
    /// What the Receive and Return tabs say before the order is placed (every order shows them, as inFlow does): what has
    /// to happen first. Null once it's placed.
    /// </summary>
    public string? ReceiveNotYetText => ShowsReceiveTab
        ? null
        : Status switch
        {
            PurchaseOrderStatus.Submitted => "Goods come in here once the order is approved and placed.",
            PurchaseOrderStatus.Approved => "Goods come in here once the order is placed: Place it when it's sent to the supplier.",
            PurchaseOrderStatus.Cancelled => "A cancelled order takes no goods.",
            _ => "Goods come in here once the order is placed: submit it, have it approved, then Place it.",
        };

    /// <summary>Goods can be received on it now: placed and not all come, for someone with Receiving's Edit right.</summary>
    public bool CanReceive => AreDetailsReady && EditingId != 0 && PurchaseOrderRules.IsOpen(Status) && _user.CanEdit(AccessArea.Receiving);

    /// <summary>The order's lines a Receive line can bring in.</summary>
    public IReadOnlyList<OrderLineChoice> OrderLineChoices =>
        [.. Lines.Where(l => l.LineId != 0 && l.Item is not null).Select((l, i) => new OrderLineChoice(l.LineId, $"{i + 1} · {l.Item!.Name}"))];

    public OrderLineChoice? OrderLineOf(ReceiptLineRow row) => OrderLineChoices.FirstOrDefault(c => c.LineId == row.OrderLineId);

    /// <summary>The tab's caption: how much of the order has come, "Receive (40%)".</summary>
    public string ReceiveTabText =>
        _saved is { Lines.Count: > 0 } saved
            ? $"Receive ({PurchaseOrderRules.ReceivedPercent(saved.Lines.Select(l => (l.StandardQuantity, l.ReceivedStandardQuantity))).ToString(CultureInfo.CurrentCulture)}%)"
            : "Receive";

    private int _selectedTab;

    /// <summary>The tab showing: the order's lines (0), or its Receive tab (1).</summary>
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
            () => CanReceive && ReceiveLines.Any(l => !l.IsBlank));
        RemoveReceiveLineCommand = ScreenCommand.Of(() => ReceiveLines.Remove(SelectedReceiveLine!), () => SelectedReceiveLine is not null && CanReceive);
    }

    private ReceiptLineRow WatchedReceive(ReceiptLineRow row)
    {
        row.PropertyChanged += (_, e) => OnReceiveLineChanged(row, e);
        return row;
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

    // What's still to come of an order line, in its own unit, less what the other lines to receive bring in of it.
    private decimal LeftOf(int lineId, ReceiptLineRow? besides) =>
        PurchaseOrderReceivingRules.ToFill(ToCome(), Typed(besides)).FirstOrDefault(f => f.LineId == lineId).Quantity;

    private IEnumerable<OrderLineToCome> ToCome() =>
        (_saved?.Lines ?? []).Select(l => new OrderLineToCome(l.Id, PurchaseOrderRules.Remaining(l.StandardQuantity, l.ReceivedStandardQuantity), l.UomFactor));

    private IEnumerable<(int, decimal)> Typed(ReceiptLineRow? besides) =>
        ReceiveLines.Where(r => r != besides && r.OrderLineId is not null && !r.IsRejected && r.Quantity is not null && r.Factor is not null)
            .Select(r => (r.OrderLineId!.Value, UnitConversionRules.ToStandard(r.Quantity!.Value, r.Factor!.Value)));

    // Receive's warning of what's over what was ordered: "More than was ordered: 1 sk of Flour (line 1). ".
    private string OverText()
    {
        var over = PurchaseOrderReceivingRules.Over(ToCome(), Typed(null))
            .Select(o => (Over: o, Line: Lines.FirstOrDefault(l => l.LineId == o.LineId)))
            .Select(x => $"{x.Over.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {x.Line?.Unit?.Abbreviation} of {x.Line?.Item?.Name} (line {Lines.IndexOf(x.Line!) + 1})")
            .ToList();
        return over.Count == 0 ? string.Empty : $"More than was ordered: {string.Join(", ", over)}. ";
    }

    private void AutoFill()
    {
        foreach (var (lineId, quantity) in PurchaseOrderReceivingRules.ToFill(ToCome(), Typed(null)))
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

        _fillingReceive = true;
        try
        {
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
        finally
        {
            _fillingReceive = false;
        }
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
        SuccessMessage = Status == PurchaseOrderStatus.Received
            ? $"{number} is posted: everything on {Number} has come."
            : $"{number} is posted. The rest of {Number} is still to come: if it won't, complete the order.";
    }
}
