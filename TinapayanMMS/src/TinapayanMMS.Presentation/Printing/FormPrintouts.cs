using System.Globalization;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.Presentation.MaterialTransfers;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.StockControl;
using TinapayanMMS.Presentation.StockReturns;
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
                new("Supplier", form.Supplier?.Name ?? ""), new("Ordered", Day(form.OrderedOnValue)),
                new("Expected", Day(form.ExpectedOn)), new("Step", form.StatusText),
                new("Raised by", form.RaisedText ?? ""), new("Remarks", form.Remarks),
            ],
            new PrintedTable(
                null,
                [
                    new("Item"), new("Quantity", IsNumber: true), new("Unit"), new("Unit Price", IsNumber: true),
                    new("Discount", IsNumber: true), new("Amount", IsNumber: true),
                ],
                [.. lines.Select(l => Row(
                    l.Item!.Name, Quantity(l.Quantity), l.Unit?.Abbreviation, Money(l.UnitPrice), DiscountText(l), Money(l.Amount)))])
            {
                Total = ["Total", "", "", "", "", Money(totals.Total)],
                Note = (discounted ? $"Subtotal {Money(totals.Subtotal)} · Discount {Money(totals.Discount)} · " : $"Subtotal {Money(totals.Subtotal)} · ")
                    + $"{form.TaxText} {Money(totals.Tax)}. {PricesNote(form)}",
            },
            ["Prepared by", "Approved by"]);
    }

    // What the lines' prices are, under the totals (docs/adr/0051).
    private static string PricesNote(PurchaseOrderForm form) => form.VatType switch
    {
        VatType.Inclusive => "Prices include VAT.",
        VatType.Exclusive => "Prices are without VAT.",
        _ => "No VAT is charged.",
    };

    // A line's discount as typed: "10%", or the amount off each unit; blank for none.
    private static string DiscountText(PurchaseOrderLineRow line) => line.Discount is not { } off || off == 0m
        ? string.Empty
        : line.IsDiscountPercent ? $"{off.ToString("0.####", CultureInfo.CurrentCulture)}%" : off.ToString("#,0.00##", CultureInfo.CurrentCulture);

    /// <summary>
    /// The slip of a delivery on <paramref name="form"/>'s Receive tab (docs/adr/0045): its rows of one day, with the order's
    /// number, the supplier's DR, and each row's place. The order has no receiving report to print.
    /// </summary>
    public static Printout OfReceipt(PurchaseOrderForm form, DateOnly day, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        // Only rows in stock are printed: a day's link shows while the tab is saved as it stands (ReceivedDays).
        var lines = form.ReceiveLines.Where(l => l.Id != 0 && l.ReceivedOn == day).ToList();
        return Form(
            $"Goods Received on {form.Number}", form.Number ?? "", printedAt,
            [
                new("Supplier", form.Supplier?.Name ?? ""), new("Received", Day(day)), new("Purchase order", form.Number ?? ""),
                new("Delivery receipt", string.Join(", ", lines.Select(l => l.Reference).Where(r => r.Length > 0).Distinct())),
            ],
            new PrintedTable(
                null,
                [new("Item"), new("Quantity", IsNumber: true), new("Place")],
                [.. lines.Select(l =>
                {
                    var (item, quantity, place) = PurchaseOrderForm.ReceivedTextOf(l);
                    return Row(item, quantity, place);
                })]),
            ["Received by", "Checked by"]);
    }

    /// <summary>A material transfer's slip (docs/adr/0050): its rows, each with its place and day, and what has left stock of it.</summary>
    public static Printout Of(MaterialTransferForm form, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        var lines = form.Lines.Where(l => l.Item is not null).ToList();
        var transferred = form.ShowsTransferred;
        return Form(
            $"Material Transfer {form.Number}", form.Number, printedAt,
            [
                new("Department", form.Department?.Name ?? ""), new("Slip No.", form.SlipNumber), new("Date", Day(form.TransferredOnValue)),
                new("Location", form.Location?.Name ?? ""), new("Received by", form.ReceivedBy), new("Status", form.StatusText),
                new("Typed in by", form.RaisedText ?? ""), new("Remarks", form.Remarks),
            ],
            new PrintedTable(
                null,
                [
                    new("Item"), new("Quantity", IsNumber: true), new("Unit"), new("Place"), new("Date"),
                    .. transferred ? [new PrintedColumn("Transferred", IsNumber: true)] : Array.Empty<PrintedColumn>(),
                    new("Unit Cost", IsNumber: true), new("Amount", IsNumber: true),
                ],
                [.. lines.Select(l => Row(
                    [
                        l.Item!.Name, Quantity(l.Quantity), l.Unit?.Abbreviation, l.Place?.Name, Day(l.IssuedOn),
                        .. transferred ? [form.TransferredTextOf(l)] : Array.Empty<string?>(),
                        form.UnitCostOf(l)?.ToString("#,0.00####", CultureInfo.CurrentCulture), Money(form.AmountOf(l)),
                    ]))])
            {
                Total = form.TotalText is { } total ? ["Total", "", "", "", "", .. transferred ? [""] : Array.Empty<string>(), "", total] : null,
                Note = form.UncostedText,
            },
            ["Issued by", "Received by"]);
    }

    /// <summary>A return's slip (docs/adr/0050): what each row takes back, from where, how much, and why.</summary>
    public static Printout Of(StockReturnForm form, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        var toSupplier = form.Direction == Domain.Enums.ReturnDirection.ToSupplier;
        return Form(
            toSupplier ? $"Return to Supplier {form.Number}" : $"Return to Storage {form.Number}", form.Number, printedAt,
            [
                toSupplier ? new("Supplier", form.Supplier?.Name ?? "") : new("Department", form.Department?.Name ?? ""), new("Date", Day(form.ReturnedOnValue)),
                new("Reference", form.Reference), new("Status", form.StatusText), new("Typed in by", form.RaisedText ?? ""), new("Remarks", form.Remarks),
            ],
            new PrintedTable(
                null,
                [new(toSupplier ? "Received" : "Transferred"), new("Quantity", IsNumber: true), new("Unit"), new("Place"), new("Date"), new("Reason")],
                [.. form.Lines.Where(l => !l.IsBlank).Select(l => Row(
                    form.SourceOf(l)?.Name, Quantity(l.Quantity), form.UnitOf(l), Place(l.Location?.Name, l.Sublocation), Day(l.ReturnedOn), l.Reason))]),
            toSupplier ? ["Returned by", "Received by the supplier"] : ["Returned by", "Received by"]);
    }

    public static Printout Of(StockAdjustmentForm form, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        var lines = form.Lines.Where(l => l.Item is not null).ToList();
        var units = form.Choices.Units;
        var table = form.IsWastage
            ? new PrintedTable(
                null,
                [new("Item"), new("Place"), new("Wasted", IsNumber: true), new("Unit"), new("Why")],
                [.. lines.Select(l => Row(l.Item!.Name, StockPlace(l.Place), Quantity(l.Wasted), UnitOf(l.Item, units), l.Reason?.ToString()))])
            : new PrintedTable(
                null,
                [new("Item"), new("Place"), new("On Hand", IsNumber: true), new("Difference", IsNumber: true), new("New Qty", IsNumber: true), new("Unit")],
                [.. lines.Select(l => Row(
                    l.Item!.Name, l.Place is { } place ? StockPlace(place) : Place(l.Location?.Name, l.Sublocation),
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

    /// <summary>
    /// A count sheet; <paramref name="blind"/> leaves out what the system holds, so the counters count without it. Where an item is
    /// counted in another unit than its standard one (docs/adr/0060), Counted has its unit beside it, and Loose follows with the
    /// standard one: a line counted in that has a dash there, and nothing to write.
    /// </summary>
    public static Printout Of(CountSheetForm form, bool blind, DateTime printedAt)
    {
        ArgumentNullException.ThrowIfNull(form);
        var hasLoose = form.HasLooseLines;
        List<(PrintedColumn Column, bool IsShown, Func<CountSheetLineRow, string> Value)> columns =
        [
            (new("Item"), true, l => l.Item?.Name ?? ""),
            (new("Place"), true, l => StockPlace(l.Place)),
            (new("Expected", IsNumber: true), !blind, l => Quantity(l.Snapshot)),
            (new("Counted", IsNumber: true), true, l => blind ? "" : Quantity(l.Typed)),
            (new("Unit"), hasLoose, form.CountingUnitOf),
            (new("Loose", IsNumber: true), hasLoose, l => !form.HasLoose(l) ? "—" : blind ? "" : Quantity(l.Loose)),
            (new("Total", IsNumber: true), hasLoose && !blind, l => Quantity(l.Counted)),
            (new("Difference", IsNumber: true), !blind, l => Quantity(l.Difference)),
            (new("Unit"), true, l => form.UnitOf(l.Place.ItemId)),
        ];
        var shown = columns.Where(c => c.IsShown).ToList();
        return Form(
            $"Count Sheet {form.Number}{(blind ? " (blind)" : "")}", form.Number, printedAt,
            [new("Counted", Day(form.CountedOnValue)), new("Step", form.StatusText), new("Started", form.StartedText ?? ""), new("Completed", form.CompletedText ?? "")],
            new PrintedTable(
                null,
                [.. shown.Select(c => c.Column)],
                [.. form.Lines.Select(l => (IReadOnlyList<string>)[.. shown.Select(c => c.Value(l))])]),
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
                [new("Item"), new("From"), new("To"), new("Quantity", IsNumber: true), new("Unit")],
                [.. form.Lines.Where(l => l.Item is not null).Select(l => Row(
                    l.Item!.Name, StockPlace(l.Place), Place(l.To?.Name, l.ToSublocation), Quantity(l.Quantity), UnitOf(l.Item, form.Choices.Units)))]),
            ["Released by", "Received by"]);
    }

    private static Printout Form(string title, string? number, DateTime printedAt, IReadOnlyList<PrintedField> fields, PrintedTable table, IReadOnlyList<string> signatures) =>
        new(title.TrimEnd(), [], [.. fields.Where(f => f.Value.Length > 0)], [table], signatures, printedAt) { DraftNote = number is null ? DraftNote : null };

    private static IReadOnlyList<string> Row(params string?[] cells) => [.. cells.Select(c => c ?? "")];

    private static string UnitOf(ReceivingItemChoice? item, IReadOnlyList<UnitOfMeasureDetail> units) =>
        item is null ? "" : units.FirstOrDefault(u => u.Id == item.StandardUnitId)?.Abbreviation ?? "";

    private static string StockPlace(StockAtPlace? place) => place is null ? "" : place.Place;

    private static string Place(string? location, string? sublocation) =>
        location is null ? "" : string.IsNullOrEmpty(sublocation) ? location : $"{location}/{sublocation}";

    private static string Day(DateOnly? day) => day?.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) ?? "";

    private static string Quantity(decimal? value) => value?.ToString("#,0.####", CultureInfo.CurrentCulture) ?? "";

    private static string Money(decimal? value) => value?.ToString("N2", CultureInfo.CurrentCulture) ?? "";
}
