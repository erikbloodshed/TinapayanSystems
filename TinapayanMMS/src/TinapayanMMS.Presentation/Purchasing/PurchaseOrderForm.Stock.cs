using System.Globalization;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Presentation.Shared;
using TinapayanMMS.UseCases.Purchasing;

namespace TinapayanMMS.Presentation.Purchasing;

/// <summary>
/// What came in on a purchase order, as its Receive tab keeps it (docs/adr/0045): Save settles the tab with stock. What goes
/// back to the supplier is on a return of its own (docs/adr/0050), which counts on the order's lines.
/// </summary>
public sealed partial class PurchaseOrderForm
{
    // The tab as last read, to tell what's been typed on it since.
    private PurchaseOrderStock? _savedStock;

    // Whether an administrator may delete it (docs/adr/0045): nothing came in on it.
    private bool NothingHasCome =>
        AreDetailsReady && _saved is { } saved && saved.Lines.All(l => l.ReceivedStandardQuantity == 0m)
        && (!PurchaseOrderRules.HasBeenPlaced(saved.Status) || _savedStock is { Received.Count: 0 });

    /// <summary>Whether the signed-in user is an administrator, who sees Delete at every step (docs/adr/0027).</summary>
    public bool IsAdministrator => _user.IsAdministrator;

    /// <summary>What a Delete sends: the order as this form opened it, so one saved since is refused.</summary>
    internal PurchaseOrderStep DeleteStep => new(EditingId, SavedVersionToSend);

    // What of an order line went back on returns to the supplier, in its own unit: ", 1 back".
    private string BackTextOf(PurchaseOrderLineRow row, decimal factor) =>
        row.LineId != 0 && _saved?.Lines.FirstOrDefault(l => l.Id == row.LineId) is { ReturnedStandardQuantity: > 0m and var back }
            ? $", {(back / factor).ToString("#,0.####", CultureInfo.CurrentCulture)} back"
            : string.Empty;

    private void TakeStock(PurchaseOrderStock? stock) => _savedStock = stock;

    // What was typed on the Receive tab, put back once the order's own save has read it again, still to save.
    private void KeepTyped(PurchaseOrderReceiveSnapshot? receive)
    {
        if (receive is not null && CanReceive)
        {
            ApplyRestore(() => ShowReceive(receive));
        }

        History.RefreshDirty();
    }

    // Whether the Receive tab's lines have been typed on since they were last read or saved.
    private bool ReceiveChanged => _saved is { } saved && ReceiveSnapshotOf(saved, _savedStock) is { } was && CaptureReceive() is { } now && !now.SavesSameAs(was);

    // The tab as typed, sent only while it can be changed.
    private PurchaseOrderStockRequest StockRequest(bool completes = false) => new(EditingId, CanReceive ? ReceivedPart() : null, SavedVersionToSend, completes);

    // Save settles the tab with stock (docs/adr/0045), warning first of what comes to more than was ordered.
    private async Task SaveStockAsync(bool completes = false)
    {
        var over = CanReceive && !completes ? OverText(TypedOf(ReceiveLines.ToSave(static l => l.IsBlank))) ?? string.Empty : string.Empty;
        if (over.Length > 0)
        {
            await RunWithConfirmationAsync($"{over}Save it into stock?", () => SendStockAsync(completes));
            return;
        }

        await RunSafelyAsync(() => SendStockAsync(completes));
    }

    private async Task SendStockAsync(bool completes)
    {
        await _stock.SaveAsync(StockRequest(completes), CancellationToken.None);
        await ShowSavedAsync(EditingId);
        SuccessMessage = $"{Number} receipts saved.";
    }
}
