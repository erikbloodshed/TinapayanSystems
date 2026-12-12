using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Planning;
using TinapayanBMS.ApplicationCore.Rms;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// What the Prepare screen's worksheet holds, from each of its three sources, and the session Record Packs saves from it,
/// each mix divided into its groups as the Mixes screen divided it (MixDivider).
/// </summary>
public static class WorksheetRules
{
    /// <summary>A mix picked by hand: its lines per batch, and the batches to weigh (checked by PackRules.BatchFractions).</summary>
    public static WorksheetMix FromMix(RmsMixDetail detail, decimal batches)
    {
        PackRules.BatchFractions(detail.Mix.Name, batches);
        return new WorksheetMix(
            detail.Mix.Id,
            detail.Mix.Name,
            detail.Mix.Role,
            batches,
            [.. detail.Lines.Select(l => new WeighLine(l.IngredientId, l.Ingredient, l.Grams))]);
    }

    /// <summary>
    /// What the Plan screen planned for a product or a plan: each mix in its batches, then each made ingredient the mixes
    /// take, prepared once, its lines in all. A made ingredient's parts, which are per batch of the mix it's made from, are
    /// scaled by how many of that mix's batches its lines weigh.
    /// </summary>
    /// <param name="batchWeightOf">Each RMS mix's batch weight, by the mix's id.</param>
    public static IReadOnlyList<WorksheetMix> FromPlan(PlanSheet plan, IReadOnlyDictionary<int, decimal> batchWeightOf) =>
    [
        .. plan.Mixes.Select(m => new WorksheetMix(
            m.SubAssemblyId, m.Name, m.Role, m.Batches, [.. m.LinesPerBatch.Select(l => new WeighLine(l.IngredientId, l.Ingredient, l.Grams))])),
        .. plan.Prepared.Select(p => new WorksheetMix(
            p.SubAssemblyId,
            p.Name,
            PackRules.MadeIngredientRole,
            1m,
            [.. p.Lines.Select(l => new WeighLine(l.IngredientId, l.Ingredient, l.Grams))],
            p.SubAssemblyId is { } mix && batchWeightOf.TryGetValue(mix, out var batchWeight) && batchWeight > 0m
                ? p.Lines.Sum(l => l.Grams) / batchWeight
                : 1m)),
    ];

    /// <summary>
    /// The session Record Packs saves: every mix's packs (PackRules.PacksFor), its lines divided into groups as the parts
    /// are now. Refused while the worksheet is empty, while there are no groups, or while any mix has a line its parts take
    /// more of than it has, naming every such line of every mix at once rather than the first mix's only.
    /// </summary>
    public static PrepSession SessionFor(
        IReadOnlyList<WorksheetMix> mixes,
        MixDivider divider,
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

        if (groups.Count == 0)
        {
            throw new BusinessRuleException("There are no groups to weigh into. Add one on the Groups screen first.");
        }

        var divisions = mixes.Select(m => (Mix: m, Division: divider.Divide(m.SubAssemblyId, m.LinesPerBatch, m.PartScale, groups))).ToList();
        if (OverSplitNote(divisions.Select(d => (d.Mix.Name, d.Division))) is { } note)
        {
            throw new BusinessRuleException(note);
        }

        var text = description.Trim();
        return new PrepSession
        {
            PreparedAt = preparedAt,
            Source = source,
            SourceDescription = text.Length <= PrepSession.SourceDescriptionMaxLength ? text : text[..(PrepSession.SourceDescriptionMaxLength - 1)] + "…",
            ForDate = forDate,
            Packs = [.. divisions.SelectMany(d => PackRules.PacksFor(d.Mix, d.Division.Groups, preparedAt))],
        };
    }

    /// <summary>
    /// What keeps mixes from being recorded: each line whose parts take more grams than RMS's recipe now has, by mix; null
    /// when there are none.
    /// </summary>
    public static string? OverSplitNote(IEnumerable<(string Mix, MixDivision Division)> divisions)
    {
        var lines = divisions
            .Where(d => d.Division.OverSplit.Count > 0)
            .Select(d => $"{d.Mix} ({string.Join(", ", d.Division.OverSplit.Select(Describe))})")
            .ToList();
        return lines.Count == 0 ? null
            : $"Some ingredients are split into more than the recipe has: {string.Join("; ", lines)}. "
                + "Move grams back on the Mixes screen, then record again.";

        static string Describe(OverSplitLine line) =>
            string.Create(CultureInfo.CurrentCulture, $"{line.Ingredient}: {line.PartsGrams:#,0.#} g of {line.Grams:#,0.#} g");
    }
}
