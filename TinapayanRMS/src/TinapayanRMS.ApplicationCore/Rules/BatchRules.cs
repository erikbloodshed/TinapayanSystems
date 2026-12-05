using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// How a batch is laid out in kits: each line goes whole into one, the kit it names, or, naming none (or a kit that isn't
/// there), into the batch's own kit, which goes by its sub-recipe's name. A kit only lays a batch out; it moves no cost.
/// </summary>
public static class BatchRules
{
    /// <summary>
    /// <paramref name="lines"/> by the kit each goes in: the shop's kits that have lines, in their order (Kit.SortOrder,
    /// then name), then the batch's own kit (a null <see cref="KitGroup{T}.Kit"/>) last, if it has any. Each kit's lines
    /// keep their order.
    /// </summary>
    public static IReadOnlyList<KitGroup<T>> KitsOf<T>(IEnumerable<T> lines, Func<T, int?> kitOf, IEnumerable<Kit> kits)
    {
        var known = kits.ToDictionary(k => k.Id);
        Dictionary<int, List<T>> byKit = [];
        List<T> own = [];
        foreach (var line in lines)
        {
            if (kitOf(line) is { } id && known.ContainsKey(id))
            {
                if (!byKit.TryGetValue(id, out var inKit))
                {
                    byKit[id] = inKit = [];
                }

                inKit.Add(line);
            }
            else
            {
                own.Add(line);
            }
        }

        List<KitGroup<T>> groups =
        [
            .. byKit.Select(pair => new KitGroup<T>(known[pair.Key], pair.Value))
                .OrderBy(g => g.Kit!.SortOrder)
                .ThenBy(g => g.Kit!.Name, StringComparer.OrdinalIgnoreCase),
        ];
        if (own.Count > 0)
        {
            groups.Add(new KitGroup<T>(null, own));
        }

        return groups;
    }
}

/// <summary>A kit's lines in a batch (BatchRules.KitsOf): <see cref="Kit"/> null for the batch's own kit.</summary>
public sealed record KitGroup<T>(Kit? Kit, IReadOnlyList<T> Lines);
