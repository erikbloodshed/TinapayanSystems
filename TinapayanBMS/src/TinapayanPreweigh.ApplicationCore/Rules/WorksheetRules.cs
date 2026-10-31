using TinapayanPreweigh.ApplicationCore.Planning;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.ApplicationCore.Rules;

/// <summary>
/// What the Prepare screen's worksheet holds, from each of its three sources, and the session Record Packs saves from it.
/// A worksheet line knows its ingredient's RMS category, which its group can come from (GroupResolver).
/// </summary>
public static class WorksheetRules
{
    /// <summary>A mix picked by hand: its lines per batch, and the batches to weigh (checked by PackRules.BatchFractions).</summary>
    /// <param name="categoryOf">Each RMS ingredient's category, by the ingredient's id.</param>
    public static WorksheetMix FromMix(RmsMixDetail detail, decimal batches, IReadOnlyDictionary<int, int> categoryOf)
    {
        PackRules.BatchFractions(detail.Mix.Name, batches);
        return new WorksheetMix(
            detail.Mix.Id,
            detail.Mix.Name,
            detail.Mix.Role,
            batches,
            [.. detail.Lines.Select(l => Line(l.IngredientId, l.Ingredient, l.Grams, categoryOf))]);
    }

    /// <summary>
    /// What the Plan screen planned for a product or a plan: each mix in its batches, then each made ingredient the mixes
    /// take, prepared once, its lines in all.
    /// </summary>
    public static IReadOnlyList<WorksheetMix> FromPlan(PlanSheet plan, IReadOnlyDictionary<int, int> categoryOf) =>
    [
        .. plan.Mixes.Select(m => new WorksheetMix(
            m.SubAssemblyId, m.Name, m.Role, m.Batches, [.. m.LinesPerBatch.Select(l => Line(l.IngredientId, l.Ingredient, l.Grams, categoryOf))])),
        .. plan.Prepared.Select(p => new WorksheetMix(
            p.SubAssemblyId, p.Name, PackRules.MadeIngredientRole, 1m, [.. p.Lines.Select(l => Line(l.IngredientId, l.Ingredient, l.Grams, categoryOf))])),
    ];

    /// <summary>
    /// The session Record Packs saves: every mix's packs (PackRules.PacksFor), its lines split into groups as the
    /// assignments are now. Refused while the worksheet is empty, or while any mix has a line in no group, naming every
    /// such line of every mix at once rather than the first mix's only.
    /// </summary>
    public static PrepSession SessionFor(
        IReadOnlyList<WorksheetMix> mixes,
        GroupResolver resolver,
        IReadOnlyCollection<ComponentGroup> groups,
        DateTime preparedAt,
        PrepSource source,
        string description,
        DateOnly? forDate)
    {
        if (mixes.Count == 0)
        {
            throw new BusinessRuleException("There's nothing to record: the worksheet has no mixes.");
        }

        var splits = mixes.Select(m => (Mix: m, Split: resolver.Split(m.SubAssemblyId, m.LinesPerBatch, groups))).ToList();
        var unassigned = splits
            .Select(s => (s.Mix.Name, Lines: s.Split.Where(g => g.Group is null).SelectMany(g => g.Lines).Select(l => l.Ingredient).Distinct().ToList()))
            .Where(s => s.Lines.Count > 0)
            .Select(s => $"{s.Name} ({string.Join(", ", s.Lines)})")
            .ToList();
        if (unassigned.Count > 0)
        {
            throw new BusinessRuleException(
                $"Some ingredients have no group, so their packs can't be made: {string.Join("; ", unassigned)}. "
                + "Give them one on the Groups or Mixes screen, then record again.");
        }

        var text = description.Trim();
        return new PrepSession
        {
            PreparedAt = preparedAt,
            Source = source,
            SourceDescription = text.Length <= PrepSession.SourceDescriptionMaxLength ? text : text[..(PrepSession.SourceDescriptionMaxLength - 1)] + "…",
            ForDate = forDate,
            Packs = [.. splits.SelectMany(s => PackRules.PacksFor(s.Mix, s.Split, preparedAt))],
        };
    }

    private static WeighLine Line(int ingredientId, string ingredient, decimal grams, IReadOnlyDictionary<int, int> categoryOf) =>
        new(ingredientId, ingredient, categoryOf.TryGetValue(ingredientId, out var category) ? category : null, grams);
}
