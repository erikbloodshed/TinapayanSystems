using System.Globalization;
using TinapayanPreweigh.Domain.Entities;
using TinapayanPreweigh.Domain.Enums;

namespace TinapayanPreweigh.ApplicationCore.Rules;

/// <summary>
/// A mix on the worksheet: what one batch of it takes, and how many batches to weigh out. A made ingredient to prepare
/// is one of 1 batch, its lines in all.
/// </summary>
/// <param name="SubAssemblyId">The RMS sub-assembly it is, or a made ingredient is made from: what its lines' own group assignments are kept under.</param>
/// <param name="Batches">Whole batches, or a half one on top (2.5).</param>
public sealed record WorksheetMix(int? SubAssemblyId, string Name, string Role, decimal Batches, IReadOnlyList<WeighLine> LinesPerBatch);

/// <summary>
/// How weighed mixes become packs: one pack for each component group of each batch, a half batch weighing half of every
/// line, each pack used by its group's use-by hours after it was weighed.
/// </summary>
public static class PackRules
{
    /// <summary>What a made ingredient's packs give as their role.</summary>
    public const string MadeIngredientRole = "Made ingredient";

    /// <summary>Each batch's share of a batch, in order: 2.5 batches are 1, 1 and 0.5. Refused unless whole or a half on top.</summary>
    public static IReadOnlyList<decimal> BatchFractions(string mixName, decimal batches)
    {
        if (batches <= 0m || batches * 2m != decimal.Truncate(batches * 2m))
        {
            throw new BusinessRuleException(string.Create(
                CultureInfo.CurrentCulture, $"{mixName}: weigh whole batches, or a half batch on top, not {batches:0.##}."));
        }

        var whole = (int)decimal.Truncate(batches);
        return [.. Enumerable.Repeat(1m, whole), .. batches > whole ? [0.5m] : Array.Empty<decimal>()];
    }

    /// <summary>When a pack weighed at <paramref name="preparedAt"/> should be used by; null when its group has no use-by hours.</summary>
    public static DateTime? UseBy(DateTime preparedAt, int? useByHours) => useByHours is { } hours ? preparedAt.AddHours(hours) : null;

    /// <summary>
    /// The packs of <paramref name="mix"/>, split as <paramref name="split"/> splits its lines: batch by batch, each
    /// batch's groups in their order. Refused while any line is in no group, naming them.
    /// </summary>
    public static IReadOnlyList<Pack> PacksFor(WorksheetMix mix, IReadOnlyList<GroupedLines> split, DateTime preparedAt)
    {
        if (split.FirstOrDefault(g => g.Group is null) is { } unassigned)
        {
            throw new BusinessRuleException(
                $"{mix.Name}: put {string.Join(", ", unassigned.Lines.Select(l => l.Ingredient).Distinct())} in a group before recording its packs.");
        }

        var fractions = BatchFractions(mix.Name, mix.Batches);
        return
        [
            .. fractions.SelectMany((fraction, index) => split.Select(part => new Pack
            {
                RmsSubAssemblyId = mix.SubAssemblyId,
                MixName = mix.Name,
                RoleName = mix.Role,
                BatchNumber = index + 1,
                BatchFraction = fraction,
                GroupId = part.Group!.Id,
                GroupName = part.Group.Name,
                TotalGrams = part.Lines.Sum(l => l.Grams * fraction),
                PreparedAt = preparedAt,
                UseBy = UseBy(preparedAt, part.Group.UseByHours),
                Status = PackStatus.OnHand,
                Lines = [.. part.Lines.Select((l, sortOrder) => new PackLine
                {
                    RmsIngredientId = l.IngredientId,
                    IngredientName = l.Ingredient,
                    Grams = l.Grams * fraction,
                    SortOrder = sortOrder,
                })],
            })),
        ];
    }

    /// <summary>A discard's reason, trimmed: required, and at most Pack.DiscardReasonMaxLength characters.</summary>
    public static string DiscardReason(string? reason)
    {
        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new BusinessRuleException("Say why the pack is being thrown away.");
        }

        return trimmed.Length <= Pack.DiscardReasonMaxLength
            ? trimmed
            : throw new BusinessRuleException($"Keep the reason to {Pack.DiscardReasonMaxLength} characters.");
    }
}
