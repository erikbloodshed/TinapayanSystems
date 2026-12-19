using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Tinapayan.Shared.Presentation.Screens;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Purchasing;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>An order line a Receive row brings in, as its pick shows it: "1 · Bread Flour".</summary>
public sealed record OrderLineChoice(int LineId, string Text);

/// <summary>
/// What came in on a purchase order, on its Receive tab (docs/adr/0045), as inFlow's: one table of what the order says came,
/// each row a lot that arrived — the order line it brings in, how much, its lot, expiry and place, the day it came and the
/// supplier's DR (the row above's, or today, to start with). Save settles stock with it: a row added brings goods in, one
/// taken off or lowered takes them back out, and a save that would take back stock that's gone is refused, naming it. There
/// is no Receive button and no receiving report: the order's own number carries every movement. Auto Fill adds a row for
/// each order line with some still to come, and the Purchase tab's Receive Everything fills them all, saves and completes
/// the order. The rows are in the form's undo with the rest of it, and need Receiving's Edit right. Settings → Stock and
/// Purchasing can leave out the Lot, Expiry, Sublocation and °C columns (ReceivingFields): a row then sends what it would
/// start with, worked out as it's sent (LotSent, ExpirySent, SublocationSent, TemperatureSent), not what was typed before
/// the column went.
/// </summary>
public sealed partial class PurchaseOrderForm
{
    // Set while a row is filled from its order line, so the filling isn't taken for the user picking it again.
    private bool _fillingReceive;

    public ScreenCommand AutoFillCommand { get; private set; } = null!;

    public ScreenCommand RemoveReceiveLineCommand { get; private set; } = null!;

    /// <summary>
    /// The Purchase tab's Receive Everything: all that's still to come, as ordered, into the order's place, today, saved and
    /// the order completed.
    /// </summary>
    public ScreenCommand ReceiveEverythingCommand { get; private set; } = null!;

    /// <summary>What the order says came in, each row naming the order line it brought in.</summary>
    public ObservableCollection<ReceivedLineRow> ReceiveLines { get; } = [];

    /// <summary>
    /// The Receive tab's add rows and Insert Line's: empty, as the table's ten empty rows are drawn, each taking the day and
    /// the DR of the row above it, or today, as it's first typed into (StartReceiveRow). Made with the day, the ten made at
    /// once would all have today's, though the row above them was typed another.
    /// </summary>
    public Func<ReceivedLineRow> NewReceiveLine => () => WatchedReceive(new ReceivedLineRow(), started: false);

    private ReceivedLineRow? _selectedReceiveLine;

    public ReceivedLineRow? SelectedReceiveLine { get => _selectedReceiveLine; set => RaiseAndSetIfChanged(ref _selectedReceiveLine, value); }

    /// <summary>The Receive tab shows what came: the order is saved, and not cancelled.</summary>
    public bool ShowsReceiveTab => ShowsReceived && EditingId != 0 && Number is not null;

    /// <summary>
    /// What the Receive and Return tabs say when they can't show anything yet (every order shows them, as inFlow does): a
    /// new order's wait for it to be saved; a cancelled one takes no goods. Null once it's open.
    /// </summary>
    public string? ReceiveNotYetText => ShowsReceiveTab
        ? null
        : Status == PurchaseOrderStatus.Cancelled ? "A cancelled order takes no goods." : "Goods come in here once the order is saved.";

    /// <summary>What came can be typed and changed now: the order is open, for someone with Receiving's Edit right.</summary>
    public bool CanReceive => AreDetailsReady && EditingId != 0 && PurchaseOrderRules.IsOpen(Status) && _user.CanEdit(AccessArea.Receiving);

    // Whether a row is typed enough for the server to keep it (PurchaseOrderReceivingRules): its order line, one of its
    // item's units, how much, where it goes, and the expiry of an item that expires, where it brings stock in.
    private bool IsReady(ReceivedLineRow row) =>
        OrderLineOf(row) is not null && row is { Item: { } item, Factor: not null, Quantity: > 0m, Location: not null }
        && (!item.TracksExpiry || !BringsStock(row) || ExpirySent(row) is not null);

    /// <summary>
    /// Whether a row brings stock in (docs/adr/0047), as PurchaseOrderReceivingRules.BringsStock has it: a row saved, still
    /// of its item, as it did when it was saved; any other as its item is stocked. One that doesn't has no lot, expiry or
    /// sublocation to type. The item's type is read from the choices as they are now, which reload when Items changes, not
    /// from the choice the row was given.
    /// </summary>
    public bool BringsStock(ReceivedLineRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return StoredReceived(row.Id) is { } saved && saved.ItemId == row.Item?.Id
            ? saved.LotId is not null
            : (Choices.Items.FirstOrDefault(i => i.Id == row.Item?.Id) ?? row.Item)?.IsStocked ?? true;
    }

    // What a row sends of a lot's fields: each as typed, or, its column left out by Settings, what the row would start with,
    // worked out as it's sent: no lot (named after the order and its row), the expiry its item's shelf life gives from the day
    // it came, its item's sublocation at its item's location, and no temperature. A row that brings no stock in sends none
    // of a lot's.
    private string LotSent(ReceivedLineRow row) => Choices.ReceivesLot && BringsStock(row) ? row.LotNumber.Trim() : string.Empty;

    private DateOnly? ExpirySent(ReceivedLineRow row) =>
        !BringsStock(row) ? null
        : Choices.ReceivesExpiry ? row.ExpiryDate
        // A row saved, still of the same item, on the day and with the expiry its goods came in with, keeps that expiry: a
        // shelf life changed on Items since mustn't move what's in stock to another lot behind the user's back, at the next
        // save of the tab, whatever that save is for. The day or the item changed is the user's own doing, and the expiry
        // follows it; a row whose goods came in with none takes the one its item's shelf life suggests now.
        : StoredReceived(row.Id) is { ExpiryDate: { } came } saved && saved.ReceivedOn == row.ReceivedOn && saved.ItemId == row.Item?.Id ? came
        : row.Item is { TracksExpiry: true } item ? StockRules.SuggestedExpiry(row.ReceivedOn ?? _view.Today, item.ShelfLifeDays)
        : null;

    private ReceivedLineDetail? StoredReceived(int id) => id == 0 ? null : (_savedStock?.Received ?? []).FirstOrDefault(r => r.Id == id);

    private string SublocationSent(ReceivedLineRow row) =>
        !BringsStock(row) ? string.Empty : Choices.ReceivesSublocation ? row.Sublocation.Trim() : SublocationAt(row);

    private decimal? TemperatureSent(ReceivedLineRow row) => Choices.ReceivesTemperature ? row.Temperature : null;

    // With no Expiry column, why a row of an item that expires can't be saved: there's no shelf life to suggest its expiry,
    // nor a column to type it in. Null when every row has one, or the column shows.
    private string? UndatedText(IEnumerable<ReceivedLineRow> rows) =>
        !Choices.ReceivesExpiry && rows.FirstOrDefault(r => r.Item is { TracksExpiry: true } && BringsStock(r) && ExpirySent(r) is null)?.Item is { } undated
            ? $"{undated.Name} expires, and has no shelf life to suggest when: give it one on Items, or turn on Expiry in Settings → Stock and Purchasing and type its lot's expiry."
            : null;

    /// <summary>The order's lines a row can bring in: "1 · Bread Flour".</summary>
    public IReadOnlyList<OrderLineChoice> OrderLineChoices =>
        [.. Lines.Select((l, i) => (Line: l, At: i + 1)).Where(l => l.Line.LineId != 0 && l.Line.Item is not null)
            .Select(l => new OrderLineChoice(l.Line.LineId, $"{l.At} · {l.Line.Item!.Name}"))];

    public OrderLineChoice? OrderLineOf(ReceivedLineRow row) => OrderLineChoices.FirstOrDefault(c => c.LineId == row.OrderLineId);

    /// <summary>How much of the order has come, under the Receive tab's rows: "Received 77% of the order".</summary>
    public string ReceivedOfOrderText => _saved is { Lines.Count: > 0 } saved ? $"Received {ReceivedPercent(saved).ToString(CultureInfo.CurrentCulture)}% of the order" : string.Empty;

    private static decimal ReceivedPercent(PurchaseOrderDetail saved) =>
        PurchaseOrderRules.ReceivedPercent(saved.Lines.Select(l => (l.StandardQuantity, l.ReceivedStandardQuantity)));

    private int _selectedTab;

    /// <summary>The tab showing: the order's lines (0), what's come (1), what's gone back (2).</summary>
    public int SelectedTab { get => _selectedTab; set => RaiseAndSetIfChanged(ref _selectedTab, value); }

    /// <summary>
    /// The days goods came in on the order, newest first: Print gives a slip for each (docs/adr/0045). Only what's saved is
    /// printed, so a tab typed into and not saved yet offers none: its rows aren't in stock.
    /// </summary>
    public IReadOnlyList<DateOnly> ReceivedDays =>
        ReceiveChanged ? [] : [.. (_savedStock?.Received ?? []).Select(l => l.ReceivedOn).Distinct().OrderDescending()];

    /// <summary>A row's units: its item's own, and the one it came in under, which its item may no longer have.</summary>
    public IReadOnlyList<UnitOfMeasureDetail> ReceiveUnitsFor(ReceivedLineRow row) => row is not { Item: { } item }
        ? []
        : [.. Choices.Units.Where(u => ReceivedLineRow.FactorOf(item, u.Id) is not null || u.Id == CameInOf(row)?.UnitId)];

    // What a row counts in: its item's factor for its unit, or, a unit its item no longer has (docs/adr/0044), the factor it
    // came in at.
    private decimal? FactorOf(ReceivedLineRow row) =>
        row.Factor ?? (row is { Item: { } item, Unit: { } unit } && CameInOf(row) is { } came && (came.ItemId, came.UnitId) == (item.Id, unit.Id)
            ? came.UomFactor
            : null);

    // The row as it came in, while it's still of that item.
    private ReceivedLineDetail? CameInOf(ReceivedLineRow row) =>
        row.Id == 0 ? null : (_savedStock?.Received ?? []).FirstOrDefault(l => l.Id == row.Id && l.ItemId == row.Item?.Id);

    /// <summary>What a row comes to in its item's standard unit, its quantity's tooltip: "50 kg".</summary>
    public string ReceiveStandardTextOf(ReceivedLineRow row) =>
        row is { Quantity: { } quantity, Item: { } item } && FactorOf(row) is { } factor
            ? $"{UnitConversionRules.ToStandard(quantity, factor).ToString("#,0.####", CultureInfo.CurrentCulture)} {UnitText(item.StandardUnitId)}"
            : string.Empty;

    /// <summary>A received row's item, what came in its unit, and where it went, as its slip shows them.</summary>
    public static (string Item, string Quantity, string Place) ReceivedTextOf(ReceivedLineRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        var place = row.Location?.Name ?? "?";
        return (
            row.Item?.Name ?? "?",
            $"{(row.Quantity ?? 0m).ToString("#,0.####", CultureInfo.CurrentCulture)} {row.Unit?.Abbreviation}",
            row.Sublocation.Length == 0 ? place : $"{place} · {row.Sublocation}");
    }

    private string UnitText(int unitId) => Choices.Units.FirstOrDefault(u => u.Id == unitId)?.Abbreviation ?? string.Empty;

    // Receive Everything asks first, once each row it would add can be saved: an item that expires and has no shelf life to
    // suggest when is received on the Receive tab instead, where its lot's expiry is typed.
    private Task ReceiveEverythingAskedAsync()
    {
        var rows = EverythingRows();
        if (rows.FirstOrDefault(r => r is { Item.TracksExpiry: true, ExpiryDate: null } && BringsStock(r))?.Item is { } undated)
        {
            (SuccessMessage, ErrorMessage) = (null, $"{undated.Name} expires, and has no shelf life to suggest when: receive it on the Receive tab, typing its lot's expiry.");
            return Task.CompletedTask;
        }

        return RunWithConfirmationAsync(
            $"Receive everything still to come of {Number} into stock today, as ordered, and complete it?",
            () => ReceiveEverythingAsync(rows));
    }

    // A row for all that's still to come of each line, dated today, as Receive Everything saves them.
    private List<ReceivedLineRow> EverythingRows() =>
        [.. PurchaseOrderReceivingRules.ToFill(Ordered(), TypedOf(ReceiveLines)).Select(fill =>
        {
            var row = new ReceivedLineRow { ReceivedOn = _view.Today, Reference = LastReference() };
            FillReceiveRow(row, fill.LineId, fill.Quantity);
            return row;
        })];

    // Receive Everything: its rows added to the tab and saved with it, completing the order. A save refused takes them back
    // off, so the tab never claims goods that aren't in stock.
    private async Task ReceiveEverythingAsync(List<ReceivedLineRow> rows)
    {
        AsUndoStep(() =>
        {
            foreach (var row in rows)
            {
                ReceiveLines.Add(WatchedReceive(row));
            }
        });
        await SaveStockAsync(completes: true);
        if (PurchaseOrderRules.IsCompleted(Status))
        {
            SuccessMessage = $"Everything on {Number} came, and it's completed.";
        }
        else if (ReceiveChanged)
        {
            TryUndo();
        }
    }

    private void InitReceive()
    {
        WatchForSave(ReceiveLines);
        AutoFillCommand = ScreenCommand.Of(() => AsUndoStep(AutoFill), () => CanReceive);
        RemoveReceiveLineCommand = ScreenCommand.Of(() => ReceiveLines.Remove(SelectedReceiveLine!), () => SelectedReceiveLine is not null && CanReceive);
        ReceiveEverythingCommand = new ScreenCommand(ReceiveEverythingAskedAsync, () => CanReceive && CanEdit && !OrderChanged && !AllIn);
    }

    private ReceivedLineRow WatchedReceive(ReceivedLineRow row, bool started = true)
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

    // A row first typed into takes the day and the DR of the row above it, or today, unless that's what was typed.
    private void StartReceiveRow(ReceivedLineRow row, string? typed)
    {
        var at = ReceiveLines.IndexOf(row);
        var above = (at < 0 ? ReceiveLines : ReceiveLines.Take(at)).LastOrDefault(l => l != row && !l.IsBlank);
        if (typed != nameof(ReceivedLineRow.ReceivedOn) && row.ReceivedOn is null)
        {
            row.ReceivedOn = above?.ReceivedOn ?? _view.Today;
        }

        if (typed != nameof(ReceivedLineRow.Reference) && row.Reference.Length == 0 && above is not null)
        {
            row.Reference = above.Reference;
        }
    }

    // An order line picked starts the row with its item and unit, what's still to come of it, where it's put away and its
    // expiry, as the user's own step.
    private void OnReceiveLineChanged(ReceivedLineRow row, PropertyChangedEventArgs e)
    {
        if (!IsBusyApplying && !_fillingReceive && e.PropertyName == nameof(ReceivedLineRow.OrderLineId) && row.OrderLineId is { } lineId)
        {
            FillReceiveRow(row, lineId, LeftOf(lineId, row));
        }

        History.RefreshDirty();
    }

    // The day and the DR a new row starts with: the row above's, or today and none.
    private DateOnly LastReceivedOn() => ReceiveLines.LastOrDefault(l => !l.IsBlank)?.ReceivedOn ?? _view.Today;

    private string LastReference() => ReceiveLines.LastOrDefault(l => !l.IsBlank)?.Reference ?? string.Empty;

    // Whether everything ordered has come, as last saved: an open order reads All received until it's completed.
    private bool AllIn => _saved?.Lines.All(l => PurchaseOrderRules.Remaining(l.StandardQuantity, l.ReceivedStandardQuantity) == 0m) ?? false;

    // What's still to come of an order line, in its own unit, less what the tab's other rows say came of it.
    private decimal LeftOf(int lineId, ReceivedLineRow? besides) =>
        PurchaseOrderReceivingRules.ToFill(Ordered(), TypedOf(ReceiveLines.Where(r => r != besides))).FirstOrDefault(f => f.LineId == lineId).Quantity;

    // What's still to come of an order line, in standard units, less what the tab's other rows say came of it.
    private decimal StandardLeftOf(int lineId, ReceivedLineRow besides) =>
        Ordered().FirstOrDefault(l => l.LineId == lineId).Remaining
        - TypedOf(ReceiveLines.Where(r => r != besides)).Where(t => t.Item1 == lineId).Sum(t => t.Item2);

    // Each order line and all that was ordered on it, in standard units: the tab's own rows say what of it has come, so what
    // the order last saved as received isn't counted again.
    private IEnumerable<OrderLineToCome> Ordered() =>
        (_saved?.Lines ?? []).Select(l => new OrderLineToCome(l.Id, l.StandardQuantity, l.UomFactor));

    private IEnumerable<(int, decimal)> TypedOf(IEnumerable<ReceivedLineRow> rows) =>
        rows.Select(r => (Row: r, Factor: FactorOf(r)))
            .Where(x => x.Row.OrderLineId is not null && x.Row.Quantity is not null && x.Factor is not null)
            .Select(x => (x.Row.OrderLineId!.Value, UnitConversionRules.ToStandard(x.Row.Quantity!.Value, x.Factor!.Value)));

    // Save's warning of what's over what was ordered: "More than was ordered: 1 sk of Flour (line 1). ".
    private string OverText(IEnumerable<(int, decimal)> typed)
    {
        var over = PurchaseOrderReceivingRules.Over(Ordered(), typed)
            .Select(o => (Over: o, Line: Lines.FirstOrDefault(l => l.LineId == o.LineId)))
            .Select(x => $"{x.Over.Quantity.ToString("#,0.####", CultureInfo.CurrentCulture)} {x.Line?.Unit?.Abbreviation} of {x.Line?.Item?.Name} (line {Lines.IndexOf(x.Line!) + 1})")
            .ToList();
        return over.Count == 0 ? string.Empty : $"More than was ordered: {string.Join(", ", over)}. ";
    }

    private void AutoFill()
    {
        foreach (var (lineId, quantity) in PurchaseOrderReceivingRules.ToFill(Ordered(), TypedOf(ReceiveLines)))
        {
            var row = WatchedReceive(new ReceivedLineRow { ReceivedOn = LastReceivedOn(), Reference = LastReference() });
            FillReceiveRow(row, lineId, quantity);
            ReceiveLines.Add(row);
        }
    }

    private void FillReceiveRow(ReceivedLineRow row, int lineId, decimal quantity)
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
            if (line.Unit is { } unit && ReceivedLineRow.FactorOf(item, unit.Id) is null && SavedFactorOf(line, item, unit.Id) is not null)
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
            var stocks = BringsStock(row);
            row.Sublocation = stocks ? SublocationAt(row) : string.Empty;
            row.ExpiryDate = stocks && item.TracksExpiry ? StockRules.SuggestedExpiry(row.ReceivedOn ?? _view.Today, item.ShelfLifeDays) : null;
        }
        finally
        {
            _fillingReceive = false;
        }
    }

    // Where a row starts at its location: its item's own sublocation there, or none.
    private static string SublocationAt(ReceivedLineRow row) =>
        row.Item is { } item && row.Location?.Id == item.DefaultLocationId ? item.DefaultSublocation : string.Empty;

    private PurchaseOrderReceiveSnapshot? CaptureReceive() => ShowsReceiveTab ? new([.. ReceiveLines.Select(l => l.ToSnapshot())]) : null;

    // What came in on the order, as last saved.
    private static PurchaseOrderReceiveSnapshot? ReceiveSnapshotOf(PurchaseOrderDetail detail, PurchaseOrderStock? stock) =>
        stock is { } came
            ? new([.. came.Received.Select(l => new ReceivedLineSnapshot(
                l.Id, l.ItemId, l.UnitId, l.Quantity, l.LotNumber ?? string.Empty, l.ExpiryDate, l.LocationId, l.Sublocation ?? string.Empty, l.Temperature,
                l.PurchaseOrderLineId, l.ReceivedOn, l.Reference ?? string.Empty))])
            : detail.Id != 0 && PurchaseOrderRules.HasBeenPlaced(detail.Status) ? new([]) : null;

    private void ShowReceive(PurchaseOrderReceiveSnapshot? s)
    {
        ReceiveLines.Clear();
        foreach (var line in s?.Lines ?? [])
        {
            ReceiveLines.Add(WatchedReceive(new ReceivedLineRow
            {
                Id = line.Id,
                OrderLineId = line.OrderLineId,
                Item = Choices.Items.FirstOrDefault(i => i.Id == line.ItemId),
                Unit = Choices.Units.FirstOrDefault(u => u.Id == line.UnitId),
                Quantity = line.Quantity,
                LotNumber = line.LotNumber,
                ExpiryDate = line.ExpiryDate,
                Location = Choices.Locations.FirstOrDefault(l => l.Id == line.LocationId),
                Sublocation = line.Sublocation,
                Temperature = line.Temperature,
                ReceivedOn = line.ReceivedOn,
                Reference = line.Reference,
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

    // The tab's rows as Save sends them. A field whose column is left out sends what the row would start with.
    private IReadOnlyList<ReceivedLineDetail> ReceivedPart() =>
        [.. ToSave(ReceiveLines, static l => l.IsBlank).Select(l => new ReceivedLineDetail(
            l.Id, l.OrderLineId ?? 0, l.Item?.Id ?? 0, l.Unit?.Id ?? 0, l.Quantity ?? 0m, LotSent(l), ExpirySent(l), l.Location?.Id ?? 0, SublocationSent(l),
            TemperatureSent(l), l.ReceivedOn ?? _view.Today, Kept(l.Reference)))];

    private static string? Kept(string typed) => string.IsNullOrWhiteSpace(typed) ? null : typed.Trim();
}
