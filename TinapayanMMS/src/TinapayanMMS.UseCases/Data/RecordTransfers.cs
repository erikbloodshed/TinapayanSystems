using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.UseCases.Data;

/// <summary>
/// Items and suppliers as CSV, out and in. An import goes through the Items and Suppliers screens' own saves, so their
/// rules hold (what each supplier sells, which orders write, goes through SupplierPriceImport): an item is found by its name, and a supplier by its name; a column the file leaves out changes nothing.
/// </summary>
internal sealed class RecordTransfers(IItemQueries itemQueries, IItemEditor items, SupplierPriceImport supplierPrices, ISupplierEditor suppliers, ITaxingSchemeEditor schemes)
{
    private static readonly string[] ItemColumns =
    [
        "Name", "Description", "Category", "Inventory Type", "Standard Unit", "Purchasing Unit", "Purchasing Factor", "Issuing Unit", "Issuing Factor",
        "Counting Unit", "Reorder Point", "Reorder Quantity", "Preferred Supplier", "Default Location", "Default Sublocation",
        "Net Weight", "Length", "Width", "Height", "Remarks", "Active",
    ];

    private static readonly string[] CatalogColumns =
        ["Supplier", "Item", "Last Price"];

    private static readonly string[] SupplierColumns = ["Name", "Contact Person", "Phone", "Email", "Address", "TIN", "Terms", "Lead Time Days", "Taxing Scheme", "Remarks", "Active"];

    public async Task<string> ExportItemsAsync(CancellationToken cancellationToken)
    {
        var choices = await itemQueries.GetChoicesAsync(cancellationToken);
        List<string[]> rows = [ItemColumns];
        foreach (var summary in (await itemQueries.ListAsync(cancellationToken)).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase))
        {
            var i = await itemQueries.GetAsync(summary.Id, cancellationToken);
            rows.Add(
            [
                i.Name, i.Description ?? string.Empty, NameOf(choices.Categories, i.CategoryId), ItemRules.Words(i.InventoryType ?? Domain.Enums.InventoryType.Stocked),
                UnitOf(choices.Units, i.StandardUnitId),
                UnitOf(choices.Units, i.PurchasingUnitId), CsvLines.Number(i.PurchasingFactor), UnitOf(choices.Units, i.IssuingUnitId), CsvLines.Number(i.IssuingFactor),
                UnitOf(choices.Units, CountingUnitIdOf(i)), CsvLines.Number(i.ReorderPoint), CsvLines.Number(i.ReorderQuantity), NameOf(choices.Suppliers, i.PreferredSupplierId),
                choices.Locations.FirstOrDefault(l => l.Id == i.DefaultLocationId)?.Name ?? string.Empty, i.DefaultSublocation,
                .. Measured(i.Measurements ?? ItemMeasurements.None), i.Remarks ?? string.Empty, CsvLines.YesOrNo(i.IsActive),
            ]);
        }

        return CsvLines.Write(rows);
    }

    public async Task<string> ExportSuppliersAsync(CancellationToken cancellationToken)
    {
        var schemeNames = (await schemes.GetAllAsync(cancellationToken)).ToDictionary(t => t.Id, t => t.Name);
        return CsvLines.Write(
        [
            SupplierColumns,
            .. (await suppliers.ListAsync(cancellationToken)).OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).Select(s => (string[])
            [
                s.Name, s.ContactPerson ?? string.Empty, s.Phone ?? string.Empty, s.Email ?? string.Empty, s.Address ?? string.Empty, s.Tin ?? string.Empty,
                s.Terms ?? string.Empty, CsvLines.Number(s.LeadTimeDays), s.TaxingSchemeId is { } scheme ? schemeNames.GetValueOrDefault(scheme, string.Empty) : string.Empty,
                s.Remarks ?? string.Empty, CsvLines.YesOrNo(s.IsActive),
            ]),
        ]);
    }

    /// <summary>Each item's suppliers, by supplier then item name: the item's Suppliers tab, a row per supplier.</summary>
    public async Task<string> ExportCatalogAsync(CancellationToken cancellationToken)
    {
        var choices = await itemQueries.GetChoicesAsync(cancellationToken);
        List<(string Supplier, string[] Row)> rows = [];
        foreach (var summary in await itemQueries.ListAsync(cancellationToken))
        {
            var item = await itemQueries.GetAsync(summary.Id, cancellationToken);
            rows.AddRange(item.Suppliers.Select(e => (NameOf(choices.Suppliers, e.SupplierId), (string[])
            [
                NameOf(choices.Suppliers, e.SupplierId), item.Name, CsvLines.Number(e.LastPrice),
            ])));
        }

        return CsvLines.Write(
        [
            CatalogColumns,
            .. rows.OrderBy(r => r.Supplier, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Row[1], StringComparer.OrdinalIgnoreCase).Select(r => r.Row),
        ]);
    }

    /// <summary>
    /// A row per supplier and item, the item found by its name (Item), the supplier by its name: the entry is added to
    /// the item's suppliers, or changes the one there; a column the file leaves out changes nothing.
    /// </summary>
    public async Task<ImportResult> ImportCatalogAsync(IReadOnlyList<CsvLine> lines, CancellationToken cancellationToken)
    {
        var choices = await itemQueries.GetChoicesAsync(cancellationToken);
        var known = await itemQueries.ListAsync(cancellationToken);
        return await CsvLines.EachLineAsync(lines, async line =>
        {
            var supplierId = IdOf(choices.Suppliers, line.Required("Supplier"), "supplier");
            var name = line.Required("Item");
            var found = known.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? throw new BusinessRuleException($"There is no item {name}.");
            return await supplierPrices.HoldingAsync(found.Id, async () =>
            {
                var item = await itemQueries.GetAsync(found.Id, cancellationToken);
                var was = item.Suppliers.FirstOrDefault(e => e.SupplierId == supplierId);
                var entry = was ?? new CatalogEntry(supplierId, null);
                line.Apply("Last Price", v => entry = entry with { LastPrice = CsvLine.OptionalFigure("Last Price", v) });

                // A file exported before docs/adr/0052 has its price per the supplier's own pack, where they had one: made one of the
                // purchasing unit, as the update made those it found.
                line.Apply("Pack Factor", v => entry = CsvLine.OptionalFigure("Pack Factor", v) is not { } pack || entry.LastPrice is not { } perPack || line.Value("Last Price") is null ? entry
                    : pack > 0m ? entry with { LastPrice = UnitConversionRules.Rescale(perPack, pack, item.PurchasingFactor ?? 1m) }
                    : throw new BusinessRuleException("Pack Factor must be above 0."));
                // The price is what's paid. A file that says how its prices stand to VAT has it put in where it's added on top; one
                // with a pack is from before the prices were what's paid, and says nothing where it has no VAT column.
                if ((line.Value("VAT") ?? (line.Value("Pack Factor") is null ? null : string.Empty)) is { } vat && VatRules.TypeOf("VAT", vat) is var said && line.Value("Last Price") is not null && entry.LastPrice is { } price)
                {
                    entry = entry with { LastPrice = await supplierPrices.PaidAsync(supplierId, price, said, cancellationToken) };
                }

                // A file with no price in it changes none, nor says the one there is was imported.
                var isPriceSaid = line.Value("Last Price") is not null;
                if (was?.LastPrice is null || isPriceSaid)
                {
                    await supplierPrices.SaveAsync(item.Id, entry, isPriceSaid, cancellationToken);
                }

                return was is null;
            }, cancellationToken);
        });
    }

    public async Task<ImportResult> ImportItemsAsync(IReadOnlyList<CsvLine> lines, CancellationToken cancellationToken)
    {
        var choices = await itemQueries.GetChoicesAsync(cancellationToken);
        // Only to find the item a line names, by its name: the list's own figures (its stock, its category's name) are
        // no part of an import.
        var known = (await itemQueries.ListAsync(cancellationToken)).Select(i => new KnownItem(i.Id, i.Name)).ToList();
        return await CsvLines.EachLineAsync(lines, async line =>
        {
            var name = line.Required("Name");
            var found = known.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
            var item = found is null
                ? new ItemDetail(0, name, null, null, 0, null, null, null, null, null, null, null, null, choices.Locations.FirstOrDefault(l => l.IsDefault)?.Id, string.Empty, null, true, null, null, [])
                : await itemQueries.GetAsync(found.Id, cancellationToken);
            var unitBefore = item.StandardUnitId;
            item = item with { Name = name };
            line.Apply("Description", v => item = item with { Description = Text(v) });
            line.Apply("Category", v => item = item with { CategoryId = v.Length == 0 ? null : IdOf(choices.Categories, v, "category") });
            line.Apply("Inventory Type", v => item = item with { InventoryType = ItemRules.InventoryTypeOf("Inventory Type", v) });
            line.Apply("Standard Unit", v => item = item with { StandardUnitId = UnitIdOf(choices.Units, v) ?? 0 });
            line.Apply("Purchasing Unit", v => item = item with { PurchasingUnitId = UnitIdOf(choices.Units, v) });
            line.Apply("Purchasing Factor", v => item = item with { PurchasingFactor = CsvLine.OptionalFigure("Purchasing Factor", v) });
            line.Apply("Issuing Unit", v => item = item with { IssuingUnitId = UnitIdOf(choices.Units, v) });
            line.Apply("Issuing Factor", v => item = item with { IssuingFactor = CsvLine.OptionalFigure("Issuing Factor", v) });
            line.Apply("Counting Unit", v => item = item with { CountsIn = CountsInOf(item, UnitIdOf(choices.Units, v)) });
            line.Apply("Reorder Point", v => item = item with { ReorderPoint = CsvLine.OptionalFigure("Reorder Point", v) });
            line.Apply("Reorder Quantity", v => item = item with { ReorderQuantity = CsvLine.OptionalFigure("Reorder Quantity", v) });
            line.Apply("Preferred Supplier", v => item = item with { PreferredSupplierId = v.Length == 0 ? null : IdOf(choices.Suppliers, v, "supplier") });
            line.Apply("Default Location", v => item = item with
            {
                DefaultLocationId = v.Length == 0 ? null
                    : choices.Locations.FirstOrDefault(l => string.Equals(l.Name, v, StringComparison.OrdinalIgnoreCase))?.Id
                        ?? throw new BusinessRuleException($"There is no location {v}."),
            });
            line.Apply("Default Sublocation", v => item = item with { DefaultSublocation = v });

            // One of another unit measures otherwise, so what the file doesn't say of it isn't known.
            var measured = item.StandardUnitId == unitBefore ? item.Measurements ?? ItemMeasurements.None : ItemMeasurements.None;
            line.Apply("Net Weight", v =>
            {
                var (value, unit) = MeasurementRules.ReadWeight("Net Weight", v);
                measured = measured with { NetWeight = value, NetWeightUnit = unit };
            });
            line.Apply("Length", v =>
            {
                var (value, unit) = MeasurementRules.ReadLength("Length", v);
                measured = measured with { Length = value, LengthUnit = unit };
            });
            line.Apply("Width", v =>
            {
                var (value, unit) = MeasurementRules.ReadLength("Width", v);
                measured = measured with { Width = value, WidthUnit = unit };
            });
            line.Apply("Height", v =>
            {
                var (value, unit) = MeasurementRules.ReadLength("Height", v);
                measured = measured with { Height = value, HeightUnit = unit };
            });
            item = item with { Measurements = measured };
            line.Apply("Remarks", v => item = item with { Remarks = Text(v) });
            line.Apply("Active", v => item = item with { IsActive = v.Length == 0 || CsvLine.YesOrNo("Active", v) });
            if (item.StandardUnitId == 0)
            {
                throw new BusinessRuleException($"{name} is new, so name its Standard Unit.");
            }

            var id = await items.SaveAsync(new ItemSaveRequest(item, item.UpdatedAt), cancellationToken);
            known.RemoveAll(i => i.Id == id);
            var saved = await itemQueries.GetAsync(id, cancellationToken);
            known.Add(new KnownItem(id, saved.Name));
            return found is null;
        });
    }

    public async Task<ImportResult> ImportSuppliersAsync(IReadOnlyList<CsvLine> lines, CancellationToken cancellationToken)
    {
        var known = (await suppliers.ListAsync(cancellationToken)).ToList();
        var allSchemes = await schemes.GetAllAsync(cancellationToken);
        return await CsvLines.EachLineAsync(lines, async line =>
        {
            var name = line.Required("Name");
            var found = known.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));
            var supplier = (found ?? new SupplierDetail(0, name, null, null, null, null, null, null, null, null, true, null)) with { Name = name };
            line.Apply("Contact Person", v => supplier = supplier with { ContactPerson = Text(v) });
            line.Apply("Phone", v => supplier = supplier with { Phone = Text(v) });
            line.Apply("Email", v => supplier = supplier with { Email = Text(v) });
            line.Apply("Address", v => supplier = supplier with { Address = Text(v) });
            line.Apply("TIN", v => supplier = supplier with { Tin = Text(v) });
            line.Apply("Terms", v => supplier = supplier with { Terms = Text(v) });
            line.Apply("Lead Time Days", v => supplier = supplier with { LeadTimeDays = CsvLine.OptionalFigure("Lead Time Days", v) is { } d ? (int)d : null });
            line.Apply("Taxing Scheme", v => supplier = supplier with
            {
                TaxingSchemeId = v.Length == 0 ? null
                    : allSchemes.FirstOrDefault(t => string.Equals(t.Name, v, StringComparison.OrdinalIgnoreCase))?.Id
                        ?? throw new BusinessRuleException($"There is no taxing scheme {v}. Add it in Settings → Taxing Schemes first."),
            });
            line.Apply("Remarks", v => supplier = supplier with { Remarks = Text(v) });
            line.Apply("Active", v => supplier = supplier with { IsActive = v.Length == 0 || CsvLine.YesOrNo("Active", v) });
            var id = await suppliers.SaveAsync(new SupplierSaveRequest(supplier, supplier.UpdatedAt), cancellationToken);
            known.RemoveAll(s => s.Id == id);
            known.Add(supplier with { Id = id });
            return found is null;
        });
    }

    private static string? Text(string value) => value.Length == 0 ? null : value;

    // The weight and dimensions as their columns have them, each with its unit: "360 g".
    private static string[] Measured(ItemMeasurements m) =>
    [
        MeasurementRules.Write(m.NetWeight, MeasurementRules.TextOf(m.NetWeightUnit)), MeasurementRules.Write(m.Length, MeasurementRules.TextOf(m.LengthUnit)),
        MeasurementRules.Write(m.Width, MeasurementRules.TextOf(m.WidthUnit)), MeasurementRules.Write(m.Height, MeasurementRules.TextOf(m.HeightUnit)),
    ];

    private static string NameOf(IReadOnlyList<Choice> choices, int? id) => choices.FirstOrDefault(c => c.Id == id)?.Name ?? string.Empty;

    private static string UnitOf(IReadOnlyList<UnitOfMeasureDetail> units, int? id) => units.FirstOrDefault(u => u.Id == id)?.Abbreviation ?? string.Empty;

    private static int IdOf(IReadOnlyList<Choice> choices, string name, string what) =>
        choices.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))?.Id ?? throw new BusinessRuleException($"There is no {what} {name}.");

    // A unit by its abbreviation or its name; none for an empty column.
    private static int? UnitIdOf(IReadOnlyList<UnitOfMeasureDetail> units, string text) =>
        text.Length == 0 ? null
        : units.FirstOrDefault(u => string.Equals(u.Abbreviation, text, StringComparison.OrdinalIgnoreCase) || string.Equals(u.Name, text, StringComparison.OrdinalIgnoreCase))?.Id
            ?? throw new BusinessRuleException($"There is no unit {text}. Add it in Settings → Units of Measure first.");

    private static int? CountingUnitIdOf(ItemDetail item) => item.CountsIn switch
    {
        CountedIn.PurchasingUnit => item.PurchasingUnitId,
        CountedIn.IssuingUnit => item.IssuingUnitId,
        _ => null,
    };

    // Which of the item's units the file has it counted in, its units taken from the file first (docs/adr/0060); empty is the standard one.
    private static CountedIn CountsInOf(ItemDetail item, int? unitId) =>
        unitId is null || unitId == item.StandardUnitId ? CountedIn.StandardUnit
        : unitId == item.PurchasingUnitId ? CountedIn.PurchasingUnit
        : unitId == item.IssuingUnitId ? CountedIn.IssuingUnit
        : throw new BusinessRuleException("Counting Unit must be the item's standard, purchasing or issuing unit.");

    /// <summary>An item an import's line names, found by its name.</summary>
    private sealed record KnownItem(int Id, string Name);

}
