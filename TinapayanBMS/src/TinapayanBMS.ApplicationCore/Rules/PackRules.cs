using System.Globalization;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.Domain.Entities;
using TinapayanBMS.Domain.Enums;

namespace TinapayanBMS.ApplicationCore.Rules;

/// <summary>
/// A mix on the worksheet: what one batch of it takes, and how many batches to weigh out. A made ingredient to prepare
/// is one of 1 batch, its lines in all.
/// </summary>
/// <param name="SubAssemblyId">The RMS sub-assembly it is, or a made ingredient is made from: what its division into groups is kept under.</param>
/// <param name="Batches">Whole batches, or a half one on top (2.5).</param>
/// <param name="PartScale">What its parts' grams, which are per batch of the mix, are multiplied by for these lines: 1 for a mix, and for a made ingredient how many of its mix's batches its lines weigh.</param>
/// <param name="BatchSheetId">The Batch Sheet it's weighed against (Prepare from a schedule): one batch, its packs carrying the sheet.</param>
/// <param name="FirstBatch">The batch number its first batch is: the Batch Sheet's, for one weighed from a sheet.</param>
public sealed record WorksheetMix(
    int? SubAssemblyId,
    string Name,
    string Role,
    decimal Batches,
    IReadOnlyList<WeighLine> LinesPerBatch,
    decimal PartScale = 1m,
    int? BatchSheetId = null,
    int FirstBatch = 1);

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
    /// The packs of <paramref name="mix"/>, divided as <paramref name="split"/> divides its lines (MixDivider.Divide): batch
    /// by batch, each batch's groups in their order, an ingredient split between groups in each of their packs.
    /// </summary>
    public static IReadOnlyList<Pack> PacksFor(WorksheetMix mix, IReadOnlyList<GroupedLines> split, DateTime preparedAt)
    {
        var fractions = BatchFractions(mix.Name, mix.Batches);
        return
        [
            .. fractions.SelectMany((fraction, index) => split.Select(part => new Pack
            {
                RmsSubAssemblyId = mix.SubAssemblyId,
                MixName = mix.Name,
                RoleName = mix.Role,
                BatchNumber = mix.FirstBatch + index,
                BatchSheetId = mix.BatchSheetId,
                BatchFraction = fraction,
                GroupId = part.Group.Id,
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

    /// <summary>How long before its use-by a pack on hand counts as due soon.</summary>
    public static readonly TimeSpan DueSoonWindow = TimeSpan.FromHours(2);

    /// <summary>
    /// Whether a pack on hand is past its use-by at <paramref name="now"/>, or within <see cref="DueSoonWindow"/> of it. A
    /// pack that keeps, or that isn't on hand any more, is neither.
    /// </summary>
    public static PackUrgency UrgencyOf(Pack pack, DateTime now) => pack switch
    {
        { Status: not PackStatus.OnHand } or { UseBy: null } => PackUrgency.None,
        { UseBy: { } useBy } when useBy <= now => PackUrgency.Expired,
        { UseBy: { } useBy } when useBy - now <= DueSoonWindow => PackUrgency.DueSoon,
        _ => PackUrgency.None,
    };

    /// <summary>
    /// How many batches of a mix are whole on the shelf: each batch (one session's batch number) whose every pack is still on
    /// hand counts its share of a batch, so 2 whole batches and a half one are 2.5. <paramref name="packs"/> are the mix's
    /// packs in every status, since a batch is whole only when none of its packs was used or thrown away.
    /// </summary>
    public static decimal CompleteBatches(IEnumerable<Pack> packs) =>
        packs.GroupBy(p => (p.PrepSessionId, p.RmsSubAssemblyId, p.MixName, p.BatchNumber))
            .Where(batch => batch.All(p => p.Status == PackStatus.OnHand))
            .Sum(batch => batch.First().BatchFraction);

    /// <summary>A discard's reason, trimmed: required, and at most Pack.DiscardReasonMaxLength characters.</summary>
    public static string DiscardReason(string? reason)
    {
        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new BusinessRuleException("Specify why the pack is being discarded.");
        }

        return trimmed.Length <= Pack.DiscardReasonMaxLength
            ? trimmed
            : throw new BusinessRuleException($"Keep the reason to {Pack.DiscardReasonMaxLength} characters.");
    }
}

/// <summary>How soon a pack on hand has to be used (PackRules.UrgencyOf).</summary>
public enum PackUrgency
{
    /// <summary>Not yet due, kept indefinitely, or not on hand.</summary>
    None,

    /// <summary>Within PackRules.DueSoonWindow of its use-by.</summary>
    DueSoon,

    /// <summary>Past its use-by.</summary>
    Expired,
}
