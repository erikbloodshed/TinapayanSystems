using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Settings;
using TinapayanMMS.UseCases.Suppliers;

namespace TinapayanMMS.UseCases.Data;

/// <summary>
/// Items and suppliers as CSV, out and in. An import goes through the Items and Suppliers screens' own saves, so their
/// rules hold: an item is found by its code, else its name, and a supplier by its name; a column the file leaves out
/// changes nothing; a new item with no code takes its category's next.
/// </summary>
internal sealed class RecordTransfers(IItemQueries itemQueries, IItemEditor items, ISupplierEditor suppliers, ITaxingSchemeEditor schemes)
{
    private static readonly string[] ItemColumns =
    [
        "Code", "Name", "Description", "Category", "Standard Unit", "Purchasing Unit", "Purchasing Factor", "Issuing Unit", "Issuing Factor",
        "Reorder Point", "Reorder Quantity", "Preferred Supplier", "Default Location", "Default Sublocation", "Tracks Expiry", "Shelf Life Days",
        "Net Weight", "Length", "Width", "Height", "Remarks", "Active",
    ];

    private static readonly string[] CatalogColumns =
        ["Supplier", "Code", "Item", "Supplier's Code", "Pack Unit", "Pack Factor", "Last Price", "Lead Time Days"];

    private static readonly string[] SupplierColumns = ["Name", "Contact Person", "Phone", "Email", "Address", "TIN", "Terms", "Lead Time Days", "Taxing Scheme", "Remarks", "Active"];

    public async Task<string> ExportItemsAsync(CancellationToken cancellationToken)
    {
        var choices = await itemQueries.GetChoicesAsync(cancellationToken);
        List<string[]> rows = [ItemColumns];
        foreach (var summary in (await itemQueries.ListAsync(cancellationToken)).OrderBy(i => i.Code, StringComparer.OrdinalIgnoreCase))
        {
            var i = await itemQueries.GetAsync(summary.Id, cancellationToken);
            rows.Add(
            [
                i.Code, i.Name, i.Description ?? string.Empty, NameOf(choices.Categories, i.CategoryId), UnitOf(choices.Units, i.StandardUnitId),
                UnitOf(choices.Units, i.PurchasingUnitId), CsvLines.Number(i.PurchasingFactor), UnitOf(choices.Units, i.IssuingUnitId), CsvLines.Number(i.IssuingFactor),
                CsvLines.Number(i.ReorderPoint), CsvLines.Number(i.ReorderQuantity), NameOf(choices.Suppliers, i.PreferredSupplierId),
                choices.Locations.FirstOrDefault(l => l.Id == i.DefaultLocationId)?.Name ?? string.Empty, i.DefaultSublocation, CsvLines.YesOrNo(i.TracksExpiry),
                CsvLines.Number(i.ShelfLifeDays), .. Measured(i.Measurements ?? ItemMeasurements.None), i.Remarks ?? string.Empty, CsvLines.YesOrNo(i.IsActive),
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

    /// <summary>Each item's suppliers, by supplier then item code: the item's Suppliers tab, a row per supplier.</summary>
    public async Task<string> ExportCatalogAsync(CancellationToken cancellationToken)
    {
        var choices = await itemQueries.GetChoicesAsync(cancellationToken);
        List<(string Supplier, string[] Row)> rows = [];
        foreach (var summary in await itemQueries.ListAsync(cancellationToken))
        {
            var item = await itemQueries.GetAsync(summary.Id, cancellationToken);
            rows.AddRange(item.Suppliers.Select(e => (NameOf(choices.Suppliers, e.SupplierId), (string[])
            [
                NameOf(choices.Suppliers, e.SupplierId), item.Code, item.Name, e.SupplierCode ?? string.Empty, UnitOf(choices.Units, e.PackUnitId),
                CsvLines.Number(e.PackFactor), CsvLines.Number(e.LastPrice), CsvLines.Number(e.LeadTimeDays),
            ])));
        }

        return CsvLines.Write(
        [
            CatalogColumns,
            .. rows.OrderBy(r => r.Supplier, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Row[1], StringComparer.OrdinalIgnoreCase).Select(r => r.Row),
        ]);
    }

    /// <summary>
    /// A row per supplier and item, the item found by its Code, else its name (Item), the supplier by its name: the entry
    /// is added to the item's suppliers, or changes the one there; a column the file leaves out changes nothing.
    /// </summary>
    public async Task<ImportResult> ImportCatalogAsync(IReadOnlyList<CsvLine> lines, CancellationToken cancellationToken)
    {
        var choices = await itemQueries.GetChoicesAsync(cancellationToken);
        var known = await itemQueries.ListAsync(cancellationToken);
        return await CsvLines.EachLineAsync(lines, async line =>
        {
            var supplierId = IdOf(choices.Suppliers, line.Required("Supplier"), "supplier");
            var code = line.Value("Code") ?? string.Empty;
            var name = line.Value("Item") ?? string.Empty;
            var found = known.FirstOrDefault(i => code.Length > 0 && string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase))
                ?? known.FirstOrDefault(i => name.Length > 0 && string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase))
                ?? throw new BusinessRuleException(code.Length + name.Length == 0 ? "Name the item, by its Code or its Item name." : $"There's no item {(code.Length > 0 ? code : name)}.");
            var item = await itemQueries.GetAsync(found.Id, cancellationToken);
            var was = item.Suppliers.FirstOrDefault(e => e.SupplierId == supplierId);
            var entry = was ?? new CatalogEntry(supplierId, null, null, null, null, null);
            line.Apply("Supplier's Code", v => entry = entry with { SupplierCode = Text(v) });
            line.Apply("Pack Unit", v => entry = entry with { PackUnitId = UnitIdOf(choices.Units, v) });
            line.Apply("Pack Factor", v => entry = entry with { PackFactor = CsvLine.OptionalFigure("Pack Factor", v) });
            line.Apply("Last Price", v => entry = entry with { LastPrice = CsvLine.OptionalFigure("Last Price", v) });
            line.Apply("Lead Time Days", v => entry = entry with { LeadTimeDays = CsvLine.OptionalFigure("Lead Time Days", v) is { } d ? (int)d : null });
            await items.SaveAsync(
                new ItemSaveRequest(item with { Suppliers = [.. item.Suppliers.Where(e => e.SupplierId != supplierId), entry] }, item.UpdatedAt), cancellationToken);
            return was is null;
        });
    }

    public async Task<ImportResult> ImportItemsAsync(IReadOnlyList<CsvLine> lines, CancellationToken cancellationToken)
    {
        var choices = await itemQueries.GetChoicesAsync(cancellationToken);
        // Only to find the item a line names, by its code or its name: the list's own figures (its stock, its category's
        // name) are no part of an import.
        var known = (await itemQueries.ListAsync(cancellationToken)).Select(i => new KnownItem(i.Id, i.Code, i.Name)).ToList();
        return await CsvLines.EachLineAsync(lines, async line =>
        {
            var code = line.Value("Code") ?? string.Empty;
            var name = line.Required("Name");
            var found = known.FirstOrDefault(i => code.Length > 0 && string.Equals(i.Code, code, StringComparison.OrdinalIgnoreCase))
                ?? known.FirstOrDefault(i => string.Equals(i.Name, name, StringComparison.OrdinalIgnoreCase));
            var item = found is null
                ? new ItemDetail(0, code, name, null, null, 0, null, null, null, null, null, null, null, null, choices.Locations.FirstOrDefault(l => l.IsDefault)?.Id, string.Empty, false, null, null, true, null, null, [])
                : await itemQueries.GetAsync(found.Id, cancellationToken);
            var unitBefore = item.StandardUnitId;
            item = item with { Name = name };
            line.Apply("Code", v => item = item with { Code = v.Length == 0 ? item.Code : v });
            line.Apply("Description", v => item = item with { Description = Text(v) });
            line.Apply("Category", v => item = item with { CategoryId = v.Length == 0 ? null : IdOf(choices.Categories, v, "category") });
            line.Apply("Standard Unit", v => item = item with { StandardUnitId = UnitIdOf(choices.Units, v) ?? 0 });
            line.Apply("Purchasing Unit", v => item = item with { PurchasingUnitId = UnitIdOf(choices.Units, v) });
            line.Apply("Purchasing Factor", v => item = item with { PurchasingFactor = CsvLine.OptionalFigure("Purchasing Factor", v) });
            line.Apply("Issuing Unit", v => item = item with { IssuingUnitId = UnitIdOf(choices.Units, v) });
            line.Apply("Issuing Factor", v => item = item with { IssuingFactor = CsvLine.OptionalFigure("Issuing Factor", v) });
            line.Apply("Reorder Point", v => item = item with { ReorderPoint = CsvLine.OptionalFigure("Reorder Point", v) });
            line.Apply("Reorder Quantity", v => item = item with { ReorderQuantity = CsvLine.OptionalFigure("Reorder Quantity", v) });
            line.Apply("Preferred Supplier", v => item = item with { PreferredSupplierId = v.Length == 0 ? null : IdOf(choices.Suppliers, v, "supplier") });
            line.Apply("Default Location", v => item = item with
            {
                DefaultLocationId = v.Length == 0 ? null
                    : choices.Locations.FirstOrDefault(l => string.Equals(l.Name, v, StringComparison.OrdinalIgnoreCase))?.Id
                        ?? throw new BusinessRuleException($"There's no location {v}."),
            });
            line.Apply("Default Sublocation", v => item = item with { DefaultSublocation = v });
            line.Apply("Tracks Expiry", v => item = item with { TracksExpiry = CsvLine.YesOrNo("Tracks Expiry", v) });
            line.Apply("Shelf Life Days", v => item = item with { ShelfLifeDays = CsvLine.OptionalFigure("Shelf Life Days", v) is { } d ? (int)d : null });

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
            known.Add(new KnownItem(id, saved.Code, saved.Name));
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
                        ?? throw new BusinessRuleException($"There's no taxing scheme {v}. Add it in Settings → Taxing Schemes first."),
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
        choices.FirstOrDefault(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase))?.Id ?? throw new BusinessRuleException($"There's no {what} {name}.");

    // A unit by its abbreviation or its name; none for an empty column.
    private static int? UnitIdOf(IReadOnlyList<UnitOfMeasureDetail> units, string text) =>
        text.Length == 0 ? null
        : units.FirstOrDefault(u => string.Equals(u.Abbreviation, text, StringComparison.OrdinalIgnoreCase) || string.Equals(u.Name, text, StringComparison.OrdinalIgnoreCase))?.Id
            ?? throw new BusinessRuleException($"There's no unit {text}. Add it in Settings → Units of Measure first.");

    /// <summary>An item an import's line names, found by its code or its name.</summary>
    private sealed record KnownItem(int Id, string Code, string Name);

}
