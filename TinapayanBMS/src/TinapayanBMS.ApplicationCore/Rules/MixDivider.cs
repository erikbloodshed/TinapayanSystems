using TinapayanBMS.ApplicationCore.Interfaces;
using TinapayanBMS.Domain.Entities;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>One ingredient to weigh, in grams: per batch on a mix, or in all for a made ingredient.</summary>
public sealed record WeighLine(int IngredientId, string Ingredient, decimal Grams);

/// <summary>What a mix weighs into one component group, in the mix's order: each line's part of it.</summary>
public sealed record GroupedLines(ComponentGroup Group, IReadOnlyList<WeighLine> Lines);

/// <summary>A line whose parts with grams take more than it has, since RMS's recipe was cut after it was divided.</summary>
public sealed record OverSplitLine(string Ingredient, decimal Grams, decimal PartsGrams);

/// <summary>A mix's lines divided into its groups (in the groups' order, those with nothing left out), and its over-split lines.</summary>
public sealed record MixDivision(IReadOnlyList<GroupedLines> Groups, IReadOnlyList<OverSplitLine> OverSplit);

/// <summary>
/// How a mix's batch is divided into component groups, as the user divided it on the Mixes screen (MixLinePart). Each
/// part with grams takes that much of its line, and the line's rest goes in its rest part's group; a line with no parts
/// goes whole into the first group, so a mix nobody has divided weighs as one pack. It's a class rather than a static
/// <c>*Rules</c>, because it indexes the parts once for a whole worksheet.
/// </summary>
public sealed class MixDivider
{
    private readonly Dictionary<(int SubAssemblyId, int IngredientId), List<LinePart>> _parts = [];

    public MixDivider(IEnumerable<MixLinePart> parts)
    {
        foreach (var part in parts)
        {
            var key = (part.RmsSubAssemblyId, part.RmsIngredientId);
            if (!_parts.TryGetValue(key, out var list))
            {
                _parts[key] = list = [];
            }

            list.Add(new LinePart(part.GroupId, part.Grams));
        }
    }

    /// <summary>The parts one ingredient of one mix is divided into, as saved; none when it isn't divided.</summary>
    public IReadOnlyList<LinePart> PartsOf(int? subAssemblyId, int ingredientId) =>
        subAssemblyId is { } mix && _parts.TryGetValue((mix, ingredientId), out var parts) ? parts : [];

    /// <summary>
    /// The group an add-in of a mix is weighed into, whole: its line's rest group, as <see cref="Divide"/> puts it; the first
    /// of <paramref name="groups"/> (by SortOrder, then name) when it has none there; null with no groups at all.
    /// </summary>
    public ComponentGroup? GroupOfWhole(int? subAssemblyId, int ingredientId, IReadOnlyCollection<ComponentGroup> groups) =>
        PartsOf(subAssemblyId, ingredientId)
            .Where(p => p.Grams is null)
            .Select(p => groups.FirstOrDefault(g => g.Id == p.GroupId))
            .FirstOrDefault(g => g is not null)
        ?? groups.OrderBy(g => g.SortOrder).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).FirstOrDefault();

    /// <summary>
    /// <paramref name="lines"/> divided into <paramref name="groups"/>: the groups in their order (SortOrder, then name),
    /// each with its part of every line that has one, in the mix's order. A part's grams are per batch of the mix, times
    /// <paramref name="partScale"/> where the lines weigh something else (a made ingredient, prepared in all). A part in a
    /// group that's no longer there leaves its grams to the rest; with no groups at all, nothing is divided.
    /// </summary>
    public MixDivision Divide(int? subAssemblyId, IReadOnlyList<WeighLine> lines, decimal partScale, IReadOnlyCollection<ComponentGroup> groups)
    {
        var ordered = groups.OrderBy(g => g.SortOrder).ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        if (ordered.Count == 0)
        {
            return new MixDivision([], []);
        }

        var byId = ordered.ToDictionary(g => g.Id);
        var placed = new List<(ComponentGroup Group, int Index, WeighLine Line)>();
        var overSplit = new List<OverSplitLine>();

        // An ingredient's parts with grams are its first line's; should it come twice (RMS listing it twice, or a product's
        // add-in of one of the mix's own ingredients), the second goes whole into its rest group.
        var divided = new HashSet<int>();
        for (var index = 0; index < lines.Count; index++)
        {
            var line = lines[index];
            var parts = PartsOf(subAssemblyId, line.IngredientId);
            var rest = parts.FirstOrDefault(p => p.Grams is null && byId.ContainsKey(p.GroupId)) is { } restPart ? byId[restPart.GroupId] : ordered[0];
            var fixedParts = (divided.Add(line.IngredientId) ? parts : [])
                .Where(p => p is { Grams: not null } && byId.ContainsKey(p.GroupId))
                .Select(p => (Group: byId[p.GroupId], Grams: p.Grams!.Value * partScale))
                .ToList();

            var restGrams = line.Grams - fixedParts.Sum(p => p.Grams);
            if (restGrams < 0m)
            {
                overSplit.Add(new OverSplitLine(line.Ingredient, line.Grams, fixedParts.Sum(p => p.Grams)));
            }

            foreach (var (group, grams) in fixedParts)
            {
                placed.Add((group, index, line with { Grams = grams }));
            }

            if (restGrams > 0m)
            {
                placed.Add((rest, index, line with { Grams = restGrams }));
            }
        }

        return new MixDivision(
            [
                .. ordered
                    .Select(group => new GroupedLines(
                        group,
                        [
                            .. placed.Where(p => p.Group == group)
                                .GroupBy(p => p.Index)
                                .OrderBy(p => p.Key)
                                .Select(p => p.First().Line with { Grams = p.Sum(x => x.Line.Grams) }),
                        ]))
                    .Where(g => g.Lines.Count > 0),
            ],
            overSplit);
    }
}
