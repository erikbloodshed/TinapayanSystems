using System.Globalization;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.Requisitions;
using TinapayanMMS.Presentation.Returns;
using TinapayanMMS.Presentation.StockControl;
using TinapayanMMS.UseCases.Receiving;
using TinapayanMMS.UseCases.Settings;

namespace TinapayanMMS.Presentation.Printing;

/// <summary>
/// Each form's slip, as the form shows it now, unsaved edits included: its particulars, its lines (blank ones left out)
/// and lines to sign. A form with no number yet prints marked as a draft.
/// </summary>
public static class FormPrintouts
{
    private const string DraftNote = "A draft: it has no number yet.";

    public static Printout Of(PurchaseOrderForm form, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        var lines = form.Lines.Where(l => l.Item is not null).ToList();
        var totals = form.Totals;
        var discounted = totals.Discount != 0m;
        return Form(
            $"Purchase Order {form.Number}", form.Number, printedAt,
            [
                new("Supplier", form.Supplier?.Name ?? ""), new("Supplier's ref.", form.SupplierReference), new("Ordered", Day(form.OrderedOnValue)),
                new("Expected", Day(form.ExpectedOn)), new("Receive into", form.Location?.Name ?? ""), new("Step", form.StatusText),
                new("Raised by", form.RaisedText ?? ""), new("Approved", form.ApprovedText ?? ""), new("Remarks", form.Remarks),
            ],
            new PrintedTable(
                null,
                [
                    new("Item"), new("Supplier's code"), new("Quantity", IsNumber: true), new("Unit"), new("Unit Price", IsNumber: true),
                    new("Discount", IsNumber: true), new("VAT"), new("Amount", IsNumber: true),
                ],
                [.. lines.Select(l => Row(
                    l.Item!.Name, form.SupplierCodeOf(l), Quantity(l.Quantity), l.Unit?.Abbreviation, Money(l.UnitPrice), DiscountText(l), l.IsTaxable ? "Yes" : "No",
                    Money(l.Amount)))])
            {
                Total = ["Total", "", "", "", "", "", "", Money(totals.Total)],
                Note = (discounted ? $"Subtotal {Money(totals.Subtotal)} · Discount {Money(totals.Discount)} · " : $"Subtotal {Money(totals.Subtotal)} · ")
                    + $"{form.TaxText} {Money(totals.Tax)}. Prices are without VAT.",
            },
            ["Prepared by", "Approved by"]);
    }

    // A line's discount as typed: "10%", or the amount off each unit; blank for none.
    private static string DiscountText(PurchaseOrderLineRow line) => line.Discount is not { } off || off == 0m
        ? string.Empty
        : line.IsDiscountPercent ? $"{off.ToString("0.####", CultureInfo.CurrentCulture)}%" : off.ToString("#,0.00##", CultureInfo.CurrentCulture);

    /// <summary>
    /// The slip of a receiving report posted on <paramref name="form"/>'s Receive tab (docs/adr/0027), from its Received
    /// table: what came, each line's lot, place and temperature, and whether it was accepted.
    /// </summary>
    public static Printout OfReceipt(PurchaseOrderForm form, int receiptId, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        var lines = form.Received.Where(l => l.ReceiptId == receiptId).ToList();
        var first = lines.FirstOrDefault();
        return Form(
            $"Receiving Report {first?.Number}", first?.Number ?? "", printedAt,
            [
                new("Supplier", form.Supplier?.Name ?? ""), new("Received", Day(first?.ReceivedOn)), new("Purchase order", form.Number ?? ""),
                new("Reference", first?.Reference ?? ""),
            ],
            new PrintedTable(
                null,
                [new("Item"), new("Quantity", IsNumber: true), new("Lot"), new("Expiry", KeepsToOneLine: true), new("Place"), new("Temp °C", IsNumber: true), new("Accepted")],
                [.. lines.Select(l =>
                {
                    var (item, quantity, place) = form.ReceivedTextOf(l);
                    return Row(item, quantity, l.LotNumber, Day(l.ExpiryDate), place, Quantity(l.Temperature), l.IsRejected ? $"No: {l.RejectReason}" : "Yes");
                })]),
            ["Received by", "Checked by"]);
    }

    /// <summary>The slip of a return to the supplier posted on <paramref name="form"/>'s Return tab, from its Returned table.</summary>
    public static Printout OfReturn(PurchaseOrderForm form, int returnId, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        var lines = form.Returned.Where(l => l.ReturnId == returnId).ToList();
        var first = lines.FirstOrDefault();
        return Form(
            $"Return to Supplier {first?.Number}", first?.Number ?? "", printedAt,
            [
                new("Supplier", form.Supplier?.Name ?? ""), new("Returned", Day(first?.ReturnedOn)), new("Purchase order", form.Number ?? ""),
                new("Why", first?.Reason ?? ""),
            ],
            new PrintedTable(
                null,
                [new("Item"), new("Lot"), new("Place"), new("Quantity", IsNumber: true)],
                [.. lines.Select(l =>
                {
                    var (item, quantity, place) = form.ReturnedTextOf(l);
                    return Row(item, l.LotNumber, place, quantity);
                })]),
            ["Released by", "Received for the supplier by"]);
    }

    public static Printout Of(RequisitionForm form, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        var lines = form.Lines.Where(l => l.Item is not null).ToList();
        List<PrintedColumn> columns = [new("Item"), new("Asked", IsNumber: true)];
        if (form.ShowsApproved)
        {
            columns.Add(new("Approved", IsNumber: true));
        }

        columns.AddRange([new("Unit"), new("Released", IsNumber: true)]);
        return Form(
            $"Material Requisition {form.Number}", form.Number, printedAt,
            [
                new("Department", form.Department?.Name ?? ""), new("Asked", Day(form.RequestedOnValue)), new("Needed", Day(form.NeededOnValue)),
                new("Issued from", form.IssueFrom?.Name ?? ""), new("Step", form.StatusText), new("Requested by", form.RaisedText ?? ""),
                new("Approved", form.ApprovedText ?? ""), new("Remarks", form.Remarks),
            ],
            new PrintedTable(
                null,
                columns,
                [.. lines.Select(l => (IReadOnlyList<string>)
                [
                    l.Item!.Name, Quantity(l.Quantity), .. form.ShowsApproved ? [Quantity(l.ApprovedQuantity)] : Array.Empty<string>(),
                    l.Unit?.Abbreviation ?? "", Quantity(l.Released),
                ])]),
            ["Requested by", "Approved by", "Received by"]);
    }

    public static Printout Of(StoresReturnForm form, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        return Form(
            $"Return to Stores {form.Number}", form.Number, printedAt,
            [new("Department", form.Department?.Name ?? ""), new("Returned", Day(form.ReturnedOnValue)), new("Posted", form.PostedText ?? ""), new("Remarks", form.Remarks)],
            new PrintedTable(
                null,
                [new("Released on"), new("Item"), new("Lot"), new("Place"), new("Quantity", IsNumber: true), new("Unit")],
                [.. form.Lines.Where(l => l.Released is not null).Select(l =>
                {
                    var item = form.Choices.Items.FirstOrDefault(i => i.Id == l.Released!.ItemId);
                    return Row(
                        l.Released!.ReleaseNumber, item?.Name, l.Released.LotNumber, Place(l.Released.Location, l.Released.Sublocation), Quantity(l.Quantity),
                        UnitOf(item, form.Choices.Units));
                })]),
            ["Returned by", "Received by"]);
    }

    public static Printout Of(StockAdjustmentForm form, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        var lines = form.Lines.Where(l => l.Item is not null).ToList();
        var units = form.Choices.Units;
        var table = form.IsWastage
            ? new PrintedTable(
                null,
                [new("Item"), new("Lot"), new("Place"), new("Wasted", IsNumber: true), new("Unit"), new("Why")],
                [.. lines.Select(l => Row(l.Item!.Name, l.Lot?.LotNumber, LotPlace(l.Lot), Quantity(l.Wasted), UnitOf(l.Item, units), l.Reason?.ToString()))])
            : new PrintedTable(
                null,
                [new("Item"), new("Lot"), new("Place"), new("On Hand", IsNumber: true), new("Difference", IsNumber: true), new("New Qty", IsNumber: true), new("Unit")],
                [.. lines.Select(l => Row(
                    l.Item!.Name, l.Lot?.LotNumber ?? $"{l.LotNumber} (new)", l.Lot is { } lot ? LotPlace(lot) : Place(l.Location?.Name, l.Sublocation),
                    Quantity(l.OnHand), Quantity(l.Change), Quantity(l.After), UnitOf(l.Item, units)))]);
        return Form(
            $"{(form.IsWastage ? "Wastage Report" : "Stock Adjustment")} {form.Number}", form.Number, printedAt,
            [
                new(form.IsWastage ? "Wasted" : "Adjusted", Day(form.AdjustedOnValue)), new("Step", form.StatusText), new("Raised by", form.RaisedText ?? ""),
                new("Decided", form.DecidedText ?? ""), new("Remarks", form.Remarks),
            ],
            table,
            ["Prepared by", "Approved by"]);
    }

    /// <summary>A count sheet; <paramref name="blind"/> leaves out what the system holds, so the counters count without it.</summary>
    public static Printout Of(CountSheetForm form, bool blind, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        List<PrintedColumn> columns = [new("Item"), new("Lot"), new("Expiry", KeepsToOneLine: true), new("Place")];
        if (!blind)
        {
            columns.Add(new("Expected", IsNumber: true));
        }

        columns.AddRange([new("Counted", IsNumber: true), .. blind ? Array.Empty<PrintedColumn>() : [new("Difference", IsNumber: true)], new("Unit")]);
        return Form(
            $"Count Sheet {form.Number}{(blind ? " (blind)" : "")}", form.Number, printedAt,
            [new("Counted", Day(form.CountedOnValue)), new("Step", form.StatusText), new("Started", form.StartedText ?? ""), new("Completed", form.CompletedText ?? "")],
            new PrintedTable(
                null,
                columns,
                [.. form.Lines.Select(l => (IReadOnlyList<string>)
                [
                    l.Item?.Name ?? "", l.Lot.LotNumber, Day(l.Lot.ExpiryDate), LotPlace(l.Lot),
                    .. blind ? [""] : new[] { Quantity(l.Snapshot), Quantity(l.Counted), Quantity(l.Difference) },
                    UnitOf(l.Item, form.Choices.Units),
                ])]),
            ["Counted by", "Checked by"]);
    }

    public static Printout Of(StockTransferForm form, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        return Form(
            $"Stock Transfer {form.Number}", form.Number, printedAt,
            [new("Transferred", Day(form.TransferredOnValue)), new("Posted", form.PostedText ?? ""), new("Remarks", form.Remarks)],
            new PrintedTable(
                null,
                [new("Item"), new("Lot"), new("From"), new("To"), new("Quantity", IsNumber: true), new("Unit")],
                [.. form.Lines.Where(l => l.Item is not null).Select(l => Row(
                    l.Item!.Name, l.Lot?.LotNumber, LotPlace(l.Lot), Place(l.To?.Name, l.ToSublocation), Quantity(l.Quantity), UnitOf(l.Item, form.Choices.Units)))]),
            ["Released by", "Received by"]);
    }

    private static Printout Form(string title, string? number, DateTime printedAt, IReadOnlyList<PrintedField> fields, PrintedTable table, IReadOnlyList<string> signatures) =>
        new(title.TrimEnd(), [], [.. fields.Where(f => f.Value.Length > 0)], [table], signatures, printedAt) { DraftNote = number is null ? DraftNote : null };

    private static IReadOnlyList<string> Row(params string?[] cells) => [.. cells.Select(c => c ?? "")];

    private static PrintedTable LotTable(IEnumerable<(ReceivingItemChoice Item, LotAtPlace? Lot, decimal? Quantity)> lines, IReadOnlyList<UnitOfMeasureDetail> units) => new(
        null,
        [new("Item"), new("Lot"), new("Expiry", KeepsToOneLine: true), new("Place"), new("Quantity", IsNumber: true), new("Unit")],
        [.. lines.Select(l => Row(l.Item.Name, l.Lot?.LotNumber, Day(l.Lot?.ExpiryDate), LotPlace(l.Lot), Quantity(l.Quantity), UnitOf(l.Item, units)))]);

    private static string UnitOf(ReceivingItemChoice? item, IReadOnlyList<UnitOfMeasureDetail> units) =>
        item is null ? "" : units.FirstOrDefault(u => u.Id == item.StandardUnitId)?.Abbreviation ?? "";

    private static string LotPlace(LotAtPlace? lot) => lot is null ? "" : Place(lot.Location, lot.Sublocation);

    private static string Place(string? location, string? sublocation) =>
        location is null ? "" : string.IsNullOrEmpty(sublocation) ? location : $"{location}/{sublocation}";

    private static string Day(DateOnly? day) => day?.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) ?? "";

    private static string Quantity(decimal? value) => value?.ToString("#,0.####", CultureInfo.CurrentCulture) ?? "";

    private static string Money(decimal? value) => value?.ToString("N2", CultureInfo.CurrentCulture) ?? "";
}
