using TinapayanMMS.Presentation.Printing;
using TinapayanMMS.Presentation.Purchasing;
using TinapayanMMS.Presentation.MaterialTransfers;
using TinapayanMMS.Presentation.StockReturns;
using TinapayanMMS.Presentation.StockControl;

namespace TinapayanMMS.Components.Printing;

/// <summary>What a form's Print offers, as its button and the Vim keys' <c>:print</c> open the Print dialog on.</summary>
public static class FormPrints
{
    /// <summary>The form's slip, or a count sheet's two ways (blind first); empty for what has none, as Items' record.</summary>
    public static IReadOnlyList<PrintChoice> Of(object? form, DateTime printedAt) => form switch
    {
        CountSheetForm sheet =>
        [
            new("Blind, for counting", FormPrintouts.Of(sheet, blind: true, printedAt)),
            new("With expected quantities", FormPrintouts.Of(sheet, blind: false, printedAt)),
        ],
        PurchaseOrderForm order => One(FormPrintouts.Of(order, printedAt)),
        MaterialTransferForm materialTransfer => One(FormPrintouts.Of(materialTransfer, printedAt)),
        StockReturnForm stockReturn => One(FormPrintouts.Of(stockReturn, printedAt)),
        StockAdjustmentForm adjustment => One(FormPrintouts.Of(adjustment, printedAt)),
        StockTransferForm transfer => One(FormPrintouts.Of(transfer, printedAt)),
        _ => [],
    };

    private static IReadOnlyList<PrintChoice> One(Printout printout) => [new(printout.Title, printout)];
}
