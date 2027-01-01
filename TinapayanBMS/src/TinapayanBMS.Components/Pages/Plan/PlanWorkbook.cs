using Tinapayan.Shared.Components.Controls;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.Presentation.Plan;

namespace TinapayanBMS.Components.Pages.Plan;

/// <summary>
/// The Plan view's Excel workbooks, as its tables show them: a plan (what to make, the mixing sheet with each mix's
/// ingredients folded under it, and the purchase requisition), and Production Results. As the WPF app's ExcelExport wrote
/// them.
/// </summary>
public static class PlanWorkbook
{
    public static byte[] Plan(PlanForm form) => Plan(form.Lines, form.Sheet, form.Requisition);

    public static byte[] Plan(IEnumerable<PlanLineRow> lines, IReadOnlyList<SheetRow> mixes, IReadOnlyList<RequisitionRow> requisitionRows)
    {
        var plan = ExcelSheet.Of("Plan", lines,
            new ExcelColumn<PlanLineRow>("Product", l => l.ProductName),
            new("Units", l => l.Units, ExcelWorkbook.Whole),
            new("Pieces", l => l.PiecesText),
            new("Made", l => l.MadeUnits, ExcelWorkbook.Whole),
            new("Excess", l => l.LeftoverUnits, ExcelWorkbook.Whole),
            new("Sales", l => l.Sales, ExcelWorkbook.Money),
            new("Profit", l => l.Profit, ExcelWorkbook.Money));

        // A mix's row, then its ingredients under it, a row each, which Excel folds away.
        List<object?[]> rows = [];
        HashSet<int> details = [];
        foreach (var mix in mixes)
        {
            rows.Add([new ExcelCell(mix.Name, Bold: true), mix.For, mix.BatchesText, null, mix.Grams, mix.Spare]);
            foreach (var ingredient in mix.Ingredients)
            {
                details.Add(rows.Count);
                rows.Add(["   " + ingredient.Name, null, null, ingredient.PerBatch, ingredient.Grams, null]);
            }
        }

        var sheet = new ExcelSheet("Mixing Sheet", ["Mix", "For", "Batches", "Per Batch (g)", "Total (g)", "Spare"], [null, null, null, ExcelWorkbook.OneDecimal, ExcelWorkbook.OneDecimal, null], rows)
        {
            DetailRows = details,
        };
        var requisition = ExcelSheet.Of("Purchase Requisition", requisitionRows,
            new ExcelColumn<RequisitionRow>("Raw Material", r => r.Name),
            new("Type", r => r.Type),
            new("Needed", r => r.Needed, ExcelWorkbook.OneDecimal),
            new("Unit", r => r.Unit),
            new("Purchase", r => r.Buy, ExcelWorkbook.Whole),
            new("Purchase Unit", r => r.BuyUnit),
            new("Cost", r => r.Cost, ExcelWorkbook.Money),
            new("Purchase Cost", r => r.BuyCost, ExcelWorkbook.Money));
        return ExcelWorkbook.Build(plan, sheet, requisition);
    }

    public static byte[] Results(IReadOnlyList<ProductionResultRow> results) => ExcelWorkbook.Build(ExcelSheet.Of("Production Results", results,
        new ExcelColumn<ProductionResultRow>("Category", r => r.Category),
        new("Plans", r => r.Plans, ExcelWorkbook.Whole),
        new("Planned", r => r.PlannedPieces, ExcelWorkbook.Whole),
        new("Made", r => r.MadePieces, ExcelWorkbook.Whole),
        new("Shortage %", r => r.ShortPercent, ExcelWorkbook.OneDecimal),
        new("Excess", r => r.LeftoverPieces, ExcelWorkbook.Whole),
        new("Excess %", r => r.LeftoverPercent, ExcelWorkbook.OneDecimal),
        new("Wastage %", r => r.WastagePercent, ExcelWorkbook.OneDecimal),
        new("Note", r => r.Note)));
}
