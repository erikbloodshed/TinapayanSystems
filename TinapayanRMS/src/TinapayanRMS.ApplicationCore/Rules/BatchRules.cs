using System.Globalization;
using TinapayanRMS.Domain.Entities;

namespace TinapayanRMS.ApplicationCore.Rules;

/// <summary>
/// Batches, and how one is laid out in kits. A batch is a sub-recipe with what a product puts in on top of it, its add-ins
/// and its lines that are its other sections: the products that put the same in, at the same grams, share one, and Plain
/// Pandesal's "Sweet Dough" is another than Ube Pandesal's "Sweet Dough + Ube Flavour". Each line goes whole into one kit,
/// the one it names, or, naming none (or a kit that isn't there), into the batch's own kit, which goes by its sub-recipe's
/// name and comes last. A kit only lays a batch out; it moves no cost.
/// </summary>
public static class BatchRules
{
    /// <summary>
    /// <paramref name="uses"/> grouped into batches, in the order a list shows them: by the sub-recipe's role (its order),
    /// then its name, the sub-recipe on its own first, then by name. A use of a sub-recipe not among
    /// <paramref name="subRecipes"/> (a packaging set's, say) is left out. An extra the uses put in different kits goes in
    /// the kit most of them picked, a tie to the kit that comes first (the batch's own counts as last), and is listed in
    /// <see cref="Batch.Conflicts"/>.
    /// </summary>
    public static IReadOnlyList<Batch> Group(IReadOnlyList<BatchSource> subRecipes, IEnumerable<BatchUse> uses, IReadOnlyList<Kit> kits)
    {
        var sources = subRecipes.ToDictionary(s => s.SubRecipeId);
        var kitOrder = kits.OrderBy(k => k.SortOrder).ThenBy(k => k.Name, StringComparer.OrdinalIgnoreCase)
            .Select((k, i) => (k.Id, i)).ToDictionary(p => p.Id, p => p.i);
        int OrderOf(int? kitId) => kitId is { } id && kitOrder.TryGetValue(id, out var at) ? at : int.MaxValue;

        List<Batch> batches = [];
        foreach (var group in uses.Where(u => sources.ContainsKey(u.SubRecipeId)).GroupBy(u => (u.SubRecipeId, KeyOf(u.Extras))))
        {
            var source = sources[group.Key.SubRecipeId];
            var first = group.First();
            List<BatchLine> extras = [];
            List<KitConflict> conflicts = [];
            for (var index = 0; index < first.Extras.Count; index++)
            {
                var extra = first.Extras[index];
                List<(string UsedBy, BatchLine Line)> matches = [.. group.Select(u => (u.UsedBy, MatchOf(first.Extras, index, u.Extras)))];
                List<(string UsedBy, int? KitId)> picks = [.. matches.Select(m => (m.UsedBy, m.Line.KitId))];
                var kitId = picks.GroupBy(p => OrderOf(p.KitId) == int.MaxValue ? null : p.KitId)
                    .OrderByDescending(g => g.Count())
                    .ThenBy(g => OrderOf(g.Key))
                    .First().Key;
                if (picks.Select(p => OrderOf(p.KitId) == int.MaxValue ? null : p.KitId).Distinct().Count() > 1)
                {
                    conflicts.Add(new KitConflict(extra.Name, kitId, picks));
                }

                extras.Add(extra with { KitId = kitId, Targets = [.. matches.SelectMany(m => m.Line.Targets)] });
            }

            batches.Add(new Batch(
                $"{source.SubRecipeId}|{group.Key.Item2}",
                source,
                extras.Count == 0 ? source.Name : $"{source.Name} + {string.Join(" + ", extras.Select(e => e.Name))}",
                [.. group.Select(u => u.UsedBy).Distinct().Order(StringComparer.OrdinalIgnoreCase)],
                [.. source.Lines, .. extras],
                extras.Count)
            {
                Conflicts = conflicts,
            });
        }

        // Two batches of one sub-recipe with the same extras at other grams: their names say the grams.
        foreach (var same in batches.GroupBy(b => b.Name).Where(g => g.Count() > 1).ToList())
        {
            foreach (var batch in same)
            {
                var named = batch with
                {
                    Name = $"{batch.SubRecipe.Name} + {string.Join(" + ", batch.Extras.Select(e => $"{e.Name} {e.Grams.ToString("#,0.##", CultureInfo.CurrentCulture)} g"))}",
                };
                batches[batches.IndexOf(batch)] = named;
            }
        }

        return
        [
            .. batches
                .OrderBy(b => b.SubRecipe.RoleSortOrder)
                .ThenBy(b => b.SubRecipe.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(b => b.SubRecipe.SubRecipeId)
                .ThenBy(b => b.ExtraCount == 0 ? 0 : 1)
                .ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase),
        ];
    }

    /// <summary>
    /// <paramref name="batch"/>'s lines for <paramref name="batches"/> batches, by kit (<see cref="KitsOf{T}"/>): each line's
    /// grams times as many. Refused for none or fewer.
    /// </summary>
    public static IReadOnlyList<KitGroup<ScaledBatchLine>> Scaled(Batch batch, IEnumerable<Kit> kits, decimal batches)
    {
        if (batches <= 0m)
        {
            throw new BusinessRuleException("Type how many batches, more than 0.");
        }

        return KitsOf(batch.Lines.Select(l => new ScaledBatchLine(l, l.Grams * batches)), l => l.Line.KitId, kits);
    }

    /// <summary>
    /// The extra of <paramref name="extras"/> that is <paramref name="model"/>'s line at <paramref name="index"/>: the same
    /// section or ingredient at the same grams, and of several such, the same one counting from the first, whatever order
    /// either use put them in. Two uses of one batch have the same extras (KeyOf), so there is always one.
    /// </summary>
    private static BatchLine MatchOf(IReadOnlyList<BatchLine> model, int index, IReadOnlyList<BatchLine> extras)
    {
        var line = model[index];
        bool Same(BatchLine other) => other.IsSection == line.IsSection && other.ItemId == line.ItemId && other.Grams == line.Grams;
        var nth = model.Take(index).Count(Same);
        return extras.Where(Same).Skip(nth).First();
    }

    /// <summary>
    /// What tells one batch of a sub-recipe from another: its extras, each a section or an ingredient by id with its grams,
    /// in one order whatever order they were put in, and the grams by value (20 g and 20.0 g are one).
    /// </summary>
    private static string KeyOf(IEnumerable<BatchLine> extras) =>
        string.Join(
            ";",
            extras.OrderBy(e => e.IsSection).ThenBy(e => e.ItemId).ThenBy(e => e.Grams)
                .Select(e => $"{(e.IsSection ? 's' : 'i')}{e.ItemId}={e.Grams.ToString("0.############################", CultureInfo.InvariantCulture)}"));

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
