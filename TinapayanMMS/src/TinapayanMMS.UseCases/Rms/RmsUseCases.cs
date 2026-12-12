using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rms;
using TinapayanMMS.ApplicationCore.Rules;
using TinapayanMMS.Domain.Entities;
using TinapayanMMS.Domain.Enums;
using TinapayanMMS.UseCases.Accounts;
using TinapayanMMS.UseCases.Changes;
using TinapayanMMS.UseCases.Items;
using TinapayanMMS.UseCases.Wire;

namespace TinapayanMMS.UseCases.Rms;

/// <summary>Settings → TinapayanRMS as it shows: the Recipe API's address, and whether a key is kept (never the key).</summary>
public sealed record RmsSettingsDetail(string Address, bool HasKey);

/// <summary>Settings → TinapayanRMS's Save: <paramref name="NewKey"/> null keeps the key, empty clears it.</summary>
public sealed record RmsSettingsSave(string Address, string? NewKey);

/// <summary>A TinapayanRMS raw material as the import lists it; <paramref name="ItemId"/> the item already linked to it.</summary>
public sealed record RmsMaterialChoice(int Id, string Name, string Type, string Unit, string? BuyUnit, decimal BaseUnitsPerBuyUnit, int? ItemId);

/// <summary>The import's choice: the raw materials to bring in, filed in a category or none.</summary>
public sealed record RmsImportRequest(IReadOnlyList<int> MaterialIds, int? CategoryId);

/// <summary>What the import did: how many items it made, and each it passed over with why.</summary>
public sealed record RmsImportResult(int Imported, IReadOnlyList<string> Skipped);

/// <summary>Settings → TinapayanRMS, an administrator's (docs/adr/0020).</summary>
public interface IRmsSettingsEditor
{
    Task<RmsSettingsDetail> GetAsync(CancellationToken cancellationToken);

    Task SaveAsync(RmsSettingsSave settings, CancellationToken cancellationToken);

    /// <summary>Asks the Recipe API for its status: what answered, in words, or a refusal saying why not.</summary>
    Task<TextResult> TestAsync(CancellationToken cancellationToken);
}

/// <summary>Items → Import from TinapayanRMS, with Items' Edit right (docs/adr/0020).</summary>
public interface IRmsItemImport
{
    Task<IReadOnlyList<RmsMaterialChoice>> ListAsync(CancellationToken cancellationToken);

    Task<RmsImportResult> ImportAsync(RmsImportRequest request, CancellationToken cancellationToken);
}

/// <inheritdoc cref="IRmsSettingsEditor"/>
internal sealed class RmsSettingsEditor(IRmsSettingsRepository settings, IRmsRecipeSource rms, ICurrentUser current) : IRmsSettingsEditor
{
    public async Task<RmsSettingsDetail> GetAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        var stored = await settings.GetAsync(cancellationToken);
        return new(stored.Address, !string.IsNullOrEmpty(stored.ApiKey));
    }

    public async Task SaveAsync(RmsSettingsSave given, CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        var stored = await settings.GetAsync(cancellationToken);
        stored.Address = TextRules.Required(given.Address, RmsSettings.AddressMaxLength, "the Recipe API's address");
        if (given.NewKey is { } key)
        {
            stored.ApiKey = TextRules.Optional(key, RmsSettings.KeyMaxLength, "the key");
        }

        await settings.SaveAsync(stored, cancellationToken);
    }

    public async Task<TextResult> TestAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureAdministrator(current.User);
        var status = await rms.GetStatusAsync(cancellationToken);
        return new($"{status.App} answered, its Recipe API at version {status.ApiVersion}.");
    }
}

/// <inheritdoc cref="IRmsItemImport"/>
internal sealed class RmsItemImport(
    IUnitOfWork unitOfWork, IRmsRecipeSource rms, IItemRepository items, IUnitOfMeasureRepository units, ICategoryRepository categories,
    ICurrentUser current, IChangeFeed changes) : IRmsItemImport
{
    public async Task<IReadOnlyList<RmsMaterialChoice>> ListAsync(CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Items);
        var linked = (await items.ListAsync(cancellationToken)).Where(i => i.RmsMaterialId is not null).ToDictionary(i => i.RmsMaterialId!.Value, i => i.Id);
        return [.. (await rms.GetMaterialsAsync(cancellationToken))
            .OrderBy(m => m.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(m => new RmsMaterialChoice(m.Id, m.Name, m.Type, m.Unit, m.BuyUnit, m.BaseUnitsPerBuyUnit, linked.TryGetValue(m.Id, out var itemId) ? itemId : null))];
    }

    public async Task<RmsImportResult> ImportAsync(RmsImportRequest request, CancellationToken cancellationToken)
    {
        AccessRules.EnsureCanEdit(current.User, AccessArea.Items);
        var wanted = request.MaterialIds.ToHashSet();
        var materials = (await rms.GetMaterialsAsync(cancellationToken)).Where(m => wanted.Contains(m.Id)).ToList();
        var skipped = new List<string>();
        var imported = await unitOfWork.RunAsync(
            async () =>
            {
                var linked = await items.LinkedRmsIdsAsync(cancellationToken);
                var format = request.CategoryId is { } categoryId ? (await categories.GetAllAsync(cancellationToken)).FirstOrDefault(c => c.Id == categoryId)?.CodeFormat : null;
                var count = 0;
                foreach (var material in materials)
                {
                    if (linked.Contains(material.Id))
                    {
                        skipped.Add($"{material.Name}: already brought in.");
                        continue;
                    }

                    var item = await ItemFor(material, request.CategoryId, format, cancellationToken);
                    try
                    {
                        ItemRules.Normalize(item);
                        await ItemMapping.EnsureApartAsync(items, item, cancellationToken);
                    }
                    catch (BusinessRuleException refusal)
                    {
                        skipped.Add($"{material.Name}: {refusal.Message}");
                        continue;
                    }

                    await items.SaveAsync(item, cancellationToken);
                    count++;
                }

                return count;
            },
            cancellationToken);
        changes.Published(ChangeArea.UnitsOfMeasure, 0);
        changes.Published(ChangeArea.Items, 0);
        return new(imported, skipped);
    }

    // RMS keeps an ingredient in grams; the warehouse counts it in kilograms. Its buy unit becomes the purchasing unit.
    private async Task<Item> ItemFor(RmsMaterial material, int? categoryId, string? format, CancellationToken cancellationToken)
    {
        var inGrams = string.Equals(material.Unit, "g", StringComparison.OrdinalIgnoreCase);
        var standard = await UnitAsync(inGrams ? "kg" : material.Unit, cancellationToken);
        var perStandard = inGrams ? 1000m : 1m;
        var item = new Item
        {
            Code = categoryId is { } id ? CategoryRules.NextCode(format, await items.CodesInAsync(id, cancellationToken)) ?? $"RMS-{material.Id}" : $"RMS-{material.Id}",
            Name = material.Name,
            CategoryId = categoryId,
            StandardUnitId = standard.Id,
            RmsMaterialId = material.Id,
        };
        var factor = Math.Round(material.BaseUnitsPerBuyUnit / perStandard, 6, MidpointRounding.AwayFromZero);
        if (!string.IsNullOrWhiteSpace(material.BuyUnit) && factor is >= UnitConversionRules.MinFactor and <= UnitConversionRules.MaxFactor)
        {
            var buy = await UnitAsync(material.BuyUnit, cancellationToken);
            if (buy.Id != standard.Id)
            {
                (item.PurchasingUnitId, item.PurchasingFactor) = (buy.Id, factor);
            }
        }

        return item;
    }

    // The unit named or abbreviated so, ignoring case; made when there's none.
    private async Task<UnitOfMeasure> UnitAsync(string named, CancellationToken cancellationToken)
    {
        var name = named.Trim();
        var all = await units.GetAllAsync(cancellationToken);
        if (all.FirstOrDefault(u => string.Equals(u.Abbreviation, name, StringComparison.OrdinalIgnoreCase) || string.Equals(u.Name, name, StringComparison.OrdinalIgnoreCase)) is { } found)
        {
            return found;
        }

        var unit = new UnitOfMeasure
        {
            Name = (name switch { "kg" => "kilogram", "pc" => "piece", "m" => "meter", _ => name }).Truncate(UnitOfMeasure.NameMaxLength),
            Abbreviation = name.Truncate(UnitOfMeasure.AbbreviationMaxLength),
        };
        // Its id is set as it's added.
        await units.AddAsync(unit, cancellationToken);
        return unit;
    }
}

internal static class TextTruncation
{
    public static string Truncate(this string text, int max) => text.Length <= max ? text : text[..max];
}
