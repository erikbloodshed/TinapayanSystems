using Microsoft.EntityFrameworkCore;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.Infrastructure.Upgrades;

/// <summary>
/// Turns the suppliers typed on brand prices, price history and Basis, before suppliers were a list (2026-12-03), into
/// Settings → Suppliers' entries, and points each row at its own. A name is one supplier whatever its case and the spaces
/// around it, as the database compares names, spelt as it was first typed: on the brand prices, oldest first, then the
/// price history, then Basis. One
/// already on the list keeps its spelling. Each row's typed name is cleared, so nothing is turned twice, and the columns
/// can be dropped later. Nothing moves a cost: a Basis is the same supplier and brand it was.
/// </summary>
internal static class SuppliersUpgrade
{
    public static async Task RunAsync(TinapayanRMSDbContext dbContext, CancellationToken cancellationToken)
    {
        var prices = await dbContext.RawMaterialBrandPrices
            .Where(p => p.LegacySupplier != null)
            .OrderBy(p => p.Id)
            .ToListAsync(cancellationToken);
        var entries = await dbContext.RawMaterialPriceHistories
            .Where(h => h.LegacySupplier != null)
            .OrderBy(h => h.Id)
            .ToListAsync(cancellationToken);
        var materials = await dbContext.RawMaterials
            .Where(m => m.LegacyPreferredSupplier != null)
            .OrderBy(m => m.Id)
            .ToListAsync(cancellationToken);

        // Each name typed, trimmed, to the supplier it becomes. Two names are one supplier as the name's unique index
        // compares them: its ICU collation ignores case, and holds equal some spellings no .NET upper-casing makes alike
        // ("Peñafrancia" with its ñ one character, and pasted with the tilde a character of its own). So each is looked
        // for there, and a new one saved at once for the next to find; the dictionary only spares a name typed again the
        // lookup.
        var suppliers = new Dictionary<string, Supplier>(StringComparer.Ordinal);
        foreach (var typed in prices.Select(p => p.LegacySupplier)
                     .Concat(entries.Select(h => h.LegacySupplier))
                     .Concat(materials.Select(m => m.LegacyPreferredSupplier)))
        {
            if (KeyOf(typed) is not { } key || suppliers.ContainsKey(key))
            {
                continue;
            }

            var supplier = await dbContext.Suppliers.FirstOrDefaultAsync(s => s.Name == key, cancellationToken);
            if (supplier is null)
            {
                supplier = new Supplier { Name = key };
                dbContext.Suppliers.Add(supplier);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            suppliers.Add(key, supplier);
        }

        int? IdOf(string? typed) => KeyOf(typed) is { } key ? suppliers[key].Id : null;

        foreach (var price in prices)
        {
            price.SupplierId = IdOf(price.LegacySupplier);
            price.LegacySupplier = null;
        }

        foreach (var entry in entries)
        {
            entry.SupplierId = IdOf(entry.LegacySupplier);
            entry.LegacySupplier = null;
        }

        foreach (var material in materials)
        {
            material.PreferredSupplierId = IdOf(material.LegacyPreferredSupplier);
            material.LegacyPreferredSupplier = null;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    // A name as typed, trimmed; null for none (blank).
    private static string? KeyOf(string? name) =>
        string.IsNullOrWhiteSpace(name) ? null : name.Trim();
}
