using System.Globalization;
using TinapayanBMS.ApplicationCore.Rms;

namespace TinapayanBMS.ApplicationCore.Planning;

/// <summary>
/// Puts a production plan together from the copy, copied from TinapayanRMS's ProductionPlanBuilder (2026-10-31) without
/// its purchase requisition and costs: the products' recipes handed to ProductionPlanRules.Plan, and its mixes and made
/// ingredients named as RMS's Mixing Sheet names them. Nothing is read here.
/// </summary>
public static class PlanSheetBuilder
{
    /// <param name="orders">Each product to make, by id, and how many of its sellable units.</param>
    /// <param name="halfBatches">Each mix is rounded up to half batches rather than whole ones.</param>
    public static PlanSheet Build(IReadOnlyList<(int ProductId, decimal Units)> orders, PlanningData data, bool halfBatches = false)
    {
        if (orders.Count == 0)
        {
            return PlanSheet.Empty;
        }

        var plan = ProductionPlanRules.Plan(orders, data.Recipes, data.Ingredients, data.Boms, halfBatches);
        string NameOf(int id) => data.NameOf(id);
        List<SheetLine> LinesOf(IEnumerable<(int IngredientId, decimal Grams)> lines) =>
            [.. lines.Select(l => new SheetLine(l.IngredientId, NameOf(l.IngredientId), l.Grams))];

        List<SheetMix> mixes =
        [
            .. plan.Mixes
                .Select(mix => new SheetMix(
                    mix.SubAssemblyId,
                    MixName(mix, data.Products, NameOf),
                    SectionOf(mix, data.Products).RoleName,
                    ForText(mix.Uses, data.Products),
                    mix.Batches,
                    mix.BatchWeight,
                    SpareText(mix, data.Products),
                    LinesOf(mix.Lines),
                    [.. mix.Uses.Select(u => u.ProductId).Distinct()]))
                .OrderBy(mix => mix.Name, StringComparer.CurrentCultureIgnoreCase),
        ];
        List<SheetPrepared> prepared =
        [
            .. plan.Prepared
                .Select(p => new SheetPrepared(
                    p.Key,
                    data.MadeFrom.TryGetValue(p.Key, out var subAssemblyId) ? subAssemblyId : null,
                    NameOf(p.Key),
                    p.Value,
                    LinesOf(plan.PreparedLines.GetValueOrDefault(p.Key, []))))
                .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase),
        ];

        List<RequisitionRow> requisition =
        [
            .. plan.Purchases
                .Where(p => p.Value > 0m)
                .Select(p => RequisitionRowOf(p.Key, p.Value, data.Materials.GetValueOrDefault(p.Key), data.NameOf(p.Key)))
                .OrderBy(row => row.Type == "Packaging")
                .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase),
        ];

        return new PlanSheet(
            mixes,
            prepared,
            [.. plan.Issues.Select(issue => NoteOf(issue, data.Products, NameOf)).Distinct()],
            SpareUsesOf(orders, plan, data, halfBatches),
            requisition,
            requisition.Sum(row => row.Cost ?? 0m),
            requisition.Sum(row => row.BuyCost ?? 0m));
    }

    /// <summary>
    /// What the kitchen calls a mix: a linked sub-assembly's own name ("Sweet Dough"), or a product's own section by the
    /// product and its tab ("Ube Roll Filling"); with the add-ins that make it a mix of its own ("Sweet Dough + Ube Flavour").
    /// </summary>
    public static string MixName(PlannedMix mix, IReadOnlyDictionary<int, PlanProduct> products, Func<int, string> nameOf)
    {
        var section = SectionOf(mix, products);
        var name = section.LinkedName ?? $"{products[mix.Uses[0].ProductId].Name} {section.SectionName}";
        return mix.AddIns.Count == 0 ? name : $"{name} + {string.Join(", ", mix.AddIns.Select(a => nameOf(a.IngredientId)))}";
    }

    /// <summary>"Ube Roll 40 pcs, Cheese Roll 60 pcs": each product the mix is for, and the pieces it takes from it.</summary>
    public static string ForText(IReadOnlyList<PlannedUse> uses, IReadOnlyDictionary<int, PlanProduct> products) =>
        string.Join(", ", uses
            .GroupBy(u => u.ProductId)
            .Select(g => string.Create(CultureInfo.CurrentCulture, $"{products[g.Key].Name} {g.Sum(u => u.Pieces):#,0.##} pcs")));

    /// <summary>What the screen's notes say of something the plan couldn't work out.</summary>
    public static string NoteOf(PlanIssue issue, IReadOnlyDictionary<int, PlanProduct> products, Func<int, string> nameOf)
    {
        string? ProductName(int productId) => products.GetValueOrDefault(productId)?.Name;

        string SectionName(int productId, int subAssemblyId) =>
            products.GetValueOrDefault(productId)?.Sections.FirstOrDefault(s => s.SubAssemblyId == subAssemblyId)?.SectionName ?? "a sub-assembly";

        return issue switch
        {
            PlanIssue.NoPieceSize(var productId, var subAssemblyId) =>
                $"{ProductName(productId)}: its {SectionName(productId, subAssemblyId)} has no weight per piece or yield yet, so it is not planned.",
            PlanIssue.NoLines(var productId, var subAssemblyId) =>
                $"{ProductName(productId)}: its {SectionName(productId, subAssemblyId)} has no ingredients yet, so it is not planned.",
            PlanIssue.HoldsItself(var productId) => $"{ProductName(productId)} holds itself through the products in it, so they are not all planned.",
            PlanIssue.MissingProduct => "A product in the plan no longer exists, so it is not planned.",
            PlanIssue.MadeWithoutBom(var ingredientId) => $"{nameOf(ingredientId)} is made, but has no ingredients listed, so it is not prepared: it is weighed as it is.",
            PlanIssue.BrokenLink(var ingredientId) => $"{nameOf(ingredientId)} is not linked to what it is cut from, so it is weighed as it is.",
        };
    }

    /// <summary>
    /// What each line sells for and earns, and the plan's totals (RMS's PlanLineRow.SalesFigures and ShowSales): a line's units
    /// at its product's Current Price, or the selling price its costing works out when it has none, the profit over its base
    /// cost once VAT is out.
    /// </summary>
    public static PlanMoney MoneyOf(IReadOnlyList<(int ProductId, decimal Units)> lines, PlanningData data)
    {
        List<PlanSales?> sales =
        [
            .. lines.Select(l => data.Products.GetValueOrDefault(l.ProductId)?.Costing is { } costing && l.Units > 0m
                ? ProductionPlanRules.SalesOf(l.Units, costing.CurrentPrice ?? costing.SellingPrice, costing.VatPercent, costing.BaseCost)
                : null),
        ];
        var figures = sales.OfType<PlanSales>().ToList();
        var profit = figures.Sum(f => f.Profit);
        var beforeVat = figures.Sum(f => f.SalesBeforeVat);
        var unpriced = lines
            .Where((l, i) => sales[i] is not null && data.Products[l.ProductId].Costing is { CurrentPrice: null })
            .Select(l => data.Products[l.ProductId].Name)
            .Distinct()
            .ToList();
        return new PlanMoney(
            sales,
            figures.Sum(f => f.Sales),
            profit,
            beforeVat == 0m ? 0m : profit / beforeVat * 100m,
            unpriced.Count == 0
                ? null
                : $"No Current Price for {string.Join(", ", unpriced)}, so {(unpriced.Count == 1 ? "its sales are" : "their sales are")} at the selling price its costing works out.");
    }

    /// <summary>The section of the mix's first product it's made from: what names it and gives its role.</summary>
    private static PlanSectionName SectionOf(PlannedMix mix, IReadOnlyDictionary<int, PlanProduct> products) =>
        products[mix.Uses[0].ProductId].Sections.First(s => s.SubAssemblyId == mix.SubAssemblyId);

    /// <summary>"30 pcs" for a mix for one product, "Ube Roll 30 pcs or Cheese Roll 25 pcs" for one shared; blank with nothing spare.</summary>
    private static string SpareText(PlannedMix mix, IReadOnlyDictionary<int, PlanProduct> products)
    {
        var spare = mix.Uses
            .Select(u => u.ProductId)
            .Distinct()
            .Select(id => (Id: id, Pieces: ProductionPlanRules.SparePieces(mix, id)))
            .Where(s => s.Pieces > 0m)
            .ToList();
        return spare.Count switch
        {
            0 => string.Empty,
            _ when mix.Uses.Select(u => u.ProductId).Distinct().Count() == 1 => string.Create(CultureInfo.CurrentCulture, $"{spare[0].Pieces:#,0} pcs"),
            _ => string.Join(" or ", spare.Select(s => string.Create(CultureInfo.CurrentCulture, $"{products[s.Id].Name} {s.Pieces:#,0} pcs"))),
        };
    }

    /// <summary>A purchased material's row (RMS's RequisitionRowOf): one the copy doesn't have is grams, with no price or cost.</summary>
    private static RequisitionRow RequisitionRowOf(int id, decimal needed, RmsMaterial? material, string name)
    {
        if (material is null)
        {
            return new RequisitionRow(id, name, "Ingredient", needed, "g", null, null, null, null);
        }

        var cost = needed * material.CostPerBaseUnit;
        var buy = material.BuyUnitPrice is null ? (decimal?)null : RecipeScalingRules.UnitsToBuy(needed, material.BaseUnitsPerBuyUnit);
        return new RequisitionRow(
            id,
            material.Name,
            material.Type == "Packaging" ? "Packaging" : "Ingredient",
            needed,
            material.Unit,
            buy,
            material.BuyUnitPrice is null ? null : material.BuyUnit,
            cost > 0m ? cost : null,
            buy * material.BuyUnitPrice);
    }

    /// <summary>
    /// Each product in the plan that a mix has spare pieces of, with the units it can take from them with no more mixing,
    /// those that can take any. A product shares the spare of all its mixes, so it has one figure, however many it has.
    /// </summary>
    private static IReadOnlyList<SpareUse> SpareUsesOf(
        IReadOnlyList<(int ProductId, decimal Units)> orders, ProductionPlan plan, PlanningData data, bool halfBatches) =>
    [
        .. plan.Mixes
            .SelectMany(mix => mix.Uses.Select(u => u.ProductId).Distinct().Where(id => ProductionPlanRules.SparePieces(mix, id) > 0m))
            .Distinct()
            .Where(data.Products.ContainsKey)
            .Select(id => (Id: id, Units: ProductionPlanRules.UnitsFromSpare(orders, data.Recipes, data.Ingredients, data.Boms, halfBatches, id)))
            .Where(s => s.Units > 0)
            .Select(s => new SpareUse(s.Id, s.Units, string.Create(CultureInfo.CurrentCulture, $"{s.Units:#,0} {data.Products[s.Id].Name}"))),
    ];
}
